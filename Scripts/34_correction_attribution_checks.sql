-- Owner-only rollback smoke test; identity sequences may advance.
BEGIN;
DO $$ BEGIN IF current_database()<>'neolaw_test' THEN RAISE EXCEPTION 'neolaw_test required'; END IF; END $$;
CREATE TEMP TABLE correction_baseline ON COMMIT DROP AS SELECT (SELECT count(*) FROM neolaw.fin_corrections) AS corrections,(SELECT count(*) FROM neolaw.fin_correction_attribution) AS actors;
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
 sid:=neolaw_auth.issue_verified_session_v1(i,v,d,'SQL_CORRECTION_ACTOR');
 PERFORM neolaw_auth.issue_verified_session_v1(i,v,d2,'SQL_RETRY_TEST');
 INSERT INTO neolaw_auth.staff(display_name) VALUES('Synthetic correction clerk') RETURNING staff_id INTO denied_staff;
 INSERT INTO neolaw_auth.identities(staff_id,provider,subject) VALUES(denied_staff,'local','test_'||replace(gen_random_uuid()::text,'-','')) RETURNING identity_id INTO denied_identity;
 INSERT INTO neolaw_auth.local_credentials(identity_id,password_hash,must_change_password) VALUES(denied_identity,h,false);
 INSERT INTO neolaw_auth.staff_roles(staff_id,role_code) VALUES(denied_staff,'clerk');
 SELECT auth_version INTO v FROM neolaw_auth.staff WHERE staff_id=denied_staff;
 PERFORM neolaw_auth.issue_verified_session_v1(denied_identity,v,dn,'SQL_DENIED_TEST');
 INSERT INTO neolaw_auth.staff(display_name) VALUES('Synthetic correction supervisor') RETURNING staff_id INTO second_actor;
 INSERT INTO neolaw_auth.identities(staff_id,provider,subject) VALUES(second_actor,'local','test_'||replace(gen_random_uuid()::text,'-','')) RETURNING identity_id INTO second_identity;
 INSERT INTO neolaw_auth.local_credentials(identity_id,password_hash,must_change_password) VALUES(second_identity,h,false);
 INSERT INTO neolaw_auth.staff_roles(staff_id,role_code) VALUES(second_actor,'supervisor');
 SELECT auth_version INTO v FROM neolaw_auth.staff WHERE staff_id=second_actor;
 second_sid:=neolaw_auth.issue_verified_session_v1(second_identity,v,second_digest,'SQL_OTHER_ACTOR');
 SELECT min(clio_contact_id) INTO client FROM clio_source.contacts WHERE clio_contact_id>0;
 SELECT min(attorney_id) INTO attorney FROM directory.attorneys WHERE is_active;
 IF client IS NULL OR attorney IS NULL OR NOT neolaw.pos_posting_ready_v1() THEN RAISE EXCEPTION 'Directory and initialized receipt numbering required'; END IF;
 scope:='staff:'||a::text;
 snap:=jsonb_build_object('clientId',client,'clientName','SYNTHETIC CORRECTION TEST','matterId',NULL,'matterText','','attorneyId',attorney,
 'account','Trust','purpose','Correction security smoke test','allocationAmount','','method','Check','amount','12.34','reference','ROLLBACK-CHECK','thirdPartyName','','memo','ROLLBACK TEST','allocations','[]'::jsonb,'instruments','[]'::jsonb);
 INSERT INTO neolaw.pos_receipt_drafts(draft_key,workstation_user,client_id,snapshot) VALUES(k,scope,client,snap);
 INSERT INTO attribution_context VALUES(k,scope,snap,d,d2,dn,'staff:'||denied_staff::text,a,sid,second_digest,second_actor,second_sid,gen_random_uuid());
END $$;
GRANT SELECT ON attribution_context TO neolaw_importer;
CREATE TEMP TABLE correction_results(cid bigint,vid bigint) ON COMMIT DROP;
GRANT INSERT,SELECT ON correction_results TO neolaw_importer;
-- Create a second draft for the void fixture before switching roles.
CREATE TEMP TABLE void_fixture ON COMMIT DROP AS SELECT gen_random_uuid() AS k, owner_scope,snap FROM attribution_context;
INSERT INTO neolaw.pos_receipt_drafts(draft_key,workstation_user,client_id,snapshot)
 SELECT k,owner_scope,(snap->>'clientId')::bigint,snap FROM void_fixture;
GRANT SELECT ON void_fixture TO neolaw_importer;
SET LOCAL ROLE neolaw_importer;
DO $$
DECLARE t record; r record; v record; f record; result jsonb; retry jsonb; detail jsonb; cid bigint; vid bigint;
 k uuid:=gen_random_uuid(); vk uuid:=gen_random_uuid(); bad bytea:=sha256(convert_to('unknown','UTF8'));
 day date:=(clock_timestamp() AT TIME ZONE 'America/Chicago')::date;
BEGIN
 SELECT * INTO STRICT t FROM pg_temp.attribution_context; SELECT * INTO STRICT f FROM pg_temp.void_fixture;
 IF has_function_privilege(current_user,'neolaw.pos_submit_correction_test_v1(uuid,bigint,bigint,text,integer,date,text,text,text,jsonb)','EXECUTE') OR has_function_privilege(current_user,'neolaw.post_correction_v1(uuid,bigint,text,integer,date,text,text,text,jsonb)','EXECUTE') THEN RAISE EXCEPTION 'Legacy correction bypass'; END IF;
 SELECT * INTO STRICT r FROM neolaw.pos_post_authenticated_v1(t.digest,t.k,t.owner_scope,t.snap);
 SET CONSTRAINTS ALL DEFERRED;
 SELECT * INTO STRICT v FROM neolaw.pos_post_authenticated_v1(t.digest,f.k,f.owner_scope,f.snap);
 SET CONSTRAINTS ALL DEFERRED;
 BEGIN PERFORM neolaw.pos_submit_correction_authenticated_v1(bad,k,r.receipt_number,r.receipt_id,'return',1,day,'NSF rollback','TEST','legacy-label',NULL); RAISE EXCEPTION 'Unknown session accepted'; EXCEPTION WHEN SQLSTATE '28000' THEN NULL; END;
 BEGIN PERFORM neolaw.pos_submit_correction_authenticated_v1(t.denied_digest,k,r.receipt_number,r.receipt_id,'return',1,day,'NSF rollback','TEST','legacy-label',NULL); RAISE EXCEPTION 'Unauthorized correction accepted'; EXCEPTION WHEN insufficient_privilege THEN NULL; END;
 result:=neolaw.pos_submit_correction_authenticated_v1(t.digest,k,r.receipt_number,r.receipt_id,'return',1,day,'NSF rollback','TEST','legacy-label',NULL);
 cid:=(result->>'correctionId')::bigint;
 retry:=neolaw.pos_submit_correction_authenticated_v1(t.retry_digest,k,r.receipt_number,r.receipt_id,'return',1,day,'NSF rollback','TEST','legacy-label',NULL);
 IF (result->>'replayed')::boolean IS DISTINCT FROM false OR (retry->>'replayed')::boolean IS DISTINCT FROM true OR (retry->>'correctionId')::bigint IS DISTINCT FROM cid THEN RAISE EXCEPTION 'Replay mismatch'; END IF;
 BEGIN PERFORM neolaw.pos_submit_correction_authenticated_v1(t.second_digest,k,r.receipt_number,r.receipt_id,'return',1,day,'NSF rollback','TEST','legacy-label',NULL); RAISE EXCEPTION 'Cross-staff replay accepted'; EXCEPTION WHEN insufficient_privilege THEN NULL; END;
 BEGIN PERFORM neolaw.pos_submit_correction_authenticated_v1(t.digest,k,r.receipt_number,r.receipt_id,'return',1,day,'CHANGED','TEST','legacy-label',NULL); RAISE EXCEPTION 'Changed payload accepted' USING ERRCODE='XX000'; EXCEPTION WHEN raise_exception THEN NULL; END;
 result:=neolaw.pos_submit_correction_authenticated_v1(t.second_digest,vk,v.receipt_number,v.receipt_id,'void',NULL,day,'Void rollback',NULL,'legacy-label',NULL);
 vid:=(result->>'correctionId')::bigint;
 detail:=neolaw.pos_correction_detail_attributed_v1(v.receipt_number);
 IF detail->>'status' IS DISTINCT FROM 'voided' OR detail->'events'->0->>'correctedBy' IS DISTINCT FROM 'Synthetic correction supervisor' THEN RAISE EXCEPTION 'Void attribution projection mismatch'; END IF;
 detail:=neolaw.pos_correction_detail_attributed_v1(r.receipt_number);
 IF detail->>'status' IS DISTINCT FROM 'returned' OR detail->'events'->0->>'correctedBy' IS NULL THEN RAISE EXCEPTION 'Return attribution projection mismatch'; END IF;
 PERFORM neolaw_auth.revoke_session_v1(t.digest);
 BEGIN PERFORM neolaw.pos_submit_correction_authenticated_v1(t.digest,k,r.receipt_number,r.receipt_id,'return',1,day,'NSF rollback','TEST','legacy-label',NULL); RAISE EXCEPTION 'Revoked session accepted'; EXCEPTION WHEN SQLSTATE '28000' THEN NULL; END;
 INSERT INTO pg_temp.correction_results VALUES(cid,vid);
 RAISE NOTICE 'PASS: authenticated return and void, permission denial, unknown/revoked session denial, same-staff replay, cross-staff rejection, history projection';
END $$;
RESET ROLE;
DO $$
DECLARE t record; q record; b record; a record; v record;
BEGIN
 SELECT * INTO STRICT t FROM attribution_context; SELECT * INTO STRICT q FROM correction_results; SELECT * INTO STRICT b FROM correction_baseline;
 SELECT * INTO STRICT a FROM neolaw.fin_correction_attribution WHERE correction_id=q.cid;
 SELECT * INTO STRICT v FROM neolaw.fin_correction_attribution WHERE correction_id=q.vid;
 IF a.staff_id<>t.actor OR a.session_id<>t.sid OR a.workstation<>'SQL_CORRECTION_ACTOR' OR v.staff_id<>t.second_actor OR v.session_id<>t.second_sid OR v.workstation<>'SQL_OTHER_ACTOR' THEN RAISE EXCEPTION 'Original actor mismatch'; END IF;
 IF (SELECT count(*) FROM neolaw.fin_corrections)<>b.corrections+2 OR (SELECT count(*) FROM neolaw.fin_correction_attribution)<>b.actors+2 THEN RAISE EXCEPTION 'Unexpected correction count'; END IF;
 BEGIN UPDATE neolaw.fin_correction_attribution SET workstation='CHANGED' WHERE correction_id=q.cid; RAISE EXCEPTION 'Attribution changed'; EXCEPTION WHEN SQLSTATE '55000' THEN NULL; END;
 BEGIN DELETE FROM neolaw.fin_correction_attribution WHERE correction_id=q.vid; RAISE EXCEPTION 'Attribution deleted'; EXCEPTION WHEN SQLSTATE '55000' THEN NULL; END;
 RAISE NOTICE 'PASS: original staff/session/workstation preserved, exactly two corrections, immutable attribution';
END $$;
SET CONSTRAINTS ALL IMMEDIATE;
ROLLBACK;
SELECT count(*) AS attributed_corrections FROM neolaw.fin_correction_attribution;
