-- Run as database owner on neolaw_test. All financial test rows roll back.
BEGIN;
DO $$
DECLARE rid bigint; ret bigint; ln integer; gid bigint; k uuid; vk uuid; result jsonb; retry jsonb; doc jsonb; n bigint; orig bigint; jn bigint; am numeric; d date; pending jsonb; bad boolean;
BEGIN
 IF current_database()<>'neolaw_test' THEN RAISE EXCEPTION 'neolaw_test required'; END IF;
 d:=(clock_timestamp() AT TIME ZONE 'America/Chicago')::date;
 SELECT next_number INTO n FROM neolaw.pos_receipt_number_control;
 SELECT count(*) INTO orig FROM neolaw.pos_receipts;
 SELECT count(*) INTO jn FROM neolaw.fin_journal_lines;
 -- Find a grouped check from a receipt having one allocation, as in the $45 test deposit.
 SELECT i.receipt_id,i.line_no,m.group_id,i.amount INTO ret,ln,gid,am
 FROM neolaw.pos_payment_instruments i JOIN neolaw.pos_deposit_group_items m ON m.receipt_id=i.receipt_id AND m.instrument_line_no=i.line_no
 JOIN neolaw.pos_receipts r ON r.receipt_id=i.receipt_id
 WHERE i.method='Check' AND r.receipt_date<=d AND (SELECT count(*) FROM neolaw.pos_receipt_allocations a WHERE a.receipt_id=i.receipt_id)=1
 AND NOT EXISTS(SELECT 1 FROM neolaw.fin_corrections c WHERE c.receipt_id=i.receipt_id)
 ORDER BY i.receipt_id,i.line_no LIMIT 1;
 IF ret IS NULL THEN RAISE EXCEPTION 'Need a grouped check with one original allocation'; END IF;
 doc:=neolaw.pos_deposit_document_v1(gid);
 k:=gen_random_uuid();
 result:=neolaw.post_correction_v1(k,ret,'return',ln,d,'NSF test','SYNTHETIC RETURN','SQL TEST');
 retry:=neolaw.post_correction_v1(k,ret,'return',ln,d,'NSF test','SYNTHETIC RETURN','SQL TEST');
 IF (retry->>'correctionId') IS DISTINCT FROM (result->>'correctionId') OR (retry->>'replayed') IS DISTINCT FROM 'true' THEN RAISE EXCEPTION 'Retry failed'; END IF;
 bad:=false;
 BEGIN PERFORM neolaw.post_correction_v1(gen_random_uuid(),ret,'return',ln,d,'NSF duplicate','SYNTHETIC RETURN','SQL TEST'); EXCEPTION WHEN raise_exception THEN bad:=true; END;
 IF NOT bad THEN RAISE EXCEPTION 'Duplicate reversal accepted'; END IF;
 bad:=false;
 BEGIN PERFORM neolaw.post_correction_v1(k,ret,'return',ln,d,'Changed reason','SYNTHETIC RETURN','SQL TEST'); EXCEPTION WHEN raise_exception THEN bad:=true; END;
 IF NOT bad THEN RAISE EXCEPTION 'Changed request accepted'; END IF;
 IF neolaw.pos_deposit_document_v1(gid) IS DISTINCT FROM doc THEN RAISE EXCEPTION 'Historical deposit changed'; END IF;
 IF NOT EXISTS(SELECT 1 FROM neolaw.v_pos_receipt_correction_status WHERE receipt_id=ret AND reversed_amount=am AND bank_review_required) THEN RAISE EXCEPTION 'Return status mismatch'; END IF;
 RAISE NOTICE 'PASS: grouped NSF reversal, exact retry, duplicate rejection, changed request rejection, original deposit preserved';
 -- Find an ungrouped receipt containing cash/check so pending eligibility can be tested.
 SELECT r.receipt_id INTO rid FROM neolaw.pos_receipts r WHERE r.receipt_date<=d
 AND EXISTS(SELECT 1 FROM neolaw.v_pos_physical_deposit_instruments v WHERE v.receipt_id=r.receipt_id)
 AND NOT EXISTS(SELECT 1 FROM neolaw.pos_deposit_group_items m WHERE m.receipt_id=r.receipt_id)
 AND NOT EXISTS(SELECT 1 FROM neolaw.fin_corrections c WHERE c.receipt_id=r.receipt_id)
 ORDER BY r.receipt_id LIMIT 1;
 IF rid IS NULL THEN RAISE EXCEPTION 'Need an ungrouped physical receipt for void test'; END IF;
 vk:=gen_random_uuid();
 PERFORM neolaw.post_correction_v1(vk,rid,'void',NULL,d,'Synthetic void',NULL,'SQL TEST');
 IF NOT EXISTS(SELECT 1 FROM neolaw.v_pos_receipt_correction_status WHERE receipt_id=rid AND remaining_amount=0 AND status='voided') THEN RAISE EXCEPTION 'Void status mismatch'; END IF;
 SELECT neolaw.pos_deposit_pending_v1(v.fund,rid-1,0) INTO pending FROM neolaw.v_pos_physical_deposit_instruments v WHERE v.receipt_id=rid LIMIT 1;
 IF EXISTS(SELECT 1 FROM jsonb_array_elements(pending->'items') e WHERE (e->>'receiptId')::bigint=rid) THEN RAISE EXCEPTION 'Voided instrument remains pending'; END IF;
 bad:=false;
 BEGIN
 PERFORM neolaw.pos_finalize_deposit_v1(gen_random_uuid(),v.fund,d,'TEST','SQL TEST',jsonb_build_array(jsonb_build_object('receiptId',v.receipt_id,'lineNo',v.line_no))) FROM neolaw.v_pos_physical_deposit_instruments v WHERE v.receipt_id=rid LIMIT 1;
 EXCEPTION WHEN SQLSTATE '55000' THEN bad:=true; END;
 IF NOT bad THEN RAISE EXCEPTION 'Voided instrument grouped'; END IF;
 IF EXISTS(SELECT 1 FROM neolaw.v_fin_correction_lines GROUP BY correction_id HAVING sum(CASE WHEN side='D' THEN amount ELSE -amount END)<>0) THEN RAISE EXCEPTION 'Unbalanced reversal'; END IF;
 IF (SELECT next_number FROM neolaw.pos_receipt_number_control) IS DISTINCT FROM n OR (SELECT count(*) FROM neolaw.pos_receipts)<>orig OR (SELECT count(*) FROM neolaw.fin_journal_lines)<>jn THEN RAISE EXCEPTION 'Original financial records changed'; END IF;
 RAISE NOTICE 'PASS: void, pending exclusion, stale grouping rejection, balanced reversals, original journal and numbering unchanged';
END $$;
SET CONSTRAINTS ALL IMMEDIATE;
ROLLBACK;
SELECT current_database() AS database_name,(SELECT count(*) FROM neolaw.fin_corrections) AS corrections,
 (SELECT count(*) FROM neolaw.pos_receipts) AS posted_receipts,(SELECT next_number FROM neolaw.pos_receipt_number_control) AS next_receipt_number,
 (SELECT count(*) FROM neolaw.fin_journal_lines) AS original_journal_lines,
 has_function_privilege('neolaw_importer','neolaw.post_correction_v1(uuid,bigint,text,integer,date,text,text,text,jsonb)','EXECUTE') AS connector_can_correct;
