BEGIN;
DO $$
DECLARE a bigint; i bigint; v bigint; d bytea:=sha256(convert_to(gen_random_uuid()::text,'UTF8')); sid bigint; before_touch timestamptz; after_touch timestamptz; j jsonb;
BEGIN
 IF current_database()<>'neolaw_test' THEN RAISE EXCEPTION 'neolaw_test required'; END IF;
 SELECT s.staff_id,ident.identity_id,s.auth_version INTO STRICT a,i,v FROM neolaw_auth.staff s JOIN neolaw_auth.identities ident USING(staff_id) JOIN neolaw_auth.staff_roles sr USING(staff_id) WHERE s.active AND ident.active AND ident.provider='local' AND sr.role_code='administrator' ORDER BY s.staff_id LIMIT 1;
 sid:=neolaw_auth.issue_verified_session_v1(i,v,d,'SQL_PROBE_TEST');
 SELECT last_seen_at INTO before_touch FROM neolaw_auth.sessions WHERE session_id=sid;
 j:=neolaw_auth.session_probe_v1(d);
 IF j IS NULL OR (j->>'staffId')::bigint<>a OR (j->>'sessionId')::bigint<>sid THEN RAISE EXCEPTION 'Probe failed'; END IF;
 SELECT last_seen_at INTO after_touch FROM neolaw_auth.sessions WHERE session_id=sid;
 IF before_touch IS DISTINCT FROM after_touch THEN RAISE EXCEPTION 'Passive probe refreshed idle timer'; END IF;
 IF neolaw_auth.session_probe_v1(sha256(convert_to(gen_random_uuid()::text,'UTF8'))) IS NOT NULL THEN RAISE EXCEPTION 'Unknown digest accepted'; END IF;
 PERFORM neolaw_auth.revoke_session_v1(d);
 IF neolaw_auth.session_probe_v1(d) IS NOT NULL THEN RAISE EXCEPTION 'Revoked token accepted'; END IF;
 IF NOT has_function_privilege('neolaw_importer','neolaw_auth.session_probe_v1(bytea)','EXECUTE') THEN RAISE EXCEPTION 'Missing probe grant'; END IF;
 IF has_table_privilege('neolaw_importer','neolaw_auth.sessions','SELECT') THEN RAISE EXCEPTION 'Unexpected direct session access'; END IF;
 RAISE NOTICE 'PASS: session probe, no idle refresh, unknown/revoked rejection and restricted access';
END $$;
ROLLBACK;
