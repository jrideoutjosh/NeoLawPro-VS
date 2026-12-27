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
CREATE TEMP TABLE doc_fixtures(k uuid, kind text, snap jsonb) ON COMMIT DROP;
INSERT INTO doc_fixtures SELECT gen_random_uuid(),v.kind,CASE WHEN v.kind='partial' THEN
 jsonb_set(t.snap,'{instruments}',jsonb_build_array(jsonb_build_object('method','Cash','amount',22,'reference','','payerName','SYNTHETIC CORRECTION TEST','isThirdPartyPayer',false))) ELSE t.snap END
 FROM attribution_context t CROSS JOIN (VALUES('posted'),('partial'),('returned'),('voided')) v(kind);
INSERT INTO neolaw.pos_receipt_drafts(draft_key,workstation_user,client_id,snapshot)
 SELECT f.k,t.owner_scope,(f.snap->>'clientId')::bigint,f.snap FROM doc_fixtures f CROSS JOIN attribution_context t;
GRANT SELECT ON doc_fixtures TO neolaw_importer;
SET LOCAL ROLE neolaw_importer;
DO $$
DECLARE t record; f record; r record; j jsonb; c jsonb; h jsonb; expected numeric; wanted text; day date:=(clock_timestamp() AT TIME ZONE 'America/Chicago')::date;
BEGIN
 SELECT * INTO STRICT t FROM pg_temp.attribution_context;
 FOR f IN SELECT * FROM pg_temp.doc_fixtures LOOP
  SELECT * INTO STRICT r FROM neolaw.pos_post_authenticated_v1(t.digest,f.k,t.owner_scope,f.snap);
  SET CONSTRAINTS ALL DEFERRED;
  j:=neolaw.pos_receipt_document_v1(r.receipt_number);
  IF j->>'postedBy' IS NULL OR j->>'postedAt' IS NULL OR j->>'snapshotAt' IS NULL OR j->'correction'->>'status' IS DISTINCT FROM 'posted' THEN RAISE EXCEPTION 'Original projection mismatch'; END IF;
  IF f.kind<>'posted' THEN
   PERFORM neolaw.pos_submit_correction_authenticated_v1(t.second_digest,gen_random_uuid(),r.receipt_number,r.receipt_id,
    CASE WHEN f.kind='voided' THEN 'void' ELSE 'return' END,
    CASE WHEN f.kind='voided' THEN NULL WHEN f.kind='partial' THEN 2 ELSE 1 END,
    day,'Synthetic document test',CASE WHEN f.kind='voided' THEN NULL ELSE 'TEST' END,'legacy-label',NULL);
  END IF;
  j:=neolaw.pos_receipt_document_v1(r.receipt_number); c:=j->'correction';
  wanted:=CASE WHEN f.kind='partial' THEN 'partially_returned' ELSE f.kind END;
  expected:=CASE WHEN f.kind='partial' THEN 22 WHEN f.kind='posted' THEN 12.34 ELSE 0 END;
  IF c->>'status' IS DISTINCT FROM wanted OR (c->>'remainingAmount')::numeric IS DISTINCT FROM expected OR
   (c->>'total')::numeric IS DISTINCT FROM (j->>'total')::numeric OR
   (c->>'receiptNumber')::bigint IS DISTINCT FROM r.receipt_number OR
   (j->'instruments'->0->>'lineNo')::integer IS DISTINCT FROM 1 OR
   (j->'allocations'->0->>'lineNo')::integer IS DISTINCT FROM 1 THEN RAISE EXCEPTION 'Document mismatch: %',f.kind; END IF;
  IF f.kind='partial' AND ((c->'instruments'->0->>'reversed')::boolean IS DISTINCT FROM false OR (c->'instruments'->1->>'reversed')::boolean IS DISTINCT FROM true OR (c->'allocations'->0->>'remaining')::numeric IS DISTINCT FROM 22) THEN RAISE EXCEPTION 'Partial return projection mismatch'; END IF;
  IF f.kind<>'posted' AND c->'events'->0->>'correctedBy' IS DISTINCT FROM 'Synthetic correction supervisor' THEN RAISE EXCEPTION 'Correction actor mismatch'; END IF;
  h:=neolaw.pos_receipt_history_v1(r.receipt_number::text,NULL);
  IF NOT EXISTS (SELECT 1 FROM jsonb_array_elements(h) e(item) WHERE (e.item->>'receiptNumber')::bigint=r.receipt_number AND e.item->>'postedBy' IS NOT DISTINCT FROM j->>'postedBy' AND e.item->>'status' IS NOT DISTINCT FROM wanted) THEN RAISE EXCEPTION 'History mismatch'; END IF;
 END LOOP;
 IF neolaw.pos_receipt_document_v1(-1) IS NOT NULL THEN RAISE EXCEPTION 'Missing receipt did not return null'; END IF;
 RAISE NOTICE 'PASS: posted, partial return, full return, void; original line identity, receipt and correction attribution, history projection';
END $$;
RESET ROLE;
DO $$
DECLARE n bigint; j jsonb;
BEGIN
 FOR n IN SELECT r.receipt_number FROM neolaw.pos_receipts r LEFT JOIN neolaw.pos_receipt_attribution a USING(receipt_id) WHERE a.receipt_id IS NULL LOOP
  j:=neolaw.pos_receipt_document_v1(n);
  IF j IS NULL OR j->'postedBy' IS DISTINCT FROM 'null'::jsonb THEN RAISE EXCEPTION 'Historical attribution invented'; END IF;
 END LOOP;
 IF has_table_privilege('neolaw_importer','neolaw.pos_receipt_attribution','INSERT,UPDATE,DELETE,TRUNCATE') OR has_table_privilege('neolaw_importer','neolaw.fin_correction_attribution','INSERT,UPDATE,DELETE,TRUNCATE') THEN RAISE EXCEPTION 'Unexpected attribution write privilege'; END IF;
 RAISE NOTICE 'PASS: legacy receipt attribution stays null; write restrictions retained';
END $$;
SET CONSTRAINTS ALL IMMEDIATE;
ROLLBACK;
