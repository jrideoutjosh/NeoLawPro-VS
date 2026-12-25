-- Run the ENTIRE script in one session after migration 02 succeeds, as the owner.
-- Tests use a real existing directory identifier for FK/directory checks, synthetic
-- descriptions, and a temporary numbering setting. No real money or receipt is posted.
-- Final ROLLBACK is intentional. If your SQL editor stops on error, execute ROLLBACK.
-- Identity sequences may advance even though the rows and number counter roll back.
BEGIN;
DO $$
DECLARE
    client bigint; attorney bigint; k uuid := gen_random_uuid();
    snap jsonb; payload jsonb; bad jsonb;
    first_result record; retry_result record;
    initial_number bigint; r_count bigint;
BEGIN
    SELECT next_number INTO STRICT initial_number FROM neolaw.pos_receipt_number_control WHERE singleton FOR UPDATE;
    IF initial_number IS NOT NULL OR EXISTS (SELECT 1 FROM neolaw.pos_receipts) THEN
        RAISE EXCEPTION 'Smoke test is intended for an unused financial foundation only.';
    END IF;
    SELECT min(clio_contact_id) INTO client FROM clio_source.contacts WHERE clio_contact_id > 0;
    SELECT min(attorney_id) INTO attorney FROM directory.attorneys WHERE is_active;
    IF client IS NULL OR attorney IS NULL THEN RAISE EXCEPTION 'A directory contact and active attorney are required for this test.'; END IF;
    payload := jsonb_build_object(
        'clientId',client,'clientName','SYNTHETIC TEST — NOT A CLIENT RECEIPT','memo','ROLLBACK SMOKE TEST',
        'allocations',jsonb_build_array(
            jsonb_build_object('matterId',NULL,'attorneyId',attorney,'account','Trust','purpose','Test advance A','amount',600.00),
            jsonb_build_object('matterId',NULL,'attorneyId',attorney,'account','Trust','purpose','Test advance B','amount',400.00)),
        'instruments',jsonb_build_array(
            jsonb_build_object('method','Check','amount',750.00,'reference','TEST-ONLY','isThirdPartyPayer',true,'payerName','SYNTHETIC PAYER'),
            jsonb_build_object('method','Cash','amount',250.00,'reference','','isThirdPartyPayer',false)));
    snap := jsonb_build_object('clientId',client,'clientName','SYNTHETIC TEST — NOT A CLIENT RECEIPT','testOnly',true);
    INSERT INTO neolaw.pos_receipt_drafts (draft_key,workstation_user,client_id,snapshot)
        VALUES (k,'SMOKE-TEST-ROLLBACK',client,snap);

    BEGIN
        PERFORM * FROM neolaw.post_receipt_v1(k,snap,payload);
        RAISE EXCEPTION 'FAIL: unconfigured official numbering was accepted.';
    EXCEPTION WHEN SQLSTATE '55000' THEN
        IF SQLERRM <> 'Official receipt numbering has not been configured.' THEN RAISE; END IF;
        RAISE NOTICE 'PASS: unconfigured numbering blocks posting.';
    END;
    UPDATE neolaw.pos_receipt_number_control SET next_number=1 WHERE singleton;

    BEGIN
        bad := jsonb_set(payload,'{instruments,1,amount}','249.99'::jsonb);
        PERFORM * FROM neolaw.post_receipt_v1(k,snap,bad);
        RAISE EXCEPTION 'FAIL: unbalanced receipt accepted.';
    EXCEPTION WHEN SQLSTATE '22023' THEN
        IF SQLERRM <> 'Allocated and received totals must match.' THEN RAISE; END IF;
        RAISE NOTICE 'PASS: unbalanced receipt rejected.';
    END;
    BEGIN
        bad := jsonb_set(payload,'{instruments,1,amount}','250.001'::jsonb);
        PERFORM * FROM neolaw.post_receipt_v1(k,snap,bad);
        RAISE EXCEPTION 'FAIL: fractional cents accepted.';
    EXCEPTION WHEN check_violation THEN RAISE NOTICE 'PASS: fractional cents rejected.';
    END;
    BEGIN
        bad := jsonb_set(payload,'{allocations,1,account}','"Operating"'::jsonb);
        PERFORM * FROM neolaw.post_receipt_v1(k,snap,bad);
        RAISE EXCEPTION 'FAIL: mixed funds accepted.';
    EXCEPTION WHEN SQLSTATE '22023' THEN
        IF SQLERRM <> 'Mixed Trust/Operating receipts require a deposit policy before posting.' THEN RAISE; END IF;
        RAISE NOTICE 'PASS: mixed-fund posting blocked pending policy.';
    END;
    BEGIN
        PERFORM * FROM neolaw.post_receipt_v1(k,snap || '{"changed":true}'::jsonb,payload);
        RAISE EXCEPTION 'FAIL: stale snapshot accepted.';
    EXCEPTION WHEN SQLSTATE '22023' THEN
        IF SQLERRM <> 'Draft changed; reload before posting.' THEN RAISE; END IF;
        RAISE NOTICE 'PASS: stale draft rejected.';
    END;

    SELECT * INTO STRICT first_result FROM neolaw.post_receipt_v1(k,snap,payload);
    IF first_result.receipt_number <> 1 OR first_result.replayed THEN RAISE EXCEPTION 'FAIL: first post result.'; END IF;
    PERFORM neolaw.assert_receipt_consistent(first_result.receipt_id);
    RAISE NOTICE 'PASS: balanced $1,000.00 receipt created with two allocations and two instruments.';
    SELECT * INTO STRICT retry_result FROM neolaw.post_receipt_v1(k,snap,payload);
    IF retry_result.receipt_id <> first_result.receipt_id OR retry_result.receipt_number <> 1 OR NOT retry_result.replayed THEN
        RAISE EXCEPTION 'FAIL: retry created a different receipt.';
    END IF;
    SELECT count(*) INTO r_count FROM neolaw.pos_receipts WHERE draft_key=k;
    IF r_count <> 1 OR (SELECT next_number FROM neolaw.pos_receipt_number_control WHERE singleton) <> 2 THEN
        RAISE EXCEPTION 'FAIL: duplicate receipt or numbering error.';
    END IF;
    RAISE NOTICE 'PASS: identical retry returned the same receipt without consuming a number.';
    BEGIN
        PERFORM * FROM neolaw.post_receipt_v1(k,snap,payload || '{"memo":"different"}'::jsonb);
        RAISE EXCEPTION 'FAIL: conflicting retry accepted.';
    EXCEPTION WHEN SQLSTATE '22023' THEN
        IF SQLERRM <> 'Draft already posted with a different submission.' THEN RAISE; END IF;
        RAISE NOTICE 'PASS: conflicting retry rejected.';
    END;
    BEGIN
        UPDATE neolaw.pos_receipts SET memo='forbidden' WHERE receipt_id=first_result.receipt_id;
        RAISE EXCEPTION 'FAIL: posted receipt was mutable.';
    EXCEPTION WHEN SQLSTATE '55000' THEN
        IF SQLERRM <> 'Posted financial records cannot be updated or deleted.' THEN RAISE; END IF;
        RAISE NOTICE 'PASS: posted receipt mutation rejected.';
    END;
    BEGIN
        UPDATE neolaw.pos_receipt_drafts SET status='in_progress',posted_at=NULL WHERE draft_key=k;
        RAISE EXCEPTION 'FAIL: posted draft reopened.';
    EXCEPTION WHEN SQLSTATE '55000' THEN
        IF SQLERRM <> 'Posted draft cannot be modified.' THEN RAISE; END IF;
        RAISE NOTICE 'PASS: posted draft cannot be reopened.';
    END;
END;
$$;
-- Force deferred cross-table checks now, rather than silently rolling them back.
SET CONSTRAINTS ALL IMMEDIATE;
SELECT r.receipt_number, r.total_received, a.account_name, l.side, l.amount
FROM neolaw.pos_receipts r
JOIN neolaw.fin_journal_lines l ON l.receipt_id=r.receipt_id
JOIN neolaw.fin_accounts a ON a.account_code=l.account_code
WHERE r.workstation_user='SMOKE-TEST-ROLLBACK'
ORDER BY l.line_no;
ROLLBACK;
-- Final result must be zero receipts and NULL next_number.
SELECT (SELECT count(*) FROM neolaw.pos_receipts) AS posted_receipts,
       (SELECT next_number FROM neolaw.pos_receipt_number_control WHERE singleton) AS next_official_number;
