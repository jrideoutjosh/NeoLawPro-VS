-- Run as owner with SET ROLE privilege, before bootstrapping real test admin.
BEGIN;
DO $$ DECLARE u bigint; rejected boolean:=false; BEGIN
 IF current_database()<>'neolaw_test' OR EXISTS(SELECT 1 FROM neolaw_auth.staff) THEN RAISE EXCEPTION 'Empty test staff directory required'; END IF;
 u:=neolaw_auth.bootstrap_admin_v1('smoke.admin','Smoke administrator','AQAAAA'||repeat('A',90));
 BEGIN PERFORM neolaw_auth.bootstrap_admin_v1('smoke.second','Second','AQAAAA'||repeat('A',90)); EXCEPTION WHEN raise_exception THEN rejected:=true; END;
 IF NOT rejected OR NOT EXISTS(SELECT 1 FROM neolaw_auth.staff_roles WHERE staff_id=u AND role_code='administrator') THEN RAISE EXCEPTION 'Bootstrap contract failed'; END IF;
 IF has_table_privilege('neolaw_importer','neolaw_auth.local_credentials','SELECT') OR has_table_privilege('neolaw_importer','neolaw_auth.sessions','INSERT') OR has_function_privilege('neolaw_importer','neolaw_auth.bootstrap_admin_v1(text,text,text)','EXECUTE') THEN RAISE EXCEPTION 'Excessive connector privileges'; END IF;
 RAISE NOTICE 'PASS: one-time bootstrap and restricted grants';
END $$;
SET LOCAL ROLE neolaw_importer;
DO $$ DECLARE x jsonb; d bytea:=decode(repeat('AB',32),'hex'); sid bigint; n int; BEGIN
 x:=neolaw_auth.login_candidate_v1('smoke.admin');
 IF x->>'status' IS DISTINCT FROM 'candidate' OR x->>'eligible' IS DISTINCT FROM 'true' THEN RAISE EXCEPTION 'Candidate lookup failed'; END IF;
 sid:=neolaw_auth.issue_verified_session_v1((x->>'identityId')::bigint,(x->>'authVersion')::bigint,d,'SMOKE');
 x:=neolaw_auth.session_info_v1(d);
 IF (x->>'sessionId')::bigint IS DISTINCT FROM sid OR NOT (x->'permissions' ? 'staff.manage') THEN RAISE EXCEPTION 'Session info failed'; END IF;
 IF NOT neolaw_auth.revoke_session_v1(d) OR neolaw_auth.session_info_v1(d) IS NOT NULL THEN RAISE EXCEPTION 'Logout failed'; END IF;
 IF neolaw_auth.login_candidate_v1('smoke.unknown')->>'status' IS DISTINCT FROM 'unknown' THEN RAISE EXCEPTION 'Unknown lookup failed'; END IF;
 FOR n IN 1..5 LOOP PERFORM neolaw_auth.record_login_failure_v1('smoke.unknown','SMOKE'); END LOOP;
 IF neolaw_auth.login_candidate_v1('smoke.unknown')->>'status' IS DISTINCT FROM 'throttled' THEN RAISE EXCEPTION 'Throttle failed'; END IF;
 RAISE NOTICE 'PASS: restricted lookup, issuance, live permissions, logout, unknown account, throttle';
END $$;
RESET ROLE;
ROLLBACK;
SELECT current_database() AS database_name,(SELECT count(*) FROM neolaw_auth.staff) AS staff_count,(SELECT count(*) FROM neolaw_auth.sessions) AS session_count,has_table_privilege('neolaw_importer','neolaw_auth.local_credentials','SELECT') AS direct_hash_access,has_function_privilege('neolaw_importer','neolaw_auth.bootstrap_admin_v1(text,text,text)','EXECUTE') AS can_bootstrap;
