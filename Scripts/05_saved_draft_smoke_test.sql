-- Run in one session on the unused _test copy after 04. ALWAYS roll back.
BEGIN;
DO $$
DECLARE
    client bigint; attorney bigint; k uuid := gen_random_uuid(); k2 uuid := gen_random_uuid();
    snap jsonb; op_snap jsonb; bad jsonb; canonical jsonb; first_result record; retry_result record; lookup record;
    start_no bigint; ct bigint;
BEGIN
    IF right(current_database(),5) <> '_test' THEN RAISE EXCEPTION 'TEST DATABASE REQUIRED'; END IF;
    SELECT next_number INTO STRICT start_no FROM neolaw.pos_receipt_number_control WHERE singleton FOR UPDATE;
    IF start_no IS NOT NULL OR EXISTS(SELECT 1 FROM neolaw.pos_receipts) THEN
        RAISE EXCEPTION 'Run on an unused financial test database before initializing numbering.';
    END IF;
    SELECT min(clio_contact_id) INTO client FROM clio_source.contacts WHERE clio_contact_id>0;
    SELECT min(attorney_id) INTO attorney FROM directory.attorneys WHERE is_active;
    IF client IS NULL OR attorney IS NULL THEN RAISE EXCEPTION 'Directory contact and active attorney required.'; END IF;
    -- Actual WPF snapshot format: committed earlier entries plus final visible fields.
    snap := jsonb_build_object('clientId',client,'clientName','SYNTHETIC POSTING TEST',
      'matterId',NULL,'matterText','','attorneyId',attorney,'account','Trust','purpose','Test final advance',
      'allocationAmount','','method','Credit Card','amount','$750.00','reference','TEST-CARD-NOT-REAL',
      'thirdPartyName','SYNTHETIC PAYER','memo','ROLLBACK TEST',
      'allocations',jsonb_build_array(jsonb_build_object('clientId',client,'matterId',NULL,'matterDisplay','Client account — no matter',
         'attorneyId',attorney,'attorneyInitials','TEST','purpose','Test first advance','account','Trust','amount',600.00)),
      'instruments',jsonb_build_array(jsonb_build_object('method','Cash','amount',250.00,'reference','','payerName','SYNTHETIC POSTING TEST','isThirdPartyPayer',false)));
    INSERT INTO neolaw.pos_receipt_drafts(draft_key,workstation_user,client_id,snapshot) VALUES(k,'ADAPTER-SMOKE',client,snap);
    canonical := neolaw.pos_canonical_snapshot_v1(snap,client);
    IF (canonical #>> '{allocations,1,amount}')::numeric<>400 OR (canonical #>> '{instruments,1,amount}')::numeric<>750 THEN
        RAISE EXCEPTION 'FAIL: final editor rows were not materialized correctly.';
    END IF;
    RAISE NOTICE 'PASS: earlier entries plus visible rows produce $1,000; final allocation $400.';
    BEGIN
        PERFORM * FROM neolaw.pos_post_saved_draft_v1(k,'ADAPTER-SMOKE',snap);
        RAISE EXCEPTION 'FAIL: unconfigured numbering accepted.';
    EXCEPTION WHEN SQLSTATE '55000' THEN
        IF SQLERRM<>'Official receipt numbering has not been configured.' THEN RAISE; END IF;
        RAISE NOTICE 'PASS: official numbering must be configured.';
    END;
    UPDATE neolaw.pos_receipt_number_control SET next_number=1 WHERE singleton;
    BEGIN
        PERFORM * FROM neolaw.pos_post_saved_draft_v1(k,'WRONG-OWNER',snap);
        RAISE EXCEPTION 'FAIL: wrong owner accepted.';
    EXCEPTION WHEN SQLSTATE '22023' THEN
        IF SQLERRM<>'Draft not found in this recovery scope.' THEN RAISE; END IF;
        RAISE NOTICE 'PASS: recovery scope checked (not authentication).';
    END;
    BEGIN
        PERFORM * FROM neolaw.pos_post_saved_draft_v1(k,'ADAPTER-SMOKE',snap||'{"memo":"stale"}');
        RAISE EXCEPTION 'FAIL: stale snapshot accepted.';
    EXCEPTION WHEN SQLSTATE '22023' THEN
        IF SQLERRM<>'Draft changed; reload before posting.' THEN RAISE; END IF;
        RAISE NOTICE 'PASS: stale snapshot rejected.';
    END;
    BEGIN
        PERFORM neolaw.pos_canonical_snapshot_v1(snap||'{"amount":"750.001"}',client);
        RAISE EXCEPTION 'FAIL: fractional cents accepted.';
    EXCEPTION WHEN SQLSTATE '22023' THEN
        IF SQLERRM<>'Enter a valid payment amount in dollars and cents.' THEN RAISE; END IF;
        RAISE NOTICE 'PASS: fractional cents rejected without rounding.';
    END;
    BEGIN
        PERFORM neolaw.pos_canonical_snapshot_v1(snap||'{"method":"","amount":""}',client);
        RAISE EXCEPTION 'FAIL: missing final instrument accepted.';
    EXCEPTION WHEN SQLSTATE '22023' THEN
        IF SQLERRM<>'Complete the visible payment instrument or restore the preceding instrument.' THEN RAISE; END IF;
        RAISE NOTICE 'PASS: incomplete visible instrument rejected.';
    END;
    BEGIN
        PERFORM neolaw.pos_canonical_snapshot_v1(snap||'{"account":"Operating"}',client);
        RAISE EXCEPTION 'FAIL: mixed funds accepted.';
    EXCEPTION WHEN SQLSTATE '22023' THEN
        IF SQLERRM NOT LIKE 'Mixed Trust and Operating allocations are not enabled.%' THEN RAISE; END IF;
        RAISE NOTICE 'PASS: mixed destination blocked with actionable explanation.';
    END;
    SELECT * INTO STRICT first_result FROM neolaw.pos_post_saved_draft_v1(k,'ADAPTER-SMOKE',snap);
    IF first_result.receipt_number<>1 OR first_result.replayed THEN RAISE EXCEPTION 'FAIL: first posting result.'; END IF;
    SELECT * INTO STRICT retry_result FROM neolaw.pos_post_saved_draft_v1(k,'ADAPTER-SMOKE',snap);
    IF retry_result.receipt_id<>first_result.receipt_id OR NOT retry_result.replayed OR retry_result.receipt_number<>1 THEN RAISE EXCEPTION 'FAIL: replay.'; END IF;
    SELECT * INTO STRICT lookup FROM neolaw.pos_receipt_status_v1(k,'ADAPTER-SMOKE');
    IF lookup.draft_status<>'posted' OR lookup.receipt_id<>first_result.receipt_id THEN RAISE EXCEPTION 'FAIL: posting lookup.'; END IF;
    IF (SELECT next_number FROM neolaw.pos_receipt_number_control WHERE singleton)<>2 THEN RAISE EXCEPTION 'FAIL: duplicate consumed a number.'; END IF;
    RAISE NOTICE 'PASS: posted draft lookup and identical retry return original receipt.';
    IF NOT EXISTS(SELECT 1 FROM neolaw.pos_payment_instruments i WHERE i.receipt_id=first_result.receipt_id AND i.line_no=2 AND i.amount=750 AND i.is_third_party_payer AND i.payer_name='SYNTHETIC PAYER') THEN RAISE EXCEPTION 'FAIL: card payer missing.'; END IF;
    IF NOT EXISTS(SELECT 1 FROM neolaw.fin_journal_lines l WHERE l.receipt_id=first_result.receipt_id AND l.side='D' AND l.account_code='TR_CARD_CLEARING' AND l.amount=750) OR
       (SELECT sum(l.amount) FROM neolaw.fin_journal_lines l WHERE l.receipt_id=first_result.receipt_id AND l.side='C' AND l.account_code='TR_CLIENT_LIABILITY') IS DISTINCT FROM 1000::numeric THEN
       RAISE EXCEPTION 'FAIL: gross trust card credit altered.';
    END IF;
    RAISE NOTICE 'PASS: gross card receipt and trust liability independent of unknown fees.';
    -- Ordinary card payment; no earlier entries, all funds Operating.
    op_snap := snap||jsonb_build_object('account','Operating','purpose','Operating test','allocations','[]'::jsonb,'instruments','[]'::jsonb,'amount','$125.00','thirdPartyName','');
    INSERT INTO neolaw.pos_receipt_drafts(draft_key,workstation_user,client_id,snapshot) VALUES(k2,'ADAPTER-SMOKE',client,op_snap);
    SELECT * INTO STRICT first_result FROM neolaw.pos_post_saved_draft_v1(k2,'ADAPTER-SMOKE',op_snap);
    IF first_result.receipt_number<>2 OR NOT EXISTS(SELECT 1 FROM neolaw.fin_journal_lines l WHERE l.receipt_id=first_result.receipt_id AND l.side='D' AND l.account_code='OP_CARD_CLEARING' AND l.amount=125) THEN RAISE EXCEPTION 'FAIL: ordinary Operating card routing.'; END IF;
    RAISE NOTICE 'PASS: ordinary Operating card receipt uses Operating clearing.';
    SELECT count(*) INTO ct FROM neolaw.pos_receipts WHERE workstation_user='ADAPTER-SMOKE';
    IF ct<>2 THEN RAISE EXCEPTION 'FAIL: incorrect receipt count.'; END IF;
END;
$$;
SET CONSTRAINTS ALL IMMEDIATE;
SELECT r.receipt_number,l.account_code,l.side,l.amount
FROM neolaw.pos_receipts r JOIN neolaw.fin_journal_lines l USING(receipt_id)
WHERE r.workstation_user='ADAPTER-SMOKE' ORDER BY r.receipt_number,l.line_no;
ROLLBACK;
SELECT (SELECT count(*) FROM neolaw.pos_receipts) AS posted_receipts,
       (SELECT next_number FROM neolaw.pos_receipt_number_control WHERE singleton) AS next_official_number;
