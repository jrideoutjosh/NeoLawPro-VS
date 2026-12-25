-- Read-only checks; run after migration in neolaw_test as owner.
BEGIN READ ONLY;
SELECT current_database();
SELECT neolaw.pos_receipt_document_v1(1) AS original_card_receipt;
SELECT neolaw.pos_receipt_document_v1(7) AS multi_allocation_receipt;
SELECT neolaw.pos_receipt_document_v1(8) AS multi_instrument_receipt;
SELECT jsonb_array_length(neolaw.pos_receipt_history_v1('',NULL)) AS first_page_count;
SELECT jsonb_array_length(neolaw.pos_receipt_history_v1('000001',NULL)) AS number_search_count;
SELECT jsonb_array_length(neolaw.pos_receipt_history_v1('Operating',NULL)) AS operating_search_count;
SELECT neolaw.pos_receipt_document_v1(9223372036854775807) IS NULL AS missing_returns_null;
SELECT has_function_privilege('neolaw_importer','neolaw.pos_receipt_document_v1(bigint)','EXECUTE') AS read_granted,
 has_function_privilege('neolaw_importer','neolaw.pos_receipt_history_v1(text,bigint)','EXECUTE') AS history_granted;
SELECT count(*) AS receipts FROM neolaw.pos_receipts;
SELECT next_number FROM neolaw.pos_receipt_number_control;
ROLLBACK;
