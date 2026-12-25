-- Database owner; test-only; install while connector and all desktop clients are stopped.
BEGIN;
DO $$ BEGIN IF current_database()<>'neolaw_test' THEN RAISE EXCEPTION 'neolaw_test required'; END IF; END $$;
CREATE TABLE neolaw.pos_receipt_attribution (
 receipt_id bigint PRIMARY KEY REFERENCES neolaw.pos_receipts(receipt_id),
 staff_id bigint NOT NULL REFERENCES neolaw_auth.staff(staff_id),
 session_id bigint NOT NULL REFERENCES neolaw_auth.sessions(session_id),
 workstation text NOT NULL CHECK(length(btrim(workstation)) BETWEEN 1 AND 256),
 recorded_at timestamptz NOT NULL DEFAULT clock_timestamp()
);
CREATE TRIGGER immutable_receipt_attribution BEFORE UPDATE OR DELETE ON neolaw.pos_receipt_attribution
 FOR EACH ROW EXECUTE FUNCTION neolaw.reject_financial_mutation();
REVOKE ALL ON TABLE neolaw.pos_receipt_attribution FROM PUBLIC,neolaw_importer;
CREATE FUNCTION neolaw.pos_post_authenticated_v1(p_digest bytea,p_key uuid,p_owner text,p_expected jsonb)
RETURNS TABLE(receipt_id bigint,receipt_number bigint,replayed boolean)
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
DECLARE identity_info jsonb; actor bigint; sid bigint; ws text; r record;
BEGIN
 IF current_database()<>'neolaw_test' OR p_digest IS NULL OR octet_length(p_digest)<>32 THEN
   RAISE EXCEPTION 'Receipt session invalid.' USING ERRCODE='28000'; END IF;
 -- Same lock namespace as login, staff_admin_v1 and self_password_v1.
 -- Shared lock allows concurrent postings; account/role/password mutations take exclusive lock.
 -- session_info_v1 updates and locks the session row until commit, serializing logout.
 PERFORM pg_advisory_xact_lock_shared(21470331,23);
 identity_info:=neolaw_auth.session_info_v1(p_digest);
 IF identity_info IS NULL THEN RAISE EXCEPTION 'Receipt session invalid.' USING ERRCODE='28000'; END IF;
 actor:=(identity_info->>'staffId')::bigint;
 sid:=(identity_info->>'sessionId')::bigint;
 ws:=identity_info->>'workstation';
 IF actor IS NULL OR p_owner IS DISTINCT FROM ('staff:'||actor::text) OR
    NOT coalesce((identity_info->'permissions') ? 'receipt.post',false) THEN
   RAISE EXCEPTION 'Receipt authorization denied.' USING ERRCODE='42501'; END IF;
 SELECT * INTO STRICT r FROM neolaw.pos_post_saved_draft_v1(p_key,p_owner,p_expected);
 IF NOT r.replayed THEN
   INSERT INTO neolaw.pos_receipt_attribution(receipt_id,staff_id,session_id,workstation)
     VALUES(r.receipt_id,actor,sid,ws);
 END IF;
 -- Replay never backfills legacy receipts or replaces the original actor/session.
 RETURN QUERY SELECT r.receipt_id,r.receipt_number,r.replayed;
END $$;
REVOKE ALL ON FUNCTION neolaw.pos_post_authenticated_v1(bytea,uuid,text,jsonb) FROM PUBLIC,neolaw_importer;
GRANT EXECUTE ON FUNCTION neolaw.pos_post_authenticated_v1(bytea,uuid,text,jsonb) TO neolaw_importer;
REVOKE EXECUTE ON FUNCTION neolaw.pos_post_saved_draft_v1(uuid,text,jsonb),neolaw.post_receipt_v1(uuid,jsonb,jsonb) FROM PUBLIC,neolaw_importer;
DO $$ BEGIN
 IF has_function_privilege('neolaw_importer','neolaw.pos_post_saved_draft_v1(uuid,text,jsonb)','EXECUTE') OR
    has_function_privilege('neolaw_importer','neolaw.post_receipt_v1(uuid,jsonb,jsonb)','EXECUTE') OR
    has_table_privilege('neolaw_importer','neolaw.pos_receipt_attribution','INSERT') THEN
    RAISE EXCEPTION 'Unexpected inherited posting or attribution privilege'; END IF;
END $$;
COMMIT;
