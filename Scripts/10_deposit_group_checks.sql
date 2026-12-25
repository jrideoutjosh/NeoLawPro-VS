-- Run whole script on the test DB as owner; all test groups roll back.
-- Uses existing synthetic receipts. No additional receipts or journals created.
BEGIN;
DO $$
DECLARE cash jsonb; cheque jsonb; card jsonb; oper jsonb; items jsonb; rev jsonb;
 k uuid:=gen_random_uuid(); result jsonb; doc jsonb; gid bigint; dt date; expected numeric;
 receipt_count bigint; journal_count bigint; next_no bigint; group_count bigint; item_count bigint;
BEGIN
 IF right(current_database(),5)<>'_test' THEN RAISE EXCEPTION 'Test database required'; END IF;
 SELECT count(*) INTO receipt_count FROM neolaw.pos_receipts;
 SELECT count(*) INTO journal_count FROM neolaw.fin_journal_lines;
 SELECT next_number INTO next_no FROM neolaw.pos_receipt_number_control WHERE singleton;
 SELECT count(*) INTO group_count FROM neolaw.pos_deposit_groups;
 SELECT count(*) INTO item_count FROM neolaw.pos_deposit_group_items;
 SELECT e INTO cash FROM jsonb_array_elements(neolaw.pos_deposit_pending_v1('Trust',0,0)->'items') e WHERE e->>'method'='Cash' LIMIT 1;
 SELECT e INTO cheque FROM jsonb_array_elements(neolaw.pos_deposit_pending_v1('Trust',0,0)->'items') e WHERE e->>'method'='Check' LIMIT 1;
 SELECT e INTO oper FROM jsonb_array_elements(neolaw.pos_deposit_pending_v1('Operating',0,0)->'items') e LIMIT 1;
 SELECT jsonb_build_object('receiptId',i.receipt_id,'lineNo',i.line_no) INTO card FROM neolaw.pos_payment_instruments i WHERE i.method='Credit Card' LIMIT 1;
 IF cash IS NULL OR cheque IS NULL OR oper IS NULL OR card IS NULL THEN RAISE EXCEPTION 'Tests require ungrouped Trust cash/check, an Operating instrument and a posted card. Use existing synthetic receipts.'; END IF;
 dt:=greatest((cash->>'receiptDate')::date,(cheque->>'receiptDate')::date,(oper->>'receiptDate')::date);
 expected:=(cash->>'amount')::numeric+(cheque->>'amount')::numeric;
 cash:=jsonb_build_object('receiptId',cash->'receiptId','lineNo',cash->'lineNo');
 cheque:=jsonb_build_object('receiptId',cheque->'receiptId','lineNo',cheque->'lineNo');
 oper:=jsonb_build_object('receiptId',oper->'receiptId','lineNo',oper->'lineNo');
 items:=jsonb_build_array(cash,cheque); rev:=jsonb_build_array(cheque,cash);
 BEGIN
  PERFORM neolaw.pos_finalize_deposit_v1(gen_random_uuid(),'Trust',dt,'','SQL-SMOKE',jsonb_build_array(cash,cash));
  RAISE EXCEPTION 'Duplicate selection was accepted';
 EXCEPTION WHEN SQLSTATE '22023' THEN NULL; END;
 BEGIN
  PERFORM neolaw.pos_finalize_deposit_v1(gen_random_uuid(),'Trust',dt,'','SQL-SMOKE',jsonb_build_array(cash,oper));
  RAISE EXCEPTION 'Mixed fund was accepted';
 EXCEPTION WHEN SQLSTATE '55000' THEN NULL; END;
 BEGIN
  PERFORM neolaw.pos_finalize_deposit_v1(gen_random_uuid(),'Trust',dt,'','SQL-SMOKE',jsonb_build_array(card));
  RAISE EXCEPTION 'Card was accepted';
 EXCEPTION WHEN SQLSTATE '55000' THEN NULL; END;
 BEGIN
  PERFORM neolaw.pos_finalize_deposit_v1(gen_random_uuid(),'Trust',DATE '1900-01-01','','SQL-SMOKE',items);
  RAISE EXCEPTION 'Invalid deposit date was accepted';
 EXCEPTION WHEN SQLSTATE '55000' THEN NULL; END;
 result:=neolaw.pos_finalize_deposit_v1(k,'Trust',dt,'ROLLBACK TEST','SQL-SMOKE',items);
 gid:=(result->>'groupId')::bigint;
 IF result->>'replayed'<>'false' THEN RAISE EXCEPTION 'First request not new'; END IF;
 doc:=neolaw.pos_deposit_document_v1(gid);
 IF doc IS NULL OR (doc->>'total')::numeric IS DISTINCT FROM expected OR (doc->>'instrumentCount')::integer IS DISTINCT FROM 2 OR
 (doc->>'cashTotal')::numeric+(doc->>'checkTotal')::numeric IS DISTINCT FROM expected OR
 neolaw.pos_deposit_by_key_v1(k) IS DISTINCT FROM doc THEN RAISE EXCEPTION 'Itemization or recovery lookup mismatch'; END IF;
 result:=neolaw.pos_finalize_deposit_v1(k,'Trust',dt,'ROLLBACK TEST','SQL-SMOKE',rev);
 IF (result->>'groupId')::bigint IS DISTINCT FROM gid OR result->>'replayed'<>'true' THEN RAISE EXCEPTION 'Retry mismatch'; END IF;
 BEGIN
  PERFORM neolaw.pos_finalize_deposit_v1(k,'Trust',dt,'CHANGED','SQL-SMOKE',items);
  RAISE EXCEPTION 'Changed retry was accepted';
 EXCEPTION WHEN SQLSTATE '55000' THEN NULL; END;
 BEGIN
  PERFORM neolaw.pos_finalize_deposit_v1(gen_random_uuid(),'Trust',dt,'','SQL-SMOKE',jsonb_build_array(cash));
  RAISE EXCEPTION 'Previously grouped instrument accepted';
 EXCEPTION WHEN SQLSTATE '55000' THEN NULL; END;
 IF EXISTS(SELECT 1 FROM jsonb_array_elements(neolaw.pos_deposit_pending_v1('Trust',0,0)->'items') e
 WHERE jsonb_build_object('receiptId',e->'receiptId','lineNo',e->'lineNo') IN (cash,cheque)) THEN RAISE EXCEPTION 'Grouped instrument still pending'; END IF;
 IF (SELECT count(*) FROM neolaw.pos_deposit_groups)<>group_count+1 OR (SELECT count(*) FROM neolaw.pos_deposit_group_items)<>item_count+2 THEN RAISE EXCEPTION 'Unexpected group count'; END IF;
 IF (SELECT count(*) FROM neolaw.pos_receipts)<>receipt_count OR (SELECT count(*) FROM neolaw.fin_journal_lines)<>journal_count OR (SELECT next_number FROM neolaw.pos_receipt_number_control WHERE singleton) IS DISTINCT FROM next_no THEN RAISE EXCEPTION 'Financial records changed'; END IF;
 IF has_table_privilege('neolaw_importer','neolaw.pos_deposit_groups','INSERT') OR has_table_privilege('neolaw_importer','neolaw.pos_deposit_group_items','INSERT') THEN RAISE EXCEPTION 'Connector has direct insertion permission'; END IF;
 RAISE NOTICE 'PASS: cash/check group %, total %, canonical retry, recovery, rejection of mixed funds/cards/duplicate/overlap/date/changed retry; receipts, journal and receipt counter unchanged.',gid,expected;
END $$;
SET CONSTRAINTS ALL IMMEDIATE;
ROLLBACK;
-- Final statement is a single visible result set in pgAdmin.
SELECT current_database() AS database_name,
 (SELECT count(*) FROM neolaw.pos_deposit_groups) AS prepared_groups,
 (SELECT count(*) FROM neolaw.pos_deposit_group_items) AS grouped_instruments,
 jsonb_array_length(neolaw.pos_deposit_pending_v1('Trust',0,0)->'items') AS trust_pending_first_page,
 jsonb_array_length(neolaw.pos_deposit_pending_v1('Operating',0,0)->'items') AS operating_pending_first_page,
 (SELECT count(*) FROM neolaw.pos_receipts) AS posted_receipts,
 (SELECT next_number FROM neolaw.pos_receipt_number_control WHERE singleton) AS next_receipt_number,
 has_function_privilege('neolaw_importer','neolaw.pos_finalize_deposit_v1(uuid,text,date,text,text,jsonb)','EXECUTE') AS finalize_granted;
