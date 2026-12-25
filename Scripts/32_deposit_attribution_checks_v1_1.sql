-- Database owner; connector stopped. All fixture rows roll back. Identity sequences may advance.
BEGIN;
DO $$ BEGIN IF current_database()<>'neolaw_test' THEN RAISE EXCEPTION 'neolaw_test required'; END IF; END $$;
CREATE TEMP TABLE attribution_baseline ON COMMIT DROP AS SELECT
 (SELECT count(*) FROM neolaw.pos_deposit_groups) AS groups,
 (SELECT count(*) FROM neolaw.pos_deposit_cash_counts) AS counts,
 (SELECT count(*) FROM neolaw.pos_deposit_ack_documents) AS documents,
 (SELECT count(*) FROM neolaw.pos_deposit_attribution) AS group_actors,
 (SELECT count(*) FROM neolaw.pos_deposit_cash_attribution) AS cash_actors,
 (SELECT count(*) FROM neolaw.pos_deposit_ack_attribution) AS ack_actors;
CREATE TEMP TABLE attribution_context (k uuid, owner_scope text, snap jsonb, digest bytea, retry_digest bytea, denied_digest bytea, denied_scope text, actor bigint, sid bigint, second_digest bytea, second_actor bigint, second_sid bigint, group_key uuid) ON COMMIT DROP;
DO $$
DECLARE a bigint; i bigint; v bigint; h text; k uuid:=gen_random_uuid();
 d bytea:=sha256(convert_to(gen_random_uuid()::text,'UTF8')); d2 bytea:=sha256(convert_to(gen_random_uuid()::text,'UTF8'));
 dn bytea:=sha256(convert_to(gen_random_uuid()::text,'UTF8')); sid bigint; denied_staff bigint; denied_identity bigint;
 client bigint; attorney bigint; snap jsonb; scope text;
 second_actor bigint; second_identity bigint; second_sid bigint;
 second_digest bytea:=sha256(convert_to(gen_random_uuid()::text,'UTF8'));
BEGIN
 SELECT s.staff_id,ident.identity_id,s.auth_version,c.password_hash INTO STRICT a,i,v,h FROM neolaw_auth.staff s
 JOIN neolaw_auth.identities ident USING(staff_id) JOIN neolaw_auth.local_credentials c USING(identity_id)
 JOIN neolaw_auth.staff_roles sr USING(staff_id) WHERE s.active AND ident.active AND ident.provider='local'
 AND sr.role_code='administrator' AND NOT c.must_change_password ORDER BY s.staff_id LIMIT 1;
 sid:=neolaw_auth.issue_verified_session_v1(i,v,d,'SQL_DEPOSIT_PREPARER');
 PERFORM neolaw_auth.issue_verified_session_v1(i,v,d2,'SQL_RETRY_TEST');
 INSERT INTO neolaw_auth.staff(display_name) VALUES('Synthetic no-permission operator') RETURNING staff_id INTO denied_staff;
 INSERT INTO neolaw_auth.identities(staff_id,provider,subject) VALUES(denied_staff,'local','test_'||replace(gen_random_uuid()::text,'-','')) RETURNING identity_id INTO denied_identity;
 INSERT INTO neolaw_auth.local_credentials(identity_id,password_hash,must_change_password) VALUES(denied_identity,h,false);
 SELECT auth_version INTO v FROM neolaw_auth.staff WHERE staff_id=denied_staff;
 PERFORM neolaw_auth.issue_verified_session_v1(denied_identity,v,dn,'SQL_DENIED_TEST');
 INSERT INTO neolaw_auth.staff(display_name) VALUES('Synthetic deposit verifier') RETURNING staff_id INTO second_actor;
 INSERT INTO neolaw_auth.identities(staff_id,provider,subject) VALUES(second_actor,'local','test_'||replace(gen_random_uuid()::text,'-','')) RETURNING identity_id INTO second_identity;
 INSERT INTO neolaw_auth.local_credentials(identity_id,password_hash,must_change_password) VALUES(second_identity,h,false);
 INSERT INTO neolaw_auth.staff_roles(staff_id,role_code) VALUES(second_actor,'clerk');
 SELECT auth_version INTO v FROM neolaw_auth.staff WHERE staff_id=second_actor;
 second_sid:=neolaw_auth.issue_verified_session_v1(second_identity,v,second_digest,'SQL_DEPOSIT_VERIFIER');
 SELECT min(clio_contact_id) INTO client FROM clio_source.contacts WHERE clio_contact_id>0;
 SELECT min(attorney_id) INTO attorney FROM directory.attorneys WHERE is_active;
 IF client IS NULL OR attorney IS NULL OR NOT neolaw.pos_posting_ready_v1() THEN RAISE EXCEPTION 'Directory and initialized receipt numbering required'; END IF;
 scope:='staff:'||a::text;
 snap:=jsonb_build_object('clientId',client,'clientName','SYNTHETIC DEPOSIT TEST','matterId',NULL,'matterText','','attorneyId',attorney,
 'account','Trust','purpose','Deposit security smoke test','allocationAmount','','method','Cash','amount','12.34','reference','','thirdPartyName','','memo','ROLLBACK TEST','allocations','[]'::jsonb,'instruments','[]'::jsonb);
 INSERT INTO neolaw.pos_receipt_drafts(draft_key,workstation_user,client_id,snapshot) VALUES(k,scope,client,snap);
 INSERT INTO attribution_context VALUES(k,scope,snap,d,d2,dn,'staff:'||denied_staff::text,a,sid,second_digest,second_actor,second_sid,gen_random_uuid());
END $$;
GRANT SELECT ON attribution_context TO neolaw_importer;
CREATE TEMP TABLE deposit_security_results (group_id bigint, document_id bigint, receipt_id bigint) ON COMMIT DROP;
GRANT SELECT,INSERT ON deposit_security_results TO neolaw_importer;
SET LOCAL ROLE neolaw_importer;
DO $$
DECLARE t record; r record; result jsonb; retry jsonb; state jsonb; selection jsonb; gid bigint; did bigint;
 bytes bytea:=convert_to('%PDF-1.4 synthetic rollback fixture','UTF8'); bad bytea:=sha256(convert_to('unknown','UTF8'));
 deposit_day date:=(clock_timestamp() AT TIME ZONE 'America/Chicago')::date;
BEGIN
 SELECT * INTO STRICT t FROM pg_temp.attribution_context;
 IF has_function_privilege(current_user,'neolaw.pos_finalize_deposit_v1(uuid,text,date,text,text,jsonb)','EXECUTE') OR
 has_function_privilege(current_user,'neolaw.pos_verify_deposit_cash_v1(bigint,uuid,numeric,numeric,text)','EXECUTE') OR
 has_function_privilege(current_user,'neolaw.pos_attach_deposit_ack_v1(bigint,uuid,text,text,bytea,text)','EXECUTE') THEN RAISE EXCEPTION 'Legacy bypass'; END IF;
 SELECT * INTO STRICT r FROM neolaw.pos_post_authenticated_v1(t.digest,t.k,t.owner_scope,t.snap);
 -- Receipt posting validates constraints immediately; restore deferred mode
 -- for the subsequent multi-row deposit preparation in this test transaction.
 SET CONSTRAINTS ALL DEFERRED;
 selection:=jsonb_build_array(jsonb_build_object('receiptId',r.receipt_id,'lineNo',1));
 BEGIN PERFORM neolaw.pos_finalize_deposit_authenticated_v1(bad,t.group_key,'Trust',deposit_day,'ROLLBACK',t.owner_scope,selection); RAISE EXCEPTION 'Unknown token accepted'; EXCEPTION WHEN SQLSTATE '28000' THEN NULL; END;
 BEGIN PERFORM neolaw.pos_finalize_deposit_authenticated_v1(t.denied_digest,t.group_key,'Trust',deposit_day,'ROLLBACK',t.denied_scope,selection); RAISE EXCEPTION 'Unprivileged preparation accepted'; EXCEPTION WHEN insufficient_privilege THEN NULL; END;
 BEGIN PERFORM neolaw.pos_finalize_deposit_authenticated_v1(t.second_digest,t.group_key,'Trust',deposit_day,'ROLLBACK',t.owner_scope,selection); RAISE EXCEPTION 'Forged owner accepted'; EXCEPTION WHEN insufficient_privilege THEN NULL; END;
 result:=neolaw.pos_finalize_deposit_authenticated_v1(t.digest,t.group_key,'Trust',deposit_day,'ROLLBACK',t.owner_scope,selection);
 gid:=(result->>'groupId')::bigint;
 retry:=neolaw.pos_finalize_deposit_authenticated_v1(t.retry_digest,t.group_key,'Trust',deposit_day,'ROLLBACK',t.owner_scope,selection);
 IF (result->>'replayed')::boolean IS DISTINCT FROM false OR (retry->>'replayed')::boolean IS DISTINCT FROM true OR (retry->>'groupId')::bigint IS DISTINCT FROM gid THEN RAISE EXCEPTION 'Prepare replay mismatch'; END IF;
 BEGIN PERFORM neolaw.pos_deposit_by_key_authenticated_v1(t.second_digest,t.group_key); RAISE EXCEPTION 'Cross-staff recovery accepted'; EXCEPTION WHEN insufficient_privilege THEN NULL; END;
 IF (neolaw.pos_deposit_by_key_authenticated_v1(t.retry_digest,t.group_key)->>'groupId')::bigint IS DISTINCT FROM gid THEN RAISE EXCEPTION 'Same-staff recovery failed'; END IF;
 BEGIN PERFORM neolaw.pos_verify_deposit_cash_authenticated_v1(t.denied_digest,gid,t.group_key,12,0.34); RAISE EXCEPTION 'Unprivileged cash verification accepted'; EXCEPTION WHEN insufficient_privilege THEN NULL; END;
 BEGIN PERFORM neolaw.pos_attach_deposit_ack_authenticated_v1(t.denied_digest,gid,t.group_key,'test.pdf','application/pdf',bytes); RAISE EXCEPTION 'Unprivileged upload accepted'; EXCEPTION WHEN insufficient_privilege THEN NULL; END;
 BEGIN PERFORM neolaw.pos_verify_deposit_cash_authenticated_v1(t.second_digest,gid,t.group_key,12,0.33); RAISE EXCEPTION 'Wrong cash count accepted'; EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
 state:=neolaw.pos_verify_deposit_cash_authenticated_v1(t.second_digest,gid,t.group_key,12,0.34);
 IF state->'cashCount'->>'verifiedBy' IS DISTINCT FROM 'Synthetic deposit verifier' THEN RAISE EXCEPTION 'Missing cash verifier'; END IF;
 PERFORM neolaw.pos_verify_deposit_cash_authenticated_v1(t.digest,gid,t.group_key,12,0.34);
 state:=neolaw.pos_attach_deposit_ack_authenticated_v1(t.second_digest,gid,t.group_key,'test.pdf','application/pdf',bytes);
 did:=(state->'documents'->0->>'documentId')::bigint;
 state:=neolaw.pos_attach_deposit_ack_authenticated_v1(t.digest,gid,t.group_key,'duplicate.pdf','application/pdf',bytes);
 IF jsonb_array_length(state->'documents')<>1 OR state->'documents'->0->>'uploadedBy' IS DISTINCT FROM 'Synthetic deposit verifier' OR (state->'documents'->0->>'documentId')::bigint IS DISTINCT FROM did OR neolaw.pos_read_deposit_ack_v1(gid,did) IS DISTINCT FROM bytes THEN RAISE EXCEPTION 'Attachment replay/integrity mismatch'; END IF;
 PERFORM neolaw_auth.revoke_session_v1(t.second_digest);
 BEGIN PERFORM neolaw.pos_verify_deposit_cash_authenticated_v1(t.second_digest,gid,t.group_key,12,0.34); RAISE EXCEPTION 'Revoked verifier accepted'; EXCEPTION WHEN SQLSTATE '28000' THEN NULL; END;
 BEGIN PERFORM neolaw.pos_attach_deposit_ack_authenticated_v1(t.second_digest,gid,t.group_key,'test.pdf','application/pdf',bytes); RAISE EXCEPTION 'Revoked uploader accepted'; EXCEPTION WHEN SQLSTATE '28000' THEN NULL; END;
 PERFORM neolaw_auth.revoke_session_v1(t.digest);
 BEGIN PERFORM neolaw.pos_finalize_deposit_authenticated_v1(t.digest,t.group_key,'Trust',deposit_day,'ROLLBACK',t.owner_scope,selection); RAISE EXCEPTION 'Revoked preparer accepted'; EXCEPTION WHEN SQLSTATE '28000' THEN NULL; END;
 state:=neolaw.pos_deposit_document_attributed_v1(gid);
 IF state->>'preparedBy' IS NULL OR state->>'verifiedBy' IS DISTINCT FROM 'Synthetic deposit verifier' OR state->'items'->0->>'postedBy' IS NULL THEN RAISE EXCEPTION 'Document attribution missing'; END IF;
 INSERT INTO pg_temp.deposit_security_results VALUES(gid,did,r.receipt_id);
 RAISE NOTICE 'PASS: permissions, invalid/revoked sessions, owner/recovery isolation, cash validation, idempotency, evidence integrity and read projection';
END $$;
RESET ROLE;
DO $$
DECLARE t record; r record; b record; a record; c record; d record;
BEGIN
 SELECT * INTO STRICT t FROM attribution_context; SELECT * INTO STRICT r FROM deposit_security_results; SELECT * INTO STRICT b FROM attribution_baseline;
 SELECT * INTO STRICT a FROM neolaw.pos_deposit_attribution x WHERE x.group_id=r.group_id;
 SELECT * INTO STRICT c FROM neolaw.pos_deposit_cash_attribution x WHERE x.group_id=r.group_id;
 SELECT * INTO STRICT d FROM neolaw.pos_deposit_ack_attribution x WHERE x.document_id=r.document_id;
 IF a.staff_id<>t.actor OR a.session_id<>t.sid OR a.workstation<>'SQL_DEPOSIT_PREPARER' OR c.staff_id<>t.second_actor OR c.session_id<>t.second_sid OR c.workstation<>'SQL_DEPOSIT_VERIFIER' OR d.staff_id<>t.second_actor OR d.session_id<>t.second_sid OR d.workstation<>'SQL_DEPOSIT_VERIFIER' THEN RAISE EXCEPTION 'Original attribution not preserved'; END IF;
 IF (SELECT count(*) FROM neolaw.pos_deposit_groups)<>b.groups+1 OR (SELECT count(*) FROM neolaw.pos_deposit_cash_counts)<>b.counts+1 OR (SELECT count(*) FROM neolaw.pos_deposit_ack_documents)<>b.documents+1 OR (SELECT count(*) FROM neolaw.pos_deposit_attribution)<>b.group_actors+1 OR (SELECT count(*) FROM neolaw.pos_deposit_cash_attribution)<>b.cash_actors+1 OR (SELECT count(*) FROM neolaw.pos_deposit_ack_attribution)<>b.ack_actors+1 THEN RAISE EXCEPTION 'Unexpected row count'; END IF;
 BEGIN UPDATE neolaw.pos_deposit_attribution SET workstation='CHANGED' WHERE group_id=r.group_id; RAISE EXCEPTION 'Preparer changed'; EXCEPTION WHEN SQLSTATE '55000' THEN NULL; END;
 BEGIN DELETE FROM neolaw.pos_deposit_cash_attribution WHERE group_id=r.group_id; RAISE EXCEPTION 'Verifier deleted'; EXCEPTION WHEN SQLSTATE '55000' THEN NULL; END;
 BEGIN UPDATE neolaw.pos_deposit_ack_attribution SET workstation='CHANGED' WHERE document_id=r.document_id; RAISE EXCEPTION 'Uploader changed'; EXCEPTION WHEN SQLSTATE '55000' THEN NULL; END;
 RAISE NOTICE 'PASS: independent original actors, sessions, workstations, exactly one group/count/document and immutable attribution';
END $$;
SET CONSTRAINTS ALL IMMEDIATE;
ROLLBACK;
SELECT current_database() AS database_name,
 (SELECT count(*) FROM neolaw.pos_deposit_attribution) AS attributed_groups,
 (SELECT count(*) FROM neolaw.pos_deposit_cash_attribution) AS attributed_cash_counts,
 (SELECT count(*) FROM neolaw.pos_deposit_ack_attribution) AS attributed_documents;
