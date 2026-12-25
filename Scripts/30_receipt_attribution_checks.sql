-- Owner authorized to SET ROLE neolaw_importer. Stop connector; all test changes roll back.
BEGIN;
DO $$ BEGIN IF current_database()<>'neolaw_test' THEN RAISE EXCEPTION 'neolaw_test required'; END IF; END $$;
CREATE TEMP TABLE attribution_baseline ON COMMIT DROP AS SELECT
 (SELECT count(*) FROM neolaw.pos_receipts) AS receipts,
 (SELECT count(*) FROM neolaw.pos_receipt_attribution) AS actors,
 (SELECT next_number FROM neolaw.pos_receipt_number_control WHERE singleton) AS next_number;
CREATE TEMP TABLE attribution_context (k uuid, owner_scope text, snap jsonb, digest bytea, retry_digest bytea, denied_digest bytea, denied_scope text, actor bigint, sid bigint) ON COMMIT DROP;
DO $$
DECLARE a bigint; i bigint; v bigint; h text; k uuid:=gen_random_uuid();
 d bytea:=sha256(convert_to(gen_random_uuid()::text,'UTF8')); d2 bytea:=sha256(convert_to(gen_random_uuid()::text,'UTF8'));
 dn bytea:=sha256(convert_to(gen_random_uuid()::text,'UTF8')); sid bigint; denied_staff bigint; denied_identity bigint;
 client bigint; attorney bigint; snap jsonb; scope text;
BEGIN
 SELECT s.staff_id,ident.identity_id,s.auth_version,c.password_hash INTO STRICT a,i,v,h FROM neolaw_auth.staff s
 JOIN neolaw_auth.identities ident USING(staff_id) JOIN neolaw_auth.local_credentials c USING(identity_id)
 JOIN neolaw_auth.staff_roles sr USING(staff_id) WHERE s.active AND ident.active AND ident.provider='local'
 AND sr.role_code='administrator' AND NOT c.must_change_password ORDER BY s.staff_id LIMIT 1;
 sid:=neolaw_auth.issue_verified_session_v1(i,v,d,'SQL_ATTRIBUTION_TEST');
 PERFORM neolaw_auth.issue_verified_session_v1(i,v,d2,'SQL_RETRY_TEST');
 INSERT INTO neolaw_auth.staff(display_name) VALUES('Synthetic no-permission operator') RETURNING staff_id INTO denied_staff;
 INSERT INTO neolaw_auth.identities(staff_id,provider,subject) VALUES(denied_staff,'local','test_'||replace(gen_random_uuid()::text,'-','')) RETURNING identity_id INTO denied_identity;
 INSERT INTO neolaw_auth.local_credentials(identity_id,password_hash,must_change_password) VALUES(denied_identity,h,false);
 SELECT auth_version INTO v FROM neolaw_auth.staff WHERE staff_id=denied_staff;
 PERFORM neolaw_auth.issue_verified_session_v1(denied_identity,v,dn,'SQL_DENIED_TEST');
 SELECT min(clio_contact_id) INTO client FROM clio_source.contacts WHERE clio_contact_id>0;
 SELECT min(attorney_id) INTO attorney FROM directory.attorneys WHERE is_active;
 IF client IS NULL OR attorney IS NULL OR NOT neolaw.pos_posting_ready_v1() THEN RAISE EXCEPTION 'Directory and initialized receipt numbering required'; END IF;
 scope:='staff:'||a::text;
 snap:=jsonb_build_object('clientId',client,'clientName','SYNTHETIC ATTRIBUTION TEST','matterId',NULL,'matterText','','attorneyId',attorney,
 'account','Trust','purpose','Attribution smoke test','allocationAmount','','method','Cash','amount','12.34','reference','','thirdPartyName','','memo','ROLLBACK TEST','allocations','[]'::jsonb,'instruments','[]'::jsonb);
 INSERT INTO neolaw.pos_receipt_drafts(draft_key,workstation_user,client_id,snapshot) VALUES(k,scope,client,snap);
 INSERT INTO attribution_context VALUES(k,scope,snap,d,d2,dn,'staff:'||denied_staff::text,a,sid);
END $$;
GRANT SELECT ON attribution_context TO neolaw_importer;
CREATE TEMP TABLE attribution_results (receipt_id bigint, receipt_number bigint) ON COMMIT DROP;
GRANT SELECT,INSERT ON attribution_results TO neolaw_importer;
SET LOCAL ROLE neolaw_importer;
DO $$ DECLARE t record; r record; replay record; BEGIN
 SELECT * INTO STRICT t FROM pg_temp.attribution_context;
 IF has_function_privilege(current_user,'neolaw.pos_post_saved_draft_v1(uuid,text,jsonb)','EXECUTE') OR
 has_function_privilege(current_user,'neolaw.post_receipt_v1(uuid,jsonb,jsonb)','EXECUTE') OR
 has_table_privilege(current_user,'neolaw.pos_receipt_attribution','INSERT') THEN RAISE EXCEPTION 'Legacy bypass available'; END IF;
 BEGIN PERFORM neolaw.pos_post_authenticated_v1(sha256(convert_to('unknown','UTF8')),t.k,t.owner_scope,t.snap); RAISE EXCEPTION 'Unknown token accepted'; EXCEPTION WHEN SQLSTATE '28000' THEN NULL; END;
 BEGIN PERFORM neolaw.pos_post_authenticated_v1(t.digest,t.k,'staff:0',t.snap); RAISE EXCEPTION 'Wrong owner accepted'; EXCEPTION WHEN insufficient_privilege THEN NULL; END;
 BEGIN PERFORM neolaw.pos_post_authenticated_v1(t.denied_digest,t.k,t.denied_scope,t.snap); RAISE EXCEPTION 'Unauthorized operator accepted'; EXCEPTION WHEN insufficient_privilege THEN NULL; END;
 BEGIN PERFORM neolaw.pos_post_authenticated_v1(t.digest,t.k,t.owner_scope,t.snap||'{"memo":"stale"}'::jsonb); RAISE EXCEPTION 'Stale snapshot accepted'; EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
 SELECT * INTO STRICT r FROM neolaw.pos_post_authenticated_v1(t.digest,t.k,t.owner_scope,t.snap);
 SELECT * INTO STRICT replay FROM neolaw.pos_post_authenticated_v1(t.retry_digest,t.k,t.owner_scope,t.snap);
 IF r.replayed OR NOT replay.replayed OR r.receipt_id<>replay.receipt_id OR r.receipt_number<>replay.receipt_number THEN RAISE EXCEPTION 'Replay mismatch'; END IF;
 INSERT INTO pg_temp.attribution_results VALUES(r.receipt_id,r.receipt_number);
 PERFORM neolaw_auth.revoke_session_v1(t.digest);
 BEGIN PERFORM neolaw.pos_post_authenticated_v1(t.digest,t.k,t.owner_scope,t.snap); RAISE EXCEPTION 'Revoked token accepted'; EXCEPTION WHEN SQLSTATE '28000' THEN NULL; END;
 RAISE NOTICE 'PASS: restricted role, invalid/revoked token, owner, stale snapshot, posting and replay';
END $$;
RESET ROLE;
DO $$ DECLARE t record; r record; b record; a record; BEGIN
 SELECT * INTO STRICT t FROM attribution_context; SELECT * INTO STRICT r FROM attribution_results; SELECT * INTO STRICT b FROM attribution_baseline;
 SELECT * INTO STRICT a FROM neolaw.pos_receipt_attribution x WHERE x.receipt_id=r.receipt_id;
 IF a.staff_id<>t.actor OR a.session_id<>t.sid OR a.workstation<>'SQL_ATTRIBUTION_TEST' THEN RAISE EXCEPTION 'Original attribution not preserved'; END IF;
 IF (SELECT count(*) FROM neolaw.pos_receipts)<>b.receipts+1 OR (SELECT count(*) FROM neolaw.pos_receipt_attribution)<>b.actors+1 OR
 (SELECT next_number FROM neolaw.pos_receipt_number_control WHERE singleton)<>b.next_number+1 THEN RAISE EXCEPTION 'Unexpected posting count'; END IF;
 BEGIN UPDATE neolaw.pos_receipt_attribution SET workstation='CHANGED' WHERE receipt_id=r.receipt_id; RAISE EXCEPTION 'Attribution changed'; EXCEPTION WHEN SQLSTATE '55000' THEN NULL; END;
 BEGIN DELETE FROM neolaw.pos_receipt_attribution WHERE receipt_id=r.receipt_id; RAISE EXCEPTION 'Attribution deleted'; EXCEPTION WHEN SQLSTATE '55000' THEN NULL; END;
 RAISE NOTICE 'PASS: original actor/session/workstation, one receipt/number and immutable attribution';
END $$;
SET CONSTRAINTS ALL IMMEDIATE;
ROLLBACK;
SELECT current_database() AS database_name,(SELECT count(*) FROM neolaw.pos_receipt_attribution) AS attributed_receipts,
 (SELECT count(*) FROM neolaw.pos_receipts) AS receipts,(SELECT next_number FROM neolaw.pos_receipt_number_control WHERE singleton) AS next_receipt_number;
