-- Run as an administrator authorized to SET ROLE neolaw_importer on neolaw_test.
-- All correction data and temporary grants are rolled back. Identity sequences can advance.
BEGIN;
DO $$ BEGIN
 IF current_database()<>'neolaw_test' THEN RAISE EXCEPTION 'neolaw_test required'; END IF;
 IF has_function_privilege('neolaw_importer','neolaw.post_correction_v1(uuid,bigint,text,integer,date,text,text,text,jsonb)','EXECUTE') OR has_function_privilege('neolaw_importer','neolaw.pos_submit_correction_test_v1(uuid,bigint,bigint,text,integer,date,text,text,text,jsonb)','EXECUTE') OR has_table_privilege('neolaw_importer','neolaw.fin_corrections','INSERT') THEN RAISE EXCEPTION 'Expected read-only installation before test'; END IF;
END $$;
CREATE TEMP TABLE correction_api_context ON COMMIT DROP AS
 SELECT r.receipt_number,r.receipt_id,i.line_no,m.group_id,i.amount,r.receipt_date,neolaw.pos_deposit_document_v1(m.group_id) AS original_deposit
 FROM neolaw.pos_payment_instruments i JOIN neolaw.pos_receipts r USING(receipt_id)
 JOIN neolaw.pos_deposit_group_items m ON m.receipt_id=i.receipt_id AND m.instrument_line_no=i.line_no
 WHERE i.method='Check' AND r.receipt_date<=(clock_timestamp() AT TIME ZONE 'America/Chicago')::date
 AND (SELECT count(*) FROM neolaw.pos_receipt_allocations a WHERE a.receipt_id=i.receipt_id)=1
 AND NOT EXISTS(SELECT 1 FROM neolaw.fin_corrections c WHERE c.receipt_id=i.receipt_id)
 ORDER BY i.receipt_id,i.line_no LIMIT 1;
CREATE TEMP TABLE correction_api_baseline ON COMMIT DROP AS SELECT
 (SELECT count(*) FROM neolaw.pos_receipts) AS receipts,
 (SELECT next_number FROM neolaw.pos_receipt_number_control) AS next_number,
 (SELECT count(*) FROM neolaw.fin_journal_lines) AS journal_lines,
 (SELECT count(*) FROM neolaw.fin_corrections) AS corrections;
GRANT SELECT ON correction_api_context TO neolaw_importer;
-- First exercise the restricted read paths as the actual app role.
SET LOCAL ROLE neolaw_importer;
DO $$ DECLARE t record; detail jsonb; review jsonb; history jsonb;
BEGIN
 SELECT * INTO STRICT t FROM pg_temp.correction_api_context;
 detail:=neolaw.pos_correction_detail_v1(t.receipt_number);review:=neolaw.pos_deposit_correction_review_v1(t.group_id);history:=neolaw.pos_receipt_history_v1(t.receipt_number::text,NULL);
 IF detail->>'status' IS DISTINCT FROM 'posted' OR (detail->>'remainingAmount')::numeric IS DISTINCT FROM (detail->>'total')::numeric OR (review->>'groupId')::bigint IS DISTINCT FROM t.group_id OR history->0->>'status' IS DISTINCT FROM 'posted' THEN RAISE EXCEPTION 'Read-only contract mismatch'; END IF;
 IF has_function_privilege(current_user,'neolaw.pos_submit_correction_test_v1(uuid,bigint,bigint,text,integer,date,text,text,text,jsonb)','EXECUTE') THEN RAISE EXCEPTION 'Write permission unexpectedly enabled'; END IF;
 RAISE NOTICE 'PASS: connector read-only receipt/deposit/history contracts and write denial';
END $$;
RESET ROLE;
GRANT EXECUTE ON FUNCTION neolaw.pos_submit_correction_test_v1(uuid,bigint,bigint,text,integer,date,text,text,text,jsonb) TO neolaw_importer;
SET LOCAL ROLE neolaw_importer;
DO $$ DECLARE t record; k uuid:=gen_random_uuid(); d date:=(clock_timestamp() AT TIME ZONE 'America/Chicago')::date; result jsonb; retry jsonb; detail jsonb; review jsonb; h jsonb; rejected boolean:=false;
BEGIN
 SELECT * INTO STRICT t FROM pg_temp.correction_api_context;
 result:=neolaw.pos_submit_correction_test_v1(k,t.receipt_number,t.receipt_id,'return',t.line_no,d,'NSF synthetic API smoke','SYNTHETIC','SQL ROLE TEST',NULL);
 retry:=neolaw.pos_submit_correction_test_v1(k,t.receipt_number,t.receipt_id,'return',t.line_no,d,'NSF synthetic API smoke','SYNTHETIC','SQL ROLE TEST',NULL);
 IF result->>'requestKey' IS DISTINCT FROM k::text OR retry->>'correctionId' IS DISTINCT FROM result->>'correctionId' OR retry->>'replayed' IS DISTINCT FROM 'true' THEN RAISE EXCEPTION 'Idempotent wrapper contract failed'; END IF;
 BEGIN PERFORM neolaw.pos_submit_correction_test_v1(gen_random_uuid(),t.receipt_number,t.receipt_id,'return',t.line_no,d,'Duplicate','SYNTHETIC','SQL ROLE TEST',NULL); EXCEPTION WHEN raise_exception THEN rejected:=true; END;
 IF NOT rejected THEN RAISE EXCEPTION 'Duplicate accepted'; END IF;
 detail:=neolaw.pos_correction_detail_v1(t.receipt_number);review:=neolaw.pos_deposit_correction_review_v1(t.group_id);h:=neolaw.pos_receipt_history_v1(t.receipt_number::text,NULL);
 IF (detail->>'reversedAmount')::numeric IS DISTINCT FROM t.amount OR detail->>'bankReviewRequired' IS DISTINCT FROM 'true' OR NOT EXISTS(SELECT 1 FROM jsonb_array_elements(detail->'events') e WHERE e->>'requestKey'=k::text AND e->>'correctionId'=result->>'correctionId') OR NOT EXISTS(SELECT 1 FROM jsonb_array_elements(review->'returns') e WHERE e->>'correctionId'=result->>'correctionId' AND (e->>'amount')::numeric=t.amount) OR (h->0->>'reversedAmount')::numeric IS DISTINCT FROM t.amount THEN RAISE EXCEPTION 'Correction readback mismatch'; END IF;
 RAISE NOTICE 'PASS: restricted role submits NSF, exact retry, duplicate rejection, receipt status, event history and historical deposit warning';
END $$;
RESET ROLE;
DO $$ DECLARE t record; b record; BEGIN
 SELECT * INTO STRICT t FROM pg_temp.correction_api_context;SELECT * INTO STRICT b FROM pg_temp.correction_api_baseline;
 IF neolaw.pos_deposit_document_v1(t.group_id) IS DISTINCT FROM t.original_deposit OR (SELECT count(*) FROM neolaw.pos_receipts)<>b.receipts OR (SELECT next_number FROM neolaw.pos_receipt_number_control) IS DISTINCT FROM b.next_number OR (SELECT count(*) FROM neolaw.fin_journal_lines)<>b.journal_lines OR (SELECT count(*) FROM neolaw.fin_corrections)<>b.corrections+1 THEN RAISE EXCEPTION 'Original financial record changed'; END IF;
 RAISE NOTICE 'PASS: original receipt/deposit/journal/numbering unchanged';
END $$;
SET CONSTRAINTS ALL IMMEDIATE;
ROLLBACK;
SELECT current_database() AS database_name,(SELECT count(*) FROM neolaw.fin_corrections) AS corrections,
 has_function_privilege('neolaw_importer','neolaw.pos_correction_detail_v1(bigint)','EXECUTE') AS can_read,
 has_function_privilege('neolaw_importer','neolaw.pos_submit_correction_test_v1(uuid,bigint,bigint,text,integer,date,text,text,text,jsonb)','EXECUTE') AS can_submit,
 has_function_privilege('neolaw_importer','neolaw.post_correction_v1(uuid,bigint,text,integer,date,text,text,text,jsonb)','EXECUTE') AS direct_engine_access;
