BEGIN;
DO $$ BEGIN IF current_database()<>'neolaw_test' THEN RAISE EXCEPTION 'Test database required'; END IF; END $$;
CREATE FUNCTION neolaw_auth.session_probe_v1(p_digest bytea) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
DECLARE x neolaw_auth.sessions%ROWTYPE; t timestamptz:=clock_timestamp(); result jsonb;
BEGIN
 IF current_database()<>'neolaw_test' THEN RETURN NULL; END IF;
 SELECT s.* INTO x FROM neolaw_auth.sessions s,neolaw_auth.staff u,neolaw_auth.identities i
 WHERE s.token_digest=p_digest AND s.staff_id=u.staff_id AND s.identity_id=i.identity_id AND i.staff_id=u.staff_id
 AND u.active AND i.active AND s.auth_version=u.auth_version AND s.revoked_at IS NULL AND t<s.expires_at AND t<s.last_seen_at+interval '30 minutes';
 IF NOT FOUND THEN RETURN NULL; END IF;
 SELECT jsonb_build_object('staffId',u.staff_id,'displayName',u.display_name,'sessionId',x.session_id,'workstation',x.workstation,'expiresAt',x.expires_at,
 'roles',coalesce((SELECT jsonb_agg(role_code ORDER BY role_code) FROM neolaw_auth.staff_roles WHERE staff_id=u.staff_id),'[]'::jsonb),
 'permissions',coalesce((SELECT jsonb_agg(p.permission_code ORDER BY p.permission_code) FROM (SELECT DISTINCT rp.permission_code FROM neolaw_auth.staff_roles sr JOIN neolaw_auth.role_permissions rp USING(role_code) WHERE sr.staff_id=u.staff_id) p),'[]'::jsonb))
 INTO result FROM neolaw_auth.staff u WHERE u.staff_id=x.staff_id;
 RETURN result;
END $$;
REVOKE ALL ON FUNCTION neolaw_auth.session_probe_v1(bytea) FROM PUBLIC,neolaw_importer;
GRANT EXECUTE ON FUNCTION neolaw_auth.session_probe_v1(bytea) TO neolaw_importer;
COMMIT;
