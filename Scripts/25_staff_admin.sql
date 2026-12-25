BEGIN;
DO $$ BEGIN IF current_database()<>'neolaw_test' THEN RAISE EXCEPTION 'neolaw_test required'; END IF; END $$;
CREATE FUNCTION neolaw_auth.staff_admin_v1(d bytea, action text, target bigint, subject_name text, display text, role_name text, hash_value text) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
DECLARE actor bigint; sid bigint; ws text; ident bigint; result jsonb; event_name text;
BEGIN
 IF current_database()<>'neolaw_test' THEN RAISE EXCEPTION 'Test database required'; END IF;
 -- Serialize administration and login operations; never grant direct table access.
 PERFORM pg_advisory_xact_lock(21470331,23);
 actor:=neolaw_auth.authorize_session_v1(d,'staff.manage');
 IF actor IS NULL THEN RAISE EXCEPTION 'Staff administration denied' USING ERRCODE='42501'; END IF;
 SELECT session_id,workstation INTO sid,ws FROM neolaw_auth.sessions WHERE token_digest=d;
 IF action='list' THEN
 SELECT coalesce(jsonb_agg(jsonb_build_object('staffId',s.staff_id,'displayName',s.display_name,'username',i.subject,'active',s.active,'roles',(SELECT coalesce(jsonb_agg(sr.role_code ORDER BY sr.role_code),'[]'::jsonb) FROM neolaw_auth.staff_roles sr WHERE sr.staff_id=s.staff_id)) ORDER BY s.staff_id),'[]'::jsonb) INTO result FROM neolaw_auth.staff s LEFT JOIN neolaw_auth.identities i ON i.staff_id=s.staff_id AND i.provider='local';
 RETURN result;
 END IF;
 IF action IN ('create','reset') AND (hash_value IS NULL OR hash_value !~ '^AQAAAA[A-Za-z0-9+/=]+$' OR length(hash_value) NOT BETWEEN 60 AND 1024) THEN RAISE EXCEPTION 'Invalid hash' USING ERRCODE='22023'; END IF;
 IF action IN ('create','role') AND (role_name IS NULL OR NOT EXISTS(SELECT 1 FROM neolaw_auth.roles WHERE role_code=role_name)) THEN RAISE EXCEPTION 'Invalid role' USING ERRCODE='22023'; END IF;
 IF action='create' THEN
 IF subject_name IS NULL OR subject_name !~ '^[a-z0-9][a-z0-9._-]{0,63}$' OR display IS NULL OR length(btrim(display)) NOT BETWEEN 1 AND 200 THEN RAISE EXCEPTION 'Invalid identity' USING ERRCODE='22023'; END IF;
 INSERT INTO neolaw_auth.staff(display_name) VALUES(btrim(display)) RETURNING staff_id INTO target;
 INSERT INTO neolaw_auth.identities(staff_id,provider,subject) VALUES(target,'local',subject_name) RETURNING identity_id INTO ident;
 INSERT INTO neolaw_auth.local_credentials(identity_id,password_hash,must_change_password) VALUES(ident,hash_value,false);
 INSERT INTO neolaw_auth.staff_roles VALUES(target,role_name);
 event_name:='staff_changed';
 ELSE
 IF target IS NULL OR target=actor THEN RAISE EXCEPTION 'Cannot administer own account' USING ERRCODE='22023'; END IF;
 PERFORM 1 FROM neolaw_auth.staff WHERE staff_id=target FOR UPDATE;
 IF NOT FOUND THEN RAISE EXCEPTION 'Unknown staff' USING ERRCODE='22023'; END IF;
 CASE action
 WHEN 'role' THEN DELETE FROM neolaw_auth.staff_roles WHERE staff_id=target; INSERT INTO neolaw_auth.staff_roles VALUES(target,role_name); event_name:='role_changed';
 WHEN 'disable' THEN UPDATE neolaw_auth.staff SET active=false WHERE staff_id=target; event_name:='staff_changed';
 WHEN 'enable' THEN UPDATE neolaw_auth.staff SET active=true WHERE staff_id=target; event_name:='staff_changed';
 WHEN 'reset' THEN UPDATE neolaw_auth.local_credentials SET password_hash=hash_value,changed_at=clock_timestamp(),must_change_password=false WHERE identity_id=(SELECT identity_id FROM neolaw_auth.identities WHERE staff_id=target AND provider='local'); IF NOT FOUND THEN RAISE EXCEPTION 'Local identity required' USING ERRCODE='22023'; END IF; event_name:='credential_changed';
 ELSE RAISE EXCEPTION 'Invalid action' USING ERRCODE='22023';
 END CASE;
 UPDATE neolaw_auth.sessions SET revoked_at=clock_timestamp() WHERE staff_id=target AND revoked_at IS NULL;
 END IF;
 INSERT INTO neolaw_auth.audit_events(staff_id,session_id,event_type,workstation,detail) VALUES(actor,sid,event_name,ws,jsonb_build_object('action',action,'targetStaffId',target,'role',CASE WHEN action IN ('create','role') THEN role_name ELSE NULL END));
 RETURN jsonb_build_object('staffId',target,'action',action);
END $$;
-- Password change is bound to the session's identity and the credential version observed during verification.
CREATE FUNCTION neolaw_auth.self_password_v1(d bytea, identity_key bigint, version_key bigint, new_hash text) RETURNS boolean
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
DECLARE x neolaw_auth.sessions%ROWTYPE;
BEGIN
 IF current_database()<>'neolaw_test' THEN RETURN false; END IF;
 PERFORM pg_advisory_xact_lock(21470331,23);
 IF neolaw_auth.session_info_v1(d) IS NULL THEN RETURN false; END IF;
 SELECT * INTO x FROM neolaw_auth.sessions WHERE token_digest=d;
 IF x.identity_id IS DISTINCT FROM identity_key OR x.auth_version IS DISTINCT FROM version_key OR new_hash IS NULL OR new_hash !~ '^AQAAAA[A-Za-z0-9+/=]+$' OR length(new_hash) NOT BETWEEN 60 AND 1024 THEN RETURN false; END IF;
 UPDATE neolaw_auth.local_credentials SET password_hash=new_hash,changed_at=clock_timestamp(),must_change_password=false WHERE identity_id=identity_key;
 IF NOT FOUND THEN RETURN false; END IF;
 UPDATE neolaw_auth.sessions SET revoked_at=clock_timestamp() WHERE staff_id=x.staff_id AND revoked_at IS NULL;
 INSERT INTO neolaw_auth.audit_events(staff_id,session_id,event_type,workstation,detail) VALUES(x.staff_id,x.session_id,'credential_changed',x.workstation,jsonb_build_object('action','self_change'));
 RETURN true;
END $$;
REVOKE ALL ON FUNCTION neolaw_auth.staff_admin_v1(bytea,text,bigint,text,text,text,text),neolaw_auth.self_password_v1(bytea,bigint,bigint,text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION neolaw_auth.staff_admin_v1(bytea,text,bigint,text,text,text,text),neolaw_auth.self_password_v1(bytea,bigint,bigint,text) TO neolaw_importer;
COMMIT;
