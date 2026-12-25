-- NeoLaw identity foundation v1. Database owner; test copy only.
BEGIN;
DO $$ BEGIN IF current_database() <> 'neolaw_test' THEN RAISE EXCEPTION 'neolaw_test required'; END IF; END $$;
CREATE SCHEMA neolaw_auth;
REVOKE ALL ON SCHEMA neolaw_auth FROM PUBLIC, neolaw_importer;
ALTER DEFAULT PRIVILEGES IN SCHEMA neolaw_auth REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC;
CREATE TABLE neolaw_auth.staff (
 staff_id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
 display_name text NOT NULL CHECK (length(btrim(display_name)) BETWEEN 1 AND 200),
 active boolean NOT NULL DEFAULT true,
 auth_version bigint NOT NULL DEFAULT 1 CHECK (auth_version > 0),
 created_at timestamptz NOT NULL DEFAULT clock_timestamp()
);
-- Local login names are normalized ASCII; passwords are NOT stored here in plaintext.
-- A future domain provider uses an immutable external subject (e.g. AD SID), not display name.
CREATE TABLE neolaw_auth.identities (
 identity_id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
 staff_id bigint NOT NULL REFERENCES neolaw_auth.staff,
 provider text NOT NULL CHECK (provider IN ('local','windows_domain')),
 subject text NOT NULL CHECK (length(subject) BETWEEN 1 AND 256),
 active boolean NOT NULL DEFAULT true,
 UNIQUE(provider,subject),
 CHECK(provider <> 'local' OR subject ~ '^[a-z0-9][a-z0-9._-]{0,63}$')
);
CREATE UNIQUE INDEX one_local_identity_per_staff ON neolaw_auth.identities(staff_id) WHERE provider='local';
CREATE TABLE neolaw_auth.local_credentials (
 identity_id bigint PRIMARY KEY REFERENCES neolaw_auth.identities,
 password_hash text NOT NULL CHECK(length(password_hash) BETWEEN 60 AND 1024),
 hash_scheme text NOT NULL DEFAULT 'aspnet_identity_v3' CHECK(hash_scheme='aspnet_identity_v3'),
 must_change_password boolean NOT NULL DEFAULT true,
 changed_at timestamptz NOT NULL DEFAULT clock_timestamp()
);
CREATE TABLE neolaw_auth.roles (role_code text PRIMARY KEY, description text NOT NULL);
CREATE TABLE neolaw_auth.permissions (permission_code text PRIMARY KEY, description text NOT NULL);
CREATE TABLE neolaw_auth.role_permissions (
 role_code text REFERENCES neolaw_auth.roles,
 permission_code text REFERENCES neolaw_auth.permissions,
 PRIMARY KEY(role_code,permission_code)
);
CREATE TABLE neolaw_auth.staff_roles (
 staff_id bigint REFERENCES neolaw_auth.staff,
 role_code text REFERENCES neolaw_auth.roles,
 PRIMARY KEY(staff_id,role_code)
);
INSERT INTO neolaw_auth.roles VALUES ('clerk','Routine POS operations'),('supervisor','Clerk plus financial corrections'),('administrator','Supervisor plus identity and configuration administration');
INSERT INTO neolaw_auth.permissions VALUES
 ('receipt.post','Post receipts'),('receipt.read','Browse receipts'),('receipt.print','Print receipts'),
 ('deposit.prepare','Prepare deposits'),('deposit.read','Browse deposits'),('deposit.print','Print deposit documents'),
 ('deposit.cash_verify','Verify cash counts'),('deposit.evidence.read','Retrieve bank evidence'),('deposit.evidence.write','Attach bank evidence'),
 ('receipt.void','Void receipt'),('instrument.return','Record returned instrument'),('deposit.correct','Correct deposit groups'),
 ('audit.read','Review audit'),('staff.manage','Manage staff'),('settings.manage','Manage configuration');
INSERT INTO neolaw_auth.role_permissions
 SELECT r.role_code,p.permission_code FROM neolaw_auth.roles r CROSS JOIN neolaw_auth.permissions p
 WHERE p.permission_code IN ('receipt.post','receipt.read','receipt.print','deposit.prepare','deposit.read','deposit.print','deposit.cash_verify','deposit.evidence.read','deposit.evidence.write')
 OR (r.role_code IN ('supervisor','administrator') AND p.permission_code IN ('receipt.void','instrument.return','deposit.correct','audit.read'))
 OR r.role_code='administrator';
CREATE TABLE neolaw_auth.sessions (
 session_id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
 staff_id bigint NOT NULL REFERENCES neolaw_auth.staff,
 identity_id bigint NOT NULL REFERENCES neolaw_auth.identities,
 token_digest bytea NOT NULL UNIQUE CHECK(octet_length(token_digest)=32),
 auth_version bigint NOT NULL,
 workstation text NOT NULL CHECK(length(btrim(workstation)) BETWEEN 1 AND 256),
 issued_at timestamptz NOT NULL,
 last_seen_at timestamptz NOT NULL,
 expires_at timestamptz NOT NULL,
 revoked_at timestamptz,
 CHECK(last_seen_at>=issued_at AND expires_at>issued_at AND expires_at<=issued_at+interval '12 hours'),
 CHECK(revoked_at IS NULL OR revoked_at>=issued_at)
);
CREATE INDEX sessions_staff ON neolaw_auth.sessions(staff_id);
CREATE TABLE neolaw_auth.audit_events (
 event_id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
 occurred_at timestamptz NOT NULL DEFAULT clock_timestamp(),
 staff_id bigint REFERENCES neolaw_auth.staff,
 session_id bigint REFERENCES neolaw_auth.sessions,
 event_type text NOT NULL CHECK(event_type IN ('login_success','login_failure','logout','session_revoked','staff_changed','credential_changed','role_changed','permission_denied')),
 workstation text NOT NULL CHECK(length(workstation)<=256),
 actor_db_role text NOT NULL DEFAULT session_user,
 detail jsonb NOT NULL DEFAULT '{}' CHECK(jsonb_typeof(detail)='object')
);
CREATE TRIGGER immutable_identity_audit BEFORE UPDATE OR DELETE ON neolaw_auth.audit_events FOR EACH ROW EXECUTE FUNCTION neolaw.reject_financial_mutation();
-- Invalidate sessions when authentication-sensitive attributes change. Role checks are live.
CREATE FUNCTION neolaw_auth.bump_staff_version() RETURNS trigger LANGUAGE plpgsql SET search_path=pg_catalog,pg_temp AS $$
BEGIN
 IF NEW.active IS DISTINCT FROM OLD.active THEN NEW.auth_version:=OLD.auth_version+1;
 ELSIF NEW.auth_version<OLD.auth_version THEN RAISE EXCEPTION 'auth_version cannot decrease'; END IF;
 RETURN NEW;
END $$;
CREATE TRIGGER staff_auth_version BEFORE UPDATE ON neolaw_auth.staff FOR EACH ROW EXECUTE FUNCTION neolaw_auth.bump_staff_version();
CREATE FUNCTION neolaw_auth.invalidate_identity_sessions() RETURNS trigger LANGUAGE plpgsql SET search_path=pg_catalog,pg_temp AS $$
BEGIN
 IF TG_OP='DELETE' THEN
   UPDATE neolaw_auth.staff SET auth_version=auth_version+1 WHERE staff_id=OLD.staff_id;
   RETURN OLD;
 END IF;
 IF TG_OP='UPDATE' THEN
   UPDATE neolaw_auth.staff SET auth_version=auth_version+1 WHERE staff_id IN (OLD.staff_id,NEW.staff_id);
 END IF;
 RETURN NEW;
END $$;
CREATE TRIGGER identity_invalidation AFTER UPDATE OR DELETE ON neolaw_auth.identities FOR EACH ROW EXECUTE FUNCTION neolaw_auth.invalidate_identity_sessions();
CREATE FUNCTION neolaw_auth.invalidate_credential_sessions() RETURNS trigger LANGUAGE plpgsql SET search_path=pg_catalog,pg_temp AS $$
DECLARE old_id bigint; new_id bigint;
BEGIN
 IF TG_OP<>'INSERT' THEN old_id:=OLD.identity_id; END IF;
 IF TG_OP<>'DELETE' THEN new_id:=NEW.identity_id; END IF;
 IF TG_OP<>'DELETE' AND NOT EXISTS(SELECT 1 FROM neolaw_auth.identities WHERE identity_id=new_id AND provider='local') THEN RAISE EXCEPTION 'local credentials require local identity'; END IF;
 UPDATE neolaw_auth.staff SET auth_version=auth_version+1 WHERE staff_id IN (SELECT staff_id FROM neolaw_auth.identities WHERE identity_id IN (old_id,new_id));
 IF TG_OP='DELETE' THEN RETURN OLD; END IF; RETURN NEW;
END $$;
CREATE TRIGGER credential_invalidation AFTER INSERT OR UPDATE OR DELETE ON neolaw_auth.local_credentials FOR EACH ROW EXECUTE FUNCTION neolaw_auth.invalidate_credential_sessions();
-- Trusted owner-only contract. Caller MUST have verified credentials first and pass the
-- version observed during verification. No connector grant until login enforcement exists.
-- Digest is SHA-256 of a cryptographically random 32-byte bearer token generated by connector.
CREATE FUNCTION neolaw_auth.issue_verified_session_v1(p_identity bigint,p_version bigint,p_digest bytea,p_workstation text) RETURNS bigint
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
DECLARE sid bigint; v bigint; ident neolaw_auth.identities%ROWTYPE; now_at timestamptz; result bigint;
BEGIN
 IF current_database()<>'neolaw_test' THEN RAISE EXCEPTION 'neolaw_test required'; END IF;
 SELECT * INTO STRICT ident FROM neolaw_auth.identities WHERE identity_id=p_identity;
 SELECT staff_id,auth_version INTO sid,v FROM neolaw_auth.staff WHERE staff_id=ident.staff_id AND active FOR UPDATE;
 IF sid IS NULL OR v IS DISTINCT FROM p_version OR NOT ident.active OR ident.provider<>'local' OR NOT EXISTS(SELECT 1 FROM neolaw_auth.local_credentials WHERE identity_id=p_identity AND NOT must_change_password) THEN
 RAISE EXCEPTION 'Identity not eligible for session' USING ERRCODE='28000'; END IF;
 now_at:=clock_timestamp();
 INSERT INTO neolaw_auth.sessions(staff_id,identity_id,token_digest,auth_version,workstation,issued_at,last_seen_at,expires_at)
 VALUES(sid,p_identity,p_digest,v,p_workstation,now_at,now_at,now_at+interval '12 hours') RETURNING session_id INTO result;
 INSERT INTO neolaw_auth.audit_events(staff_id,session_id,event_type,workstation) VALUES(sid,result,'login_success',p_workstation);
 RETURN result;
END $$;
-- Check current membership, expiry, inactivity and credential version; touch only on success.
-- Future callers must check within their protected financial transaction, not just at UI login.
CREATE FUNCTION neolaw_auth.authorize_session_v1(p_digest bytea,p_permission text) RETURNS bigint
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
DECLARE result bigint; now_at timestamptz:=clock_timestamp();
BEGIN
 IF current_database()<>'neolaw_test' OR p_permission IS NULL THEN RETURN NULL; END IF;
 UPDATE neolaw_auth.sessions s SET last_seen_at=greatest(s.last_seen_at,now_at)
 FROM neolaw_auth.staff u,neolaw_auth.identities i
 WHERE s.token_digest=p_digest AND s.staff_id=u.staff_id AND s.identity_id=i.identity_id AND i.staff_id=u.staff_id
 AND u.active AND i.active AND s.auth_version=u.auth_version AND s.revoked_at IS NULL
 AND now_at<s.expires_at AND now_at<s.last_seen_at+interval '30 minutes'
 AND EXISTS(SELECT 1 FROM neolaw_auth.staff_roles sr JOIN neolaw_auth.role_permissions rp USING(role_code) WHERE sr.staff_id=u.staff_id AND rp.permission_code=p_permission)
 RETURNING s.staff_id INTO result;
 RETURN result;
END $$;
CREATE FUNCTION neolaw_auth.revoke_session_v1(p_digest bytea) RETURNS boolean
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
DECLARE x neolaw_auth.sessions%ROWTYPE;
BEGIN
 IF current_database()<>'neolaw_test' THEN RETURN false; END IF;
 UPDATE neolaw_auth.sessions SET revoked_at=clock_timestamp() WHERE token_digest=p_digest AND revoked_at IS NULL RETURNING * INTO x;
 IF NOT FOUND THEN RETURN false; END IF;
 INSERT INTO neolaw_auth.audit_events(staff_id,session_id,event_type,workstation) VALUES(x.staff_id,x.session_id,'logout',x.workstation);
 RETURN true;
END $$;
REVOKE ALL ON ALL TABLES IN SCHEMA neolaw_auth FROM PUBLIC,neolaw_importer;
REVOKE ALL ON ALL SEQUENCES IN SCHEMA neolaw_auth FROM PUBLIC,neolaw_importer;
REVOKE ALL ON ALL FUNCTIONS IN SCHEMA neolaw_auth FROM PUBLIC,neolaw_importer;
COMMIT;
