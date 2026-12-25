-- Run on the test database, as owner, before using the new UI.
BEGIN;
DO $$
DECLARE g bigint; k uuid; expected numeric; bills numeric; coins numeric; result jsonb; doc_id bigint; sample bytea;
BEGIN
 IF right(current_database(),5)<>'_test' THEN RAISE EXCEPTION 'Test database required'; END IF;
 SELECT group_id,request_key INTO g,k FROM neolaw.pos_deposit_groups x WHERE NOT EXISTS(SELECT 1 FROM neolaw.pos_deposit_cash_counts c WHERE c.group_id=x.group_id) AND NOT EXISTS(SELECT 1 FROM neolaw.pos_deposit_ack_documents d WHERE d.group_id=x.group_id) ORDER BY group_id LIMIT 1;
 IF g IS NULL THEN RAISE EXCEPTION 'Need a prepared group without evidence for this rollback test'; END IF;
 SELECT (neolaw.pos_deposit_document_v1(g)->>'cashTotal')::numeric INTO expected;
 bills:=trunc(expected);coins:=expected-bills;
 BEGIN
  PERFORM neolaw.pos_verify_deposit_cash_v1(g,k,bills+1,coins,'SQL TEST');
  RAISE EXCEPTION 'Invalid total accepted';
 EXCEPTION WHEN SQLSTATE '22023' THEN NULL; END;
 result:=neolaw.pos_verify_deposit_cash_v1(g,k,bills,coins,'SQL TEST');
 IF (result->'cashCount'->>'currency')::numeric IS DISTINCT FROM bills OR (result->'cashCount'->>'coins')::numeric IS DISTINCT FROM coins THEN RAISE EXCEPTION 'Saved count mismatch'; END IF;
 IF neolaw.pos_verify_deposit_cash_v1(g,k,bills,coins,'SQL RETRY') IS DISTINCT FROM result THEN RAISE EXCEPTION 'Retry changed count metadata'; END IF;
 IF bills>=1 THEN
  BEGIN
   PERFORM neolaw.pos_verify_deposit_cash_v1(g,k,bills-1,coins+1,'SQL TEST');
   RAISE EXCEPTION 'Changed count accepted';
  EXCEPTION WHEN SQLSTATE '55000' THEN NULL; END;
 END IF;
 sample:=decode('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+a9ioAAAAASUVORK5CYII=','base64');
 BEGIN
  PERFORM neolaw.pos_attach_deposit_ack_v1(g,k,'bad.pdf','application/pdf',sample,'SQL TEST');
  RAISE EXCEPTION 'Invalid signature accepted';
 EXCEPTION WHEN SQLSTATE '22023' THEN NULL; END;
 result:=neolaw.pos_attach_deposit_ack_v1(g,k,'synthetic.png','image/png',sample,'SQL TEST');
 IF jsonb_array_length(result->'documents')<>1 THEN RAISE EXCEPTION 'Attachment missing'; END IF;
 doc_id:=(result->'documents'->0->>'documentId')::bigint;
 IF neolaw.pos_read_deposit_ack_v1(g,doc_id) IS DISTINCT FROM sample THEN RAISE EXCEPTION 'Original bytes changed'; END IF;
 IF neolaw.pos_read_deposit_ack_v1(-1,doc_id) IS NOT NULL THEN RAISE EXCEPTION 'Wrong group retrieval'; END IF;
 IF neolaw.pos_attach_deposit_ack_v1(g,k,'retry.png','image/png',sample,'SQL RETRY') IS DISTINCT FROM result THEN RAISE EXCEPTION 'Duplicate attachment changed metadata'; END IF;
 RAISE NOTICE 'PASS: cash mismatch, save, retry, immutable count (when applicable), attachment signature, bytes, group scope, duplicate retry';
END $$;
ROLLBACK;
SELECT current_database() AS database_name,
 (SELECT count(*) FROM neolaw.pos_deposit_cash_counts) AS saved_cash_counts,
 (SELECT count(*) FROM neolaw.pos_deposit_ack_documents) AS stored_documents,
 (SELECT count(*) FROM neolaw.pos_deposit_groups) AS prepared_groups,
 (SELECT count(*) FROM neolaw.pos_receipts) AS posted_receipts,
 (SELECT next_number FROM neolaw.pos_receipt_number_control) AS next_receipt_number,
 (SELECT count(*) FROM neolaw.fin_journal_lines) AS journal_lines,
 has_function_privilege('neolaw_importer','neolaw.pos_verify_deposit_cash_v1(bigint,uuid,numeric,numeric,text)','EXECUTE') AS cash_granted,
 has_function_privilege('neolaw_importer','neolaw.pos_attach_deposit_ack_v1(bigint,uuid,text,text,bytea,text)','EXECUTE') AS attach_granted;
