-- Owner-only, test database. Stop connector and clients before applying.
BEGIN;
DO $$ BEGIN IF current_database()<>'neolaw_test' THEN RAISE EXCEPTION 'neolaw_test required'; END IF; END $$;
CREATE TABLE neolaw.fin_correction_attribution (
 correction_id bigint PRIMARY KEY REFERENCES neolaw.fin_corrections(correction_id),
 staff_id bigint NOT NULL REFERENCES neolaw_auth.staff(staff_id),
 session_id bigint NOT NULL REFERENCES neolaw_auth.sessions(session_id),
 workstation text NOT NULL CHECK(length(btrim(workstation)) BETWEEN 1 AND 256),
 staff_name text NOT NULL CHECK(length(btrim(staff_name)) BETWEEN 1 AND 200),
 recorded_at timestamptz NOT NULL DEFAULT clock_timestamp()
);
CREATE TRIGGER immutable_correction_attribution BEFORE UPDATE OR DELETE ON neolaw.fin_correction_attribution
 FOR EACH ROW EXECUTE FUNCTION neolaw.reject_financial_mutation();
REVOKE ALL ON neolaw.fin_correction_attribution FROM PUBLIC,neolaw_importer;
CREATE FUNCTION neolaw.pos_submit_correction_authenticated_v1(p_digest bytea,p_key uuid,p_number bigint,p_receipt bigint,p_kind text,p_instrument integer,p_date date,p_reason text,p_bank_ref text,p_owner text,p_allocations jsonb) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
DECLARE a jsonb; result jsonb; existing_id bigint; cid bigint;
BEGIN
 IF current_database()<>'neolaw_test' OR p_digest IS NULL OR octet_length(p_digest)<>32 THEN
  RAISE EXCEPTION 'Correction session invalid.' USING ERRCODE='28000'; END IF;
 PERFORM pg_advisory_xact_lock_shared(21470331,23);
 a:=neolaw_auth.session_info_v1(p_digest);
 IF a IS NULL THEN RAISE EXCEPTION 'Correction session invalid.' USING ERRCODE='28000'; END IF;
 -- Match the existing UI and middleware policy: both permissions required.
 IF NOT coalesce((a->'permissions') ? 'receipt.void',false) OR NOT coalesce((a->'permissions') ? 'instrument.return',false) THEN
  RAISE EXCEPTION 'Correction authorization denied.' USING ERRCODE='42501'; END IF;
 -- Same serialization lock as the existing correction and deposit engines.
 PERFORM pg_advisory_xact_lock(17421963,9021);
 SELECT correction_id INTO existing_id FROM neolaw.fin_corrections WHERE request_key=p_key;
 IF FOUND AND NOT EXISTS(SELECT 1 FROM neolaw.fin_correction_attribution x WHERE x.correction_id=existing_id AND x.staff_id=(a->>'staffId')::bigint) THEN
  RAISE EXCEPTION 'Correction authorization denied.' USING ERRCODE='42501'; END IF;
 -- p_owner is retained solely as legacy exact-payload metadata, not authenticated identity.
 result:=neolaw.pos_submit_correction_test_v1(p_key,p_number,p_receipt,p_kind,p_instrument,p_date,p_reason,p_bank_ref,p_owner,p_allocations);
 cid:=(result->>'correctionId')::bigint;
 IF (result->>'replayed')::boolean IS FALSE THEN
  INSERT INTO neolaw.fin_correction_attribution(correction_id,staff_id,session_id,workstation,staff_name)
  VALUES(cid,(a->>'staffId')::bigint,(a->>'sessionId')::bigint,a->>'workstation',a->>'displayName');
 ELSIF NOT EXISTS(SELECT 1 FROM neolaw.fin_correction_attribution x WHERE x.correction_id=cid AND x.staff_id=(a->>'staffId')::bigint) THEN
  RAISE EXCEPTION 'Correction authorization denied.' USING ERRCODE='42501';
 END IF;
 RETURN result;
END $$;
CREATE FUNCTION neolaw.pos_correction_detail_attributed_v1(p_number bigint) RETURNS jsonb
LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
 SELECT j||jsonb_build_object('events',(SELECT coalesce(jsonb_agg(e.item||jsonb_build_object('correctedBy',a.staff_name) ORDER BY e.ord),'[]'::jsonb)
 FROM jsonb_array_elements(j->'events') WITH ORDINALITY e(item,ord)
 LEFT JOIN neolaw.fin_correction_attribution a ON a.correction_id=(e.item->>'correctionId')::bigint))
 FROM (SELECT neolaw.pos_correction_detail_v1(p_number) j) q;
$$;
REVOKE ALL ON FUNCTION neolaw.pos_submit_correction_authenticated_v1(bytea,uuid,bigint,bigint,text,integer,date,text,text,text,jsonb),neolaw.pos_correction_detail_attributed_v1(bigint) FROM PUBLIC,neolaw_importer;
GRANT EXECUTE ON FUNCTION neolaw.pos_submit_correction_authenticated_v1(bytea,uuid,bigint,bigint,text,integer,date,text,text,text,jsonb),neolaw.pos_correction_detail_attributed_v1(bigint) TO neolaw_importer;
REVOKE EXECUTE ON FUNCTION neolaw.pos_submit_correction_test_v1(uuid,bigint,bigint,text,integer,date,text,text,text,jsonb),neolaw.post_correction_v1(uuid,bigint,text,integer,date,text,text,text,jsonb) FROM PUBLIC,neolaw_importer;
DO $$ BEGIN
 IF has_function_privilege('neolaw_importer','neolaw.pos_submit_correction_test_v1(uuid,bigint,bigint,text,integer,date,text,text,text,jsonb)','EXECUTE') OR
 has_function_privilege('neolaw_importer','neolaw.post_correction_v1(uuid,bigint,text,integer,date,text,text,text,jsonb)','EXECUTE') OR
 has_table_privilege('neolaw_importer','neolaw.fin_correction_attribution','INSERT,UPDATE,DELETE,TRUNCATE') THEN RAISE EXCEPTION 'Unexpected correction bypass privilege'; END IF;
END $$;
COMMIT;
