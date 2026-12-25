-- Run as database owner. Synthetic rows only; everything rolls back.
BEGIN;
DO $$
DECLARE u bigint; i bigint; v bigint; s bigint; d bytea:=sha256(convert_to('synthetic token 1','UTF8')); d2 bytea:=sha256(convert_to('synthetic token 2','UTF8')); d3 bytea:=sha256(convert_to('synthetic token 3','UTF8')); d4 bytea:=sha256(convert_to('synthetic token 4','UTF8')); d5 bytea:=sha256(convert_to('synthetic token 5','UTF8')); rejected boolean:=false;
BEGIN
 IF current_database()<>'neolaw_test' THEN RAISE EXCEPTION 'neolaw_test required'; END IF;
 INSERT INTO neolaw_auth.staff(display_name) VALUES('Synthetic Clerk') RETURNING staff_id INTO u;
 INSERT INTO neolaw_auth.identities(staff_id,provider,subject) VALUES(u,'local','synthetic.identity.smoke') RETURNING identity_id INTO i;
 -- Dummy hash is intentionally not a usable credential. No actual password verification in this release.
 INSERT INTO neolaw_auth.local_credentials(identity_id,password_hash,must_change_password) VALUES(i,repeat('X',100),false);
 INSERT INTO neolaw_auth.staff_roles VALUES(u,'clerk');
 SELECT auth_version INTO v FROM neolaw_auth.staff WHERE staff_id=u;
 s:=neolaw_auth.issue_verified_session_v1(i,v,d,'SMOKE');
 IF neolaw_auth.authorize_session_v1(d,'receipt.post') IS DISTINCT FROM u OR neolaw_auth.authorize_session_v1(d,'receipt.void') IS NOT NULL THEN RAISE EXCEPTION 'clerk authorization failed'; END IF;
 INSERT INTO neolaw_auth.staff_roles VALUES(u,'supervisor');
 IF neolaw_auth.authorize_session_v1(d,'instrument.return') IS DISTINCT FROM u THEN RAISE EXCEPTION 'supervisor authorization failed'; END IF;
 DELETE FROM neolaw_auth.staff_roles WHERE staff_id=u AND role_code='supervisor';
 IF neolaw_auth.authorize_session_v1(d,'instrument.return') IS NOT NULL THEN RAISE EXCEPTION 'live permission removal failed'; END IF;
 IF neolaw_auth.authorize_session_v1(d2,'receipt.post') IS NOT NULL THEN RAISE EXCEPTION 'unknown token accepted'; END IF;
 IF NOT neolaw_auth.revoke_session_v1(d) OR neolaw_auth.authorize_session_v1(d,'receipt.post') IS NOT NULL OR neolaw_auth.revoke_session_v1(d) THEN RAISE EXCEPTION 'logout failed'; END IF;
 s:=neolaw_auth.issue_verified_session_v1(i,v,d2,'SMOKE');
 UPDATE neolaw_auth.sessions SET issued_at=clock_timestamp()-interval '1 hour',last_seen_at=clock_timestamp()-interval '31 minutes',expires_at=clock_timestamp()+interval '10 hours' WHERE session_id=s;
 IF neolaw_auth.authorize_session_v1(d2,'receipt.post') IS NOT NULL THEN RAISE EXCEPTION 'idle expiry failed'; END IF;
 s:=neolaw_auth.issue_verified_session_v1(i,v,d3,'SMOKE');
 UPDATE neolaw_auth.sessions SET issued_at=clock_timestamp()-interval '13 hours',last_seen_at=clock_timestamp()-interval '1 minute',expires_at=clock_timestamp()-interval '1 hour 1 minute' WHERE session_id=s;
 IF neolaw_auth.authorize_session_v1(d3,'receipt.post') IS NOT NULL THEN RAISE EXCEPTION 'absolute expiry failed'; END IF;
 s:=neolaw_auth.issue_verified_session_v1(i,v,d4,'SMOKE');
 UPDATE neolaw_auth.local_credentials SET password_hash=repeat('Y',100) WHERE identity_id=i;
 IF neolaw_auth.authorize_session_v1(d4,'receipt.post') IS NOT NULL THEN RAISE EXCEPTION 'credential invalidation failed'; END IF;
 BEGIN PERFORM neolaw_auth.issue_verified_session_v1(i,v,d5,'SMOKE'); EXCEPTION WHEN invalid_authorization_specification THEN rejected:=true; END;
 IF NOT rejected THEN RAISE EXCEPTION 'stale credential version accepted'; END IF;
 SELECT auth_version INTO v FROM neolaw_auth.staff WHERE staff_id=u;
 s:=neolaw_auth.issue_verified_session_v1(i,v,d5,'SMOKE');
 UPDATE neolaw_auth.staff SET active=false WHERE staff_id=u;
 UPDATE neolaw_auth.staff SET active=true WHERE staff_id=u;
 IF neolaw_auth.authorize_session_v1(d5,'receipt.post') IS NOT NULL THEN RAISE EXCEPTION 'disabled session revived'; END IF;
 rejected:=false;
 BEGIN UPDATE neolaw_auth.audit_events SET workstation='changed' WHERE staff_id=u; EXCEPTION WHEN object_not_in_prerequisite_state THEN rejected:=true; END;
 IF NOT rejected THEN RAISE EXCEPTION 'audit mutation allowed'; END IF;
 IF has_schema_privilege('neolaw_importer','neolaw_auth','USAGE') OR has_table_privilege('neolaw_importer','neolaw_auth.local_credentials','SELECT') OR has_function_privilege('neolaw_importer','neolaw_auth.issue_verified_session_v1(bigint,bigint,bytea,text)','EXECUTE') THEN RAISE EXCEPTION 'connector prematurely privileged'; END IF;
 RAISE NOTICE 'PASS: role checks, live removal, unknown token, logout, idle/absolute expiry, credential invalidation, disabled-account invalidation, immutable audit, restricted connector';
END $$;
ROLLBACK;
SELECT current_database() AS database_name,
 (SELECT count(*) FROM neolaw_auth.staff) AS staff_count,
 (SELECT count(*) FROM neolaw_auth.sessions) AS session_count,
 (SELECT count(*) FROM neolaw_auth.roles) AS role_count,
 (SELECT count(*) FROM neolaw_auth.permissions) AS permission_count,
 has_schema_privilege('neolaw_importer','neolaw_auth','USAGE') AS connector_schema_access,
 (SELECT count(*) FROM neolaw.pos_receipts) AS posted_receipts,
 (SELECT next_number FROM neolaw.pos_receipt_number_control WHERE singleton) AS next_receipt_number,
 (SELECT count(*) FROM neolaw.fin_corrections) AS corrections;
