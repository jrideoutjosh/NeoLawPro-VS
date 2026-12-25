-- Test only. Stop all clients and connector; run as database owner.
BEGIN;
DO $$ BEGIN IF current_database()<>'neolaw_test' THEN RAISE EXCEPTION 'neolaw_test required'; END IF; END $$;
CREATE TABLE neolaw.pos_deposit_attribution (
 group_id bigint PRIMARY KEY REFERENCES neolaw.pos_deposit_groups(group_id),
 staff_id bigint NOT NULL REFERENCES neolaw_auth.staff(staff_id),
 session_id bigint NOT NULL REFERENCES neolaw_auth.sessions(session_id),
 workstation text NOT NULL CHECK(length(btrim(workstation)) BETWEEN 1 AND 256),
 staff_name text NOT NULL CHECK(length(btrim(staff_name)) BETWEEN 1 AND 200),
 recorded_at timestamptz NOT NULL DEFAULT clock_timestamp()
);
CREATE TRIGGER immutable_deposit_attribution BEFORE UPDATE OR DELETE ON neolaw.pos_deposit_attribution
 FOR EACH ROW EXECUTE FUNCTION neolaw.reject_financial_mutation();
REVOKE ALL ON neolaw.pos_deposit_attribution FROM PUBLIC,neolaw_importer;
CREATE TABLE neolaw.pos_deposit_cash_attribution (
 group_id bigint PRIMARY KEY REFERENCES neolaw.pos_deposit_cash_counts(group_id),
 staff_id bigint NOT NULL REFERENCES neolaw_auth.staff(staff_id),
 session_id bigint NOT NULL REFERENCES neolaw_auth.sessions(session_id),
 workstation text NOT NULL CHECK(length(btrim(workstation)) BETWEEN 1 AND 256),
 staff_name text NOT NULL CHECK(length(btrim(staff_name)) BETWEEN 1 AND 200),
 recorded_at timestamptz NOT NULL DEFAULT clock_timestamp()
);
CREATE TRIGGER immutable_deposit_cash_attribution BEFORE UPDATE OR DELETE ON neolaw.pos_deposit_cash_attribution
 FOR EACH ROW EXECUTE FUNCTION neolaw.reject_financial_mutation();
REVOKE ALL ON neolaw.pos_deposit_cash_attribution FROM PUBLIC,neolaw_importer;
CREATE TABLE neolaw.pos_deposit_ack_attribution (
 document_id bigint PRIMARY KEY REFERENCES neolaw.pos_deposit_ack_documents(document_id),
 staff_id bigint NOT NULL REFERENCES neolaw_auth.staff(staff_id),
 session_id bigint NOT NULL REFERENCES neolaw_auth.sessions(session_id),
 workstation text NOT NULL CHECK(length(btrim(workstation)) BETWEEN 1 AND 256),
 staff_name text NOT NULL CHECK(length(btrim(staff_name)) BETWEEN 1 AND 200),
 recorded_at timestamptz NOT NULL DEFAULT clock_timestamp()
);
CREATE TRIGGER immutable_deposit_ack_attribution BEFORE UPDATE OR DELETE ON neolaw.pos_deposit_ack_attribution
 FOR EACH ROW EXECUTE FUNCTION neolaw.reject_financial_mutation();
REVOKE ALL ON neolaw.pos_deposit_ack_attribution FROM PUBLIC,neolaw_importer;
-- Private helper: same transaction lock and session validation as migration 29.
CREATE FUNCTION neolaw.deposit_actor_v1(p_digest bytea,p_permission text) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
DECLARE a jsonb;
BEGIN
 IF current_database()<>'neolaw_test' OR p_digest IS NULL OR octet_length(p_digest)<>32 THEN
  RAISE EXCEPTION 'Deposit session invalid.' USING ERRCODE='28000'; END IF;
 PERFORM pg_advisory_xact_lock_shared(21470331,23);
 a:=neolaw_auth.session_info_v1(p_digest);
 IF a IS NULL THEN RAISE EXCEPTION 'Deposit session invalid.' USING ERRCODE='28000'; END IF;
 IF NOT coalesce((a->'permissions') ? p_permission,false) THEN
  RAISE EXCEPTION 'Deposit authorization denied.' USING ERRCODE='42501'; END IF;
 RETURN a;
END $$;
CREATE FUNCTION neolaw.pos_finalize_deposit_authenticated_v1(p_digest bytea,p_key uuid,p_fund text,p_date date,p_reference text,p_owner text,p_selection jsonb) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
DECLARE a jsonb; r jsonb; gid bigint;
BEGIN
 a:=neolaw.deposit_actor_v1(p_digest,'deposit.prepare');
 IF p_owner IS DISTINCT FROM ('staff:'||(a->>'staffId')) THEN RAISE EXCEPTION 'Deposit authorization denied.' USING ERRCODE='42501'; END IF;
 -- Preserve the existing correction-aware finalize function and its serialization lock.
 r:=neolaw.pos_finalize_deposit_v1(p_key,p_fund,p_date,p_reference,p_owner,p_selection);
 gid:=(r->>'groupId')::bigint;
 IF NOT (r->>'replayed')::boolean THEN
  INSERT INTO neolaw.pos_deposit_attribution(group_id,staff_id,session_id,workstation,staff_name)
  VALUES(gid,(a->>'staffId')::bigint,(a->>'sessionId')::bigint,a->>'workstation',a->>'displayName');
 ELSIF NOT EXISTS(SELECT 1 FROM neolaw.pos_deposit_attribution x WHERE x.group_id=gid AND x.staff_id=(a->>'staffId')::bigint) THEN
  RAISE EXCEPTION 'Deposit authorization denied.' USING ERRCODE='42501';
 END IF;
 RETURN r;
END $$;
CREATE FUNCTION neolaw.pos_verify_deposit_cash_authenticated_v1(p_digest bytea,p_group bigint,p_key uuid,p_currency numeric,p_coins numeric) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
DECLARE a jsonb; existed boolean;
BEGIN
 a:=neolaw.deposit_actor_v1(p_digest,'deposit.cash_verify');
 PERFORM 1 FROM neolaw.pos_deposit_groups WHERE group_id=p_group AND request_key=p_key FOR UPDATE;
 IF NOT FOUND THEN RAISE EXCEPTION 'Deposit identity mismatch' USING ERRCODE='55000'; END IF;
 SELECT EXISTS(SELECT 1 FROM neolaw.pos_deposit_cash_counts WHERE group_id=p_group) INTO existed;
 PERFORM neolaw.pos_verify_deposit_cash_v1(p_group,p_key,p_currency,p_coins,'staff:'||(a->>'staffId'));
 IF NOT existed THEN
  INSERT INTO neolaw.pos_deposit_cash_attribution(group_id,staff_id,session_id,workstation,staff_name)
  VALUES(p_group,(a->>'staffId')::bigint,(a->>'sessionId')::bigint,a->>'workstation',a->>'displayName');
 END IF;
 RETURN neolaw.pos_deposit_evidence_attributed_v1(p_group);
END $$;
CREATE FUNCTION neolaw.pos_attach_deposit_ack_authenticated_v1(p_digest bytea,p_group bigint,p_key uuid,p_filename text,p_media text,p_content bytea) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
DECLARE a jsonb; did bigint;
BEGIN
 a:=neolaw.deposit_actor_v1(p_digest,'deposit.evidence.write');
 PERFORM 1 FROM neolaw.pos_deposit_groups WHERE group_id=p_group AND request_key=p_key FOR UPDATE;
 IF NOT FOUND THEN RAISE EXCEPTION 'Deposit identity mismatch' USING ERRCODE='55000'; END IF;
 SELECT document_id INTO did FROM neolaw.pos_deposit_ack_documents WHERE group_id=p_group AND sha256=encode(sha256(p_content),'hex');
 PERFORM neolaw.pos_attach_deposit_ack_v1(p_group,p_key,p_filename,p_media,p_content,'staff:'||(a->>'staffId'));
 IF did IS NULL THEN
  SELECT document_id INTO STRICT did FROM neolaw.pos_deposit_ack_documents WHERE group_id=p_group AND sha256=encode(sha256(p_content),'hex');
  INSERT INTO neolaw.pos_deposit_ack_attribution(document_id,staff_id,session_id,workstation,staff_name)
  VALUES(did,(a->>'staffId')::bigint,(a->>'sessionId')::bigint,a->>'workstation',a->>'displayName');
 END IF;
 RETURN neolaw.pos_deposit_evidence_attributed_v1(p_group);
END $$;
-- Enrich existing read contracts without replacing correction-aware selection logic.
CREATE FUNCTION neolaw.deposit_receipt_items_attributed_v1(p_items jsonb) RETURNS jsonb
LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
 SELECT coalesce(jsonb_agg(e.item||jsonb_build_object('postedBy',s.display_name) ORDER BY e.ord),'[]'::jsonb)
 FROM jsonb_array_elements(p_items) WITH ORDINALITY e(item,ord)
 LEFT JOIN neolaw.pos_receipt_attribution a ON a.receipt_id=(e.item->>'receiptId')::bigint
 LEFT JOIN neolaw_auth.staff s ON s.staff_id=a.staff_id;
$$;
CREATE FUNCTION neolaw.pos_deposit_pending_attributed_v1(p_fund text,p_after_receipt bigint,p_after_line integer) RETURNS jsonb
LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
 SELECT j||jsonb_build_object('items',neolaw.deposit_receipt_items_attributed_v1(j->'items'))
 FROM (SELECT neolaw.pos_deposit_pending_v1(p_fund,p_after_receipt,p_after_line) j) q;
$$;
CREATE FUNCTION neolaw.pos_deposit_document_attributed_v1(p_group bigint) RETURNS jsonb
LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
 SELECT j||jsonb_build_object('items',neolaw.deposit_receipt_items_attributed_v1(j->'items'),'preparedBy',a.staff_name,'verifiedBy',c.staff_name)
 FROM (SELECT neolaw.pos_deposit_document_v1(p_group) j) q
 LEFT JOIN neolaw.pos_deposit_attribution a ON a.group_id=p_group
 LEFT JOIN neolaw.pos_deposit_cash_attribution c ON c.group_id=p_group;
$$;
CREATE FUNCTION neolaw.pos_deposit_history_attributed_v1(p_before bigint) RETURNS jsonb
LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
 SELECT j||jsonb_build_object('items',(SELECT coalesce(jsonb_agg(e.item||jsonb_build_object('preparedBy',a.staff_name,'verifiedBy',c.staff_name) ORDER BY e.ord),'[]'::jsonb)
 FROM jsonb_array_elements(j->'items') WITH ORDINALITY e(item,ord)
 LEFT JOIN neolaw.pos_deposit_attribution a ON a.group_id=(e.item->>'groupId')::bigint
 LEFT JOIN neolaw.pos_deposit_cash_attribution c ON c.group_id=(e.item->>'groupId')::bigint))
 FROM (SELECT neolaw.pos_deposit_history_v1(p_before) j) q;
$$;
CREATE FUNCTION neolaw.pos_deposit_by_key_authenticated_v1(p_digest bytea,p_key uuid) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
DECLARE a jsonb; gid bigint;
BEGIN
 a:=neolaw.deposit_actor_v1(p_digest,'deposit.read');
 SELECT group_id INTO gid FROM neolaw.pos_deposit_groups WHERE request_key=p_key;
 IF NOT FOUND THEN RETURN NULL; END IF;
 IF NOT EXISTS(SELECT 1 FROM neolaw.pos_deposit_attribution x WHERE x.group_id=gid AND x.staff_id=(a->>'staffId')::bigint) THEN
  RAISE EXCEPTION 'Deposit authorization denied.' USING ERRCODE='42501'; END IF;
 RETURN neolaw.pos_deposit_document_attributed_v1(gid);
END $$;
CREATE FUNCTION neolaw.pos_deposit_evidence_attributed_v1(p_group bigint) RETURNS jsonb
LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
 SELECT j||jsonb_build_object('cashCount',CASE WHEN j->'cashCount'='null'::jsonb THEN 'null'::jsonb ELSE (j->'cashCount')||jsonb_build_object('verifiedBy',c.staff_name) END,
 'documents',(SELECT coalesce(jsonb_agg(e.item||jsonb_build_object('uploadedBy',a.staff_name) ORDER BY e.ord),'[]'::jsonb)
 FROM jsonb_array_elements(j->'documents') WITH ORDINALITY e(item,ord)
 LEFT JOIN neolaw.pos_deposit_ack_attribution a ON a.document_id=(e.item->>'documentId')::bigint))
 FROM (SELECT neolaw.pos_deposit_evidence_v1(p_group) j) q
 LEFT JOIN neolaw.pos_deposit_cash_attribution c ON c.group_id=p_group;
$$;
REVOKE ALL ON FUNCTION neolaw.deposit_actor_v1(bytea,text) FROM PUBLIC,neolaw_importer;
REVOKE ALL ON FUNCTION neolaw.deposit_receipt_items_attributed_v1(jsonb) FROM PUBLIC,neolaw_importer;
REVOKE ALL ON FUNCTION neolaw.pos_finalize_deposit_authenticated_v1(bytea,uuid,text,date,text,text,jsonb) FROM PUBLIC,neolaw_importer;
REVOKE ALL ON FUNCTION neolaw.pos_verify_deposit_cash_authenticated_v1(bytea,bigint,uuid,numeric,numeric) FROM PUBLIC,neolaw_importer;
REVOKE ALL ON FUNCTION neolaw.pos_attach_deposit_ack_authenticated_v1(bytea,bigint,uuid,text,text,bytea) FROM PUBLIC,neolaw_importer;
REVOKE ALL ON FUNCTION neolaw.pos_deposit_pending_attributed_v1(text,bigint,integer) FROM PUBLIC,neolaw_importer;
REVOKE ALL ON FUNCTION neolaw.pos_deposit_document_attributed_v1(bigint) FROM PUBLIC,neolaw_importer;
REVOKE ALL ON FUNCTION neolaw.pos_deposit_history_attributed_v1(bigint) FROM PUBLIC,neolaw_importer;
REVOKE ALL ON FUNCTION neolaw.pos_deposit_by_key_authenticated_v1(bytea,uuid) FROM PUBLIC,neolaw_importer;
REVOKE ALL ON FUNCTION neolaw.pos_deposit_evidence_attributed_v1(bigint) FROM PUBLIC,neolaw_importer;
REVOKE ALL ON FUNCTION neolaw.pos_finalize_deposit_v1(uuid,text,date,text,text,jsonb) FROM PUBLIC,neolaw_importer;
REVOKE ALL ON FUNCTION neolaw.pos_verify_deposit_cash_v1(bigint,uuid,numeric,numeric,text) FROM PUBLIC,neolaw_importer;
REVOKE ALL ON FUNCTION neolaw.pos_attach_deposit_ack_v1(bigint,uuid,text,text,bytea,text) FROM PUBLIC,neolaw_importer;
REVOKE ALL ON FUNCTION neolaw.pos_deposit_by_key_v1(uuid) FROM PUBLIC,neolaw_importer;
GRANT EXECUTE ON FUNCTION neolaw.pos_finalize_deposit_authenticated_v1(bytea,uuid,text,date,text,text,jsonb) TO neolaw_importer;
GRANT EXECUTE ON FUNCTION neolaw.pos_verify_deposit_cash_authenticated_v1(bytea,bigint,uuid,numeric,numeric) TO neolaw_importer;
GRANT EXECUTE ON FUNCTION neolaw.pos_attach_deposit_ack_authenticated_v1(bytea,bigint,uuid,text,text,bytea) TO neolaw_importer;
GRANT EXECUTE ON FUNCTION neolaw.pos_deposit_pending_attributed_v1(text,bigint,integer) TO neolaw_importer;
GRANT EXECUTE ON FUNCTION neolaw.pos_deposit_document_attributed_v1(bigint) TO neolaw_importer;
GRANT EXECUTE ON FUNCTION neolaw.pos_deposit_history_attributed_v1(bigint) TO neolaw_importer;
GRANT EXECUTE ON FUNCTION neolaw.pos_deposit_by_key_authenticated_v1(bytea,uuid) TO neolaw_importer;
GRANT EXECUTE ON FUNCTION neolaw.pos_deposit_evidence_attributed_v1(bigint) TO neolaw_importer;
DO $$ BEGIN
 IF has_function_privilege('neolaw_importer','neolaw.deposit_actor_v1(bytea,text)','EXECUTE') THEN RAISE EXCEPTION 'Inherited deposit bypass: deposit_actor_v1(bytea,text)'; END IF;
 IF has_function_privilege('neolaw_importer','neolaw.deposit_receipt_items_attributed_v1(jsonb)','EXECUTE') THEN RAISE EXCEPTION 'Inherited deposit bypass: deposit_receipt_items_attributed_v1(jsonb)'; END IF;
 IF has_function_privilege('neolaw_importer','neolaw.pos_finalize_deposit_v1(uuid,text,date,text,text,jsonb)','EXECUTE') THEN RAISE EXCEPTION 'Inherited deposit bypass: pos_finalize_deposit_v1(uuid,text,date,text,text,jsonb)'; END IF;
 IF has_function_privilege('neolaw_importer','neolaw.pos_verify_deposit_cash_v1(bigint,uuid,numeric,numeric,text)','EXECUTE') THEN RAISE EXCEPTION 'Inherited deposit bypass: pos_verify_deposit_cash_v1(bigint,uuid,numeric,numeric,text)'; END IF;
 IF has_function_privilege('neolaw_importer','neolaw.pos_attach_deposit_ack_v1(bigint,uuid,text,text,bytea,text)','EXECUTE') THEN RAISE EXCEPTION 'Inherited deposit bypass: pos_attach_deposit_ack_v1(bigint,uuid,text,text,bytea,text)'; END IF;
 IF has_function_privilege('neolaw_importer','neolaw.pos_deposit_by_key_v1(uuid)','EXECUTE') THEN RAISE EXCEPTION 'Inherited deposit bypass: pos_deposit_by_key_v1(uuid)'; END IF;
 IF has_table_privilege('neolaw_importer','neolaw.pos_deposit_attribution','INSERT') OR has_table_privilege('neolaw_importer','neolaw.pos_deposit_attribution','UPDATE') OR has_table_privilege('neolaw_importer','neolaw.pos_deposit_attribution','DELETE') THEN RAISE EXCEPTION 'Inherited attribution table privileges'; END IF;
 IF has_table_privilege('neolaw_importer','neolaw.pos_deposit_cash_attribution','INSERT') OR has_table_privilege('neolaw_importer','neolaw.pos_deposit_cash_attribution','UPDATE') OR has_table_privilege('neolaw_importer','neolaw.pos_deposit_cash_attribution','DELETE') THEN RAISE EXCEPTION 'Inherited attribution table privileges'; END IF;
 IF has_table_privilege('neolaw_importer','neolaw.pos_deposit_ack_attribution','INSERT') OR has_table_privilege('neolaw_importer','neolaw.pos_deposit_ack_attribution','UPDATE') OR has_table_privilege('neolaw_importer','neolaw.pos_deposit_ack_attribution','DELETE') THEN RAISE EXCEPTION 'Inherited attribution table privileges'; END IF;
END $$;
COMMIT;
