-- Test-only authentication adapter. Run as the same owner as migration 21.
BEGIN;
DO $$ BEGIN IF current_database()<>'neolaw_test' THEN RAISE EXCEPTION 'neolaw_test required'; END IF; END $$;
CREATE INDEX auth_recent_failures ON neolaw_auth.audit_events(occurred_at) WHERE event_type='login_failure';
CREATE INDEX auth_subject_failures ON neolaw_auth.audit_events((detail->>'subject'),occurred_at) WHERE event_type='login_failure';
-- Owner-only bootstrap; serialize against concurrent bootstrap attempts.
CREATE FUNCTION neolaw_auth.bootstrap_admin_v1(p_subject text,p_display text,p_hash text) RETURNS bigint
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
DECLARE u bigint; i bigint;
BEGIN
 IF current_database()<>'neolaw_test' THEN RAISE EXCEPTION 'neolaw_test required'; END IF;
 LOCK TABLE neolaw_auth.staff IN SHARE ROW EXCLUSIVE MODE;
 IF EXISTS(SELECT 1 FROM neolaw_auth.staff) THEN RAISE EXCEPTION 'Bootstrap requires empty staff directory'; END IF;
 IF p_hash IS NULL OR p_hash !~ '^AQAAAA[A-Za-z0-9+/=]+$' OR length(p_hash) NOT BETWEEN 60 AND 1024 THEN RAISE EXCEPTION 'Expected ASP.NET Identity V3 hash'; END IF;
 INSERT INTO neolaw_auth.staff(display_name) VALUES(p_display) RETURNING staff_id INTO u;
 INSERT INTO neolaw_auth.identities(staff_id,provider,subject) VALUES(u,'local',p_subject) RETURNING identity_id INTO i;
 INSERT INTO neolaw_auth.local_credentials(identity_id,password_hash,must_change_password) VALUES(i,p_hash,false);
 INSERT INTO neolaw_auth.staff_roles VALUES(u,'administrator');
 INSERT INTO neolaw_auth.audit_events(staff_id,event_type,workstation,detail) VALUES(u,'staff_changed','OWNER_BOOTSTRAP',jsonb_build_object('action','initial_administrator'));
 RETURN u;
END $$;
-- Trusted connector only. Must be used in one transaction through password verification,
-- failure recording or issuance. Global try-lock prevents parallel password hashing and
-- concurrent rate-limit races across service instances. Busy returns HTTP 429.
CREATE FUNCTION neolaw_auth.login_candidate_v1(p_subject text) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
DECLARE x jsonb; cutoff timestamptz:=clock_timestamp()-interval '5 minutes';
BEGIN
 IF current_database()<>'neolaw_test' OR p_subject IS NULL OR p_subject !~ '^[a-z0-9][a-z0-9._-]{0,63}$' THEN RETURN jsonb_build_object('status','invalid'); END IF;
 IF NOT pg_try_advisory_xact_lock(21470331,23) THEN RETURN jsonb_build_object('status','busy'); END IF;
 IF (SELECT count(*) FROM neolaw_auth.audit_events WHERE event_type='login_failure' AND occurred_at>=cutoff)>=30
 OR (SELECT count(*) FROM neolaw_auth.audit_events WHERE event_type='login_failure' AND occurred_at>=cutoff AND detail->>'subject'=p_subject)>=5 THEN
 RETURN jsonb_build_object('status','throttled'); END IF;
 SELECT jsonb_build_object('status','candidate','identityId',i.identity_id,'authVersion',s.auth_version,'passwordHash',c.password_hash,'eligible',s.active AND i.active AND NOT c.must_change_password)
 INTO x FROM neolaw_auth.identities i JOIN neolaw_auth.staff s USING(staff_id) JOIN neolaw_auth.local_credentials c USING(identity_id)
 WHERE i.provider='local' AND i.subject=p_subject;
 RETURN coalesce(x,jsonb_build_object('status','unknown'));
END $$;
CREATE FUNCTION neolaw_auth.record_login_failure_v1(p_subject text,p_workstation text) RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
BEGIN
 IF current_database()<>'neolaw_test' OR p_subject IS NULL OR p_subject !~ '^[a-z0-9][a-z0-9._-]{0,63}$' OR p_workstation IS NULL OR length(btrim(p_workstation)) NOT BETWEEN 1 AND 256 THEN RAISE EXCEPTION 'Invalid login failure record'; END IF;
 INSERT INTO neolaw_auth.audit_events(staff_id,event_type,workstation,detail)
 SELECT (SELECT staff_id FROM neolaw_auth.identities WHERE provider='local' AND subject=p_subject),'login_failure',p_workstation,jsonb_build_object('subject',p_subject);
END $$;
CREATE FUNCTION neolaw_auth.session_info_v1(p_digest bytea) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
DECLARE x neolaw_auth.sessions%ROWTYPE; t timestamptz:=clock_timestamp(); result jsonb;
BEGIN
 IF current_database()<>'neolaw_test' THEN RETURN NULL; END IF;
 UPDATE neolaw_auth.sessions s SET last_seen_at=greatest(s.last_seen_at,t)
 FROM neolaw_auth.staff u,neolaw_auth.identities i
 WHERE s.token_digest=p_digest AND s.staff_id=u.staff_id AND s.identity_id=i.identity_id AND i.staff_id=u.staff_id
 AND u.active AND i.active AND s.auth_version=u.auth_version AND s.revoked_at IS NULL AND t<s.expires_at AND t<s.last_seen_at+interval '30 minutes'
 RETURNING s.* INTO x;
 IF NOT FOUND THEN RETURN NULL; END IF;
 SELECT jsonb_build_object('staffId',u.staff_id,'displayName',u.display_name,'sessionId',x.session_id,'workstation',x.workstation,'expiresAt',x.expires_at,
 'roles',coalesce((SELECT jsonb_agg(role_code ORDER BY role_code) FROM neolaw_auth.staff_roles WHERE staff_id=u.staff_id),'[]'::jsonb),
 'permissions',coalesce((SELECT jsonb_agg(p.permission_code ORDER BY p.permission_code) FROM (SELECT DISTINCT rp.permission_code FROM neolaw_auth.staff_roles sr JOIN neolaw_auth.role_permissions rp USING(role_code) WHERE sr.staff_id=u.staff_id) p),'[]'::jsonb))
 INTO result FROM neolaw_auth.staff u WHERE u.staff_id=x.staff_id;
 RETURN result;
END $$;
REVOKE ALL ON ALL FUNCTIONS IN SCHEMA neolaw_auth FROM PUBLIC,neolaw_importer;
GRANT USAGE ON SCHEMA neolaw_auth TO neolaw_importer;
GRANT EXECUTE ON FUNCTION neolaw_auth.login_candidate_v1(text),neolaw_auth.record_login_failure_v1(text,text),neolaw_auth.issue_verified_session_v1(bigint,bigint,bytea,text),neolaw_auth.session_info_v1(bytea),neolaw_auth.revoke_session_v1(bytea) TO neolaw_importer;
COMMIT;
