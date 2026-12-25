-- NeoLaw Financial Foundation v1. Run once, as the database owner, on a test copy first.
-- No production posting grants, official numbers, or financial transactions are created.
BEGIN;

-- Existing Drafts v1 constraint name is PostgreSQL's default for this inline check.
-- Fail (and roll back) if your deployed schema differs; do not drop other checks.
ALTER TABLE neolaw.pos_receipt_drafts
    DROP CONSTRAINT pos_receipt_drafts_status_check;
ALTER TABLE neolaw.pos_receipt_drafts
    ADD CONSTRAINT pos_receipt_drafts_status_check
    CHECK (status IN ('in_progress','discarded','posted')),
    ADD COLUMN posted_at timestamptz,
    ADD CONSTRAINT ck_pos_draft_posted_time
    CHECK ((status = 'posted') = (posted_at IS NOT NULL));

-- Use numeric without a scale typmod: numeric(14,2) would round input before CHECK.
CREATE DOMAIN neolaw.positive_money AS numeric
    CHECK (VALUE > 0 AND VALUE <= 999999999999.99 AND VALUE = trunc(VALUE, 2));

CREATE TABLE neolaw.pos_receipt_number_control (
    singleton boolean PRIMARY KEY DEFAULT true CHECK (singleton),
    next_number bigint CHECK (next_number > 0)
);
INSERT INTO neolaw.pos_receipt_number_control (singleton, next_number) VALUES (true, NULL);

CREATE TABLE neolaw.pos_receipts (
    receipt_id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    receipt_number bigint NOT NULL UNIQUE CHECK (receipt_number > 0),
    draft_key uuid NOT NULL UNIQUE REFERENCES neolaw.pos_receipt_drafts(draft_key),
    client_id bigint NOT NULL CHECK (client_id > 0),
    client_name text NOT NULL CHECK (length(btrim(client_name)) BETWEEN 1 AND 500),
    memo text NOT NULL DEFAULT '' CHECK (length(memo) <= 4000),
    total_received neolaw.positive_money NOT NULL,
    posted_at timestamptz NOT NULL,
    receipt_date date NOT NULL,
    -- Local test identity only; not a verified NeoLaw staff principal.
    posted_by_db_role text NOT NULL,
    workstation_user text NOT NULL,
    -- Exact canonical submission for safe retry comparison; protected as financial data.
    submission jsonb NOT NULL CHECK (jsonb_typeof(submission) = 'object')
);

CREATE TABLE neolaw.pos_receipt_allocations (
    receipt_id bigint NOT NULL REFERENCES neolaw.pos_receipts(receipt_id),
    line_no integer NOT NULL CHECK (line_no > 0),
    matter_id bigint CHECK (matter_id > 0),
    matter_display text NOT NULL CHECK (length(matter_display) <= 2000),
    attorney_id bigint NOT NULL REFERENCES directory.attorneys(attorney_id),
    attorney_initials text NOT NULL CHECK (length(btrim(attorney_initials)) BETWEEN 1 AND 10),
    destination text NOT NULL CHECK (destination IN ('Trust','Operating')),
    purpose text NOT NULL CHECK (length(btrim(purpose)) BETWEEN 1 AND 2000),
    amount neolaw.positive_money NOT NULL,
    PRIMARY KEY (receipt_id, line_no)
);

CREATE TABLE neolaw.pos_payment_instruments (
    receipt_id bigint NOT NULL REFERENCES neolaw.pos_receipts(receipt_id),
    line_no integer NOT NULL CHECK (line_no > 0),
    method text NOT NULL CHECK (method IN ('Cash','Check','Credit Card','Debit Card',
        'Money Order','Cashier''s Check','ACH','Wire')),
    amount neolaw.positive_money NOT NULL,
    reference text NOT NULL DEFAULT '' CHECK (length(reference) <= 200),
    payer_name text NOT NULL CHECK (length(btrim(payer_name)) BETWEEN 1 AND 500),
    is_third_party_payer boolean NOT NULL,
    -- Optional linkage to a directory contact; not required for external payers.
    payer_contact_id bigint CHECK (payer_contact_id > 0),
    CHECK (method = 'Cash' OR length(btrim(reference)) > 0),
    PRIMARY KEY (receipt_id, line_no)
);

-- Minimal receipt-stage accounts, not a complete GL or a bank account register.
CREATE TABLE neolaw.fin_accounts (
    account_code text PRIMARY KEY,
    account_name text NOT NULL,
    fund text NOT NULL CHECK (fund IN ('Trust','Operating')),
    account_class text NOT NULL CHECK (account_class IN ('asset','liability','clearing'))
);
INSERT INTO neolaw.fin_accounts VALUES
    ('TR_CASH_PENDING','Trust cash pending deposit','Trust','asset'),
    ('TR_CHECK_PENDING','Trust checks and similar instruments pending deposit','Trust','asset'),
    ('TR_CARD_CLEARING','Trust card settlement clearing','Trust','asset'),
    ('TR_TRANSFER_CLEARING','Trust electronic transfer clearing','Trust','asset'),
    ('TR_CLIENT_LIABILITY','Client trust funds received','Trust','liability'),
    ('OP_CASH_PENDING','Operating cash pending deposit','Operating','asset'),
    ('OP_CHECK_PENDING','Operating checks and similar instruments pending deposit','Operating','asset'),
    ('OP_CARD_CLEARING','Operating card settlement clearing','Operating','asset'),
    ('OP_TRANSFER_CLEARING','Operating electronic transfer clearing','Operating','asset'),
    ('OP_RECEIPT_CLEARING','Operating receipts pending accounting classification','Operating','clearing');

CREATE TABLE neolaw.fin_journal_entries (
    entry_id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    receipt_id bigint NOT NULL UNIQUE REFERENCES neolaw.pos_receipts(receipt_id),
    entry_type text NOT NULL CHECK (entry_type = 'receipt'),
    posted_at timestamptz NOT NULL,
    UNIQUE (entry_id, receipt_id)
);
CREATE TABLE neolaw.fin_journal_lines (
    entry_id bigint NOT NULL,
    receipt_id bigint NOT NULL,
    line_no integer NOT NULL CHECK (line_no > 0),
    account_code text NOT NULL REFERENCES neolaw.fin_accounts(account_code),
    side char(1) NOT NULL CHECK (side IN ('D','C')),
    amount neolaw.positive_money NOT NULL,
    allocation_line_no integer,
    instrument_line_no integer,
    PRIMARY KEY (entry_id, line_no),
    FOREIGN KEY (entry_id, receipt_id) REFERENCES neolaw.fin_journal_entries(entry_id, receipt_id),
    FOREIGN KEY (receipt_id, allocation_line_no) REFERENCES neolaw.pos_receipt_allocations(receipt_id, line_no),
    FOREIGN KEY (receipt_id, instrument_line_no) REFERENCES neolaw.pos_payment_instruments(receipt_id, line_no),
    UNIQUE (receipt_id, allocation_line_no),
    UNIQUE (receipt_id, instrument_line_no),
    CHECK ((side = 'D' AND instrument_line_no IS NOT NULL AND allocation_line_no IS NULL) OR
           (side = 'C' AND allocation_line_no IS NOT NULL AND instrument_line_no IS NULL))
);
CREATE TABLE neolaw.fin_audit_events (
    event_id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    receipt_id bigint NOT NULL REFERENCES neolaw.pos_receipts(receipt_id),
    event_type text NOT NULL CHECK (event_type = 'receipt_posted'),
    occurred_at timestamptz NOT NULL,
    actor_db_role text NOT NULL,
    UNIQUE (receipt_id, event_type)
);
CREATE INDEX ix_pos_receipts_date ON neolaw.pos_receipts(receipt_date, receipt_number);
CREATE INDEX ix_pos_receipts_client ON neolaw.pos_receipts(client_id, posted_at DESC);
CREATE INDEX ix_pos_alloc_matter ON neolaw.pos_receipt_allocations(matter_id) WHERE matter_id IS NOT NULL;
CREATE INDEX ix_pos_alloc_attorney ON neolaw.pos_receipt_allocations(attorney_id);
CREATE INDEX ix_fin_lines_account ON neolaw.fin_journal_lines(account_code, entry_id);

-- Ordinary UPDATE/DELETE operations cannot alter posted records. Future reversals
-- will add compensating entries, not bypass this safeguard. Owners/DBAs still
-- control DDL and can bypass triggers; this is not tamper-proof storage.
CREATE FUNCTION neolaw.reject_financial_mutation() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'Posted financial records cannot be updated or deleted.' USING ERRCODE = '55000';
END;
$$;
DO $$
DECLARE t text;
BEGIN
    FOREACH t IN ARRAY ARRAY['pos_receipts','pos_receipt_allocations','pos_payment_instruments',
        'fin_journal_entries','fin_journal_lines','fin_audit_events'] LOOP
        EXECUTE format('CREATE TRIGGER immutable_posted BEFORE UPDATE OR DELETE ON neolaw.%I '
            'FOR EACH ROW EXECUTE FUNCTION neolaw.reject_financial_mutation()', t);
    END LOOP;
END;
$$;

-- Protect posted draft snapshots even from the pre-existing connector UPDATE grant.
CREATE FUNCTION neolaw.guard_posted_draft() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF OLD.status = 'posted' THEN
        RAISE EXCEPTION 'Posted draft cannot be modified.' USING ERRCODE = '55000';
    END IF;
    IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;
    IF NEW.status = 'posted' AND OLD.status <> 'in_progress' THEN
        RAISE EXCEPTION 'Only an open draft can be posted.' USING ERRCODE = '55000';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER guard_posted_draft BEFORE UPDATE OR DELETE ON neolaw.pos_receipt_drafts
FOR EACH ROW EXECUTE FUNCTION neolaw.guard_posted_draft();

-- Fund-specific clearing accounts. Funds have been received, not yet deposited.
CREATE FUNCTION neolaw.receipt_debit_account(p_fund text, p_method text) RETURNS text
LANGUAGE sql IMMUTABLE STRICT AS $$
    SELECT CASE p_fund WHEN 'Trust' THEN 'TR_' WHEN 'Operating' THEN 'OP_' END ||
        CASE WHEN p_method = 'Cash' THEN 'CASH_PENDING'
             WHEN p_method IN ('Check','Money Order','Cashier''s Check') THEN 'CHECK_PENDING'
             WHEN p_method IN ('Credit Card','Debit Card') THEN 'CARD_CLEARING'
             WHEN p_method IN ('ACH','Wire') THEN 'TRANSFER_CLEARING' END;
$$;

-- Cross-table consistency check. Deferred so the complete transaction can be built
-- before validation. Called for new rows and any new posted draft transition.
CREATE FUNCTION neolaw.assert_receipt_consistent(p_receipt_id bigint) RETURNS void
LANGUAGE plpgsql AS $$
DECLARE r neolaw.pos_receipts%ROWTYPE; d neolaw.pos_receipt_drafts%ROWTYPE;
    j_id bigint; a_total numeric; i_total numeric; debit_total numeric; credit_total numeric;
    fund_name text; fund_count integer;
BEGIN
    SELECT * INTO STRICT r FROM neolaw.pos_receipts WHERE receipt_id = p_receipt_id;
    SELECT * INTO STRICT d FROM neolaw.pos_receipt_drafts WHERE draft_key = r.draft_key;
    IF d.status <> 'posted' OR d.client_id <> r.client_id OR d.posted_at IS DISTINCT FROM r.posted_at THEN
        RAISE EXCEPTION 'Posted receipt and draft do not agree.' USING ERRCODE = '23514';
    END IF;
    SELECT sum(amount), min(destination), count(DISTINCT destination) INTO a_total, fund_name, fund_count
        FROM neolaw.pos_receipt_allocations WHERE receipt_id = p_receipt_id;
    SELECT sum(amount) INTO i_total FROM neolaw.pos_payment_instruments WHERE receipt_id = p_receipt_id;
    IF a_total IS DISTINCT FROM r.total_received OR i_total IS DISTINCT FROM r.total_received OR fund_count <> 1 THEN
        RAISE EXCEPTION 'Receipt allocations and instruments must balance in a single fund for v1.' USING ERRCODE = '23514';
    END IF;
    SELECT entry_id INTO j_id FROM neolaw.fin_journal_entries WHERE receipt_id = p_receipt_id;
    IF NOT FOUND THEN RAISE EXCEPTION 'Receipt journal missing.' USING ERRCODE = '23514'; END IF;
    SELECT sum(amount) FILTER (WHERE side='D'), sum(amount) FILTER (WHERE side='C')
        INTO debit_total, credit_total FROM neolaw.fin_journal_lines WHERE entry_id=j_id;
    IF debit_total IS DISTINCT FROM r.total_received OR credit_total IS DISTINCT FROM r.total_received THEN
        RAISE EXCEPTION 'Receipt journal does not balance.' USING ERRCODE = '23514';
    END IF;
    IF EXISTS (SELECT 1 FROM neolaw.pos_payment_instruments i
        LEFT JOIN neolaw.fin_journal_lines l ON l.receipt_id=i.receipt_id AND l.instrument_line_no=i.line_no
        WHERE i.receipt_id=p_receipt_id AND (l.entry_id IS NULL OR l.amount <> i.amount OR
            l.account_code IS DISTINCT FROM neolaw.receipt_debit_account(fund_name,i.method))) OR
       EXISTS (SELECT 1 FROM neolaw.pos_receipt_allocations a
        LEFT JOIN neolaw.fin_journal_lines l ON l.receipt_id=a.receipt_id AND l.allocation_line_no=a.line_no
        WHERE a.receipt_id=p_receipt_id AND (l.entry_id IS NULL OR l.amount <> a.amount OR
            l.account_code IS DISTINCT FROM CASE a.destination WHEN 'Trust' THEN 'TR_CLIENT_LIABILITY' ELSE 'OP_RECEIPT_CLEARING' END)) THEN
        RAISE EXCEPTION 'Receipt journal source lines are incomplete or misclassified.' USING ERRCODE = '23514';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM neolaw.fin_audit_events WHERE receipt_id=p_receipt_id AND event_type='receipt_posted') THEN
        RAISE EXCEPTION 'Receipt posting audit event missing.' USING ERRCODE = '23514';
    END IF;
END;
$$;
CREATE FUNCTION neolaw.check_receipt_row() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    PERFORM neolaw.assert_receipt_consistent(NEW.receipt_id);
    RETURN NULL;
END;
$$;
DO $$
DECLARE t text;
BEGIN
    FOREACH t IN ARRAY ARRAY['pos_receipts','pos_receipt_allocations','pos_payment_instruments',
        'fin_journal_entries','fin_journal_lines','fin_audit_events'] LOOP
        EXECUTE format('CREATE CONSTRAINT TRIGGER receipt_consistency AFTER INSERT ON neolaw.%I '
            'DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION neolaw.check_receipt_row()', t);
    END LOOP;
END;
$$;
CREATE FUNCTION neolaw.check_posted_draft_link() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE r_id bigint;
BEGIN
    IF NEW.status = 'posted' THEN
        SELECT receipt_id INTO r_id FROM neolaw.pos_receipts WHERE draft_key=NEW.draft_key;
        IF NOT FOUND THEN RAISE EXCEPTION 'Posted draft has no receipt.' USING ERRCODE = '23514'; END IF;
        PERFORM neolaw.assert_receipt_consistent(r_id);
    END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER posted_draft_link AFTER INSERT OR UPDATE ON neolaw.pos_receipt_drafts
DEFERRABLE INITIALLY DEFERRED FOR EACH ROW WHEN (NEW.status='posted')
EXECUTE FUNCTION neolaw.check_posted_draft_link();

-- Administrative proof-of-concept only. No HTTP endpoint or application EXECUTE grant.
-- The later API must construct this canonical payload from the saved draft and validate
-- its equality to the operator's intent; p_expected_snapshot guards against stale saves.
-- No authenticated staff identity is available yet, so log session_user honestly.
CREATE FUNCTION neolaw.post_receipt_v1(p_draft_key uuid, p_expected_snapshot jsonb, p_payload jsonb)
RETURNS TABLE (receipt_id bigint, receipt_number bigint, replayed boolean)
LANGUAGE plpgsql SECURITY INVOKER AS $$
DECLARE d neolaw.pos_receipt_drafts%ROWTYPE; existing neolaw.pos_receipts%ROWTYPE;
    a jsonb; i jsonb; aid bigint; mid bigint; initials text; fund_name text;
    total_a numeric := 0; total_i numeric := 0; amt numeric; next_no bigint;
    rid bigint; jid bigint; at_time timestamptz; n integer; debit_count integer;
BEGIN
    SELECT * INTO d FROM neolaw.pos_receipt_drafts WHERE draft_key=p_draft_key FOR UPDATE;
    IF NOT FOUND THEN RAISE EXCEPTION 'Draft not found.' USING ERRCODE = '22023'; END IF;
    IF d.snapshot IS DISTINCT FROM p_expected_snapshot THEN
        RAISE EXCEPTION 'Draft changed; reload before posting.' USING ERRCODE = '22023';
    END IF;
    IF d.status='posted' THEN
        SELECT * INTO STRICT existing FROM neolaw.pos_receipts r WHERE r.draft_key=p_draft_key;
        IF existing.submission IS DISTINCT FROM p_payload THEN
            RAISE EXCEPTION 'Draft already posted with a different submission.' USING ERRCODE = '22023';
        END IF;
        RETURN QUERY SELECT existing.receipt_id, existing.receipt_number, true;
        RETURN;
    END IF;
    IF d.status <> 'in_progress' THEN RAISE EXCEPTION 'Draft is not open.' USING ERRCODE = '22023'; END IF;
    IF jsonb_typeof(p_payload) IS DISTINCT FROM 'object' OR octet_length(p_payload::text)>262144 OR
       jsonb_typeof(p_payload->'clientId') IS DISTINCT FROM 'number' OR
       (p_payload->>'clientId')::bigint IS DISTINCT FROM d.client_id OR
       jsonb_typeof(p_payload->'clientName') IS DISTINCT FROM 'string' OR
       nullif(btrim(p_payload->>'clientName'),'') IS NULL OR
       jsonb_typeof(p_payload->'allocations') IS DISTINCT FROM 'array' OR
       jsonb_typeof(p_payload->'instruments') IS DISTINCT FROM 'array' THEN
        RAISE EXCEPTION 'Invalid canonical receipt payload.' USING ERRCODE = '22023';
    END IF;
    IF jsonb_array_length(p_payload->'allocations') NOT BETWEEN 1 AND 100 OR
       jsonb_array_length(p_payload->'instruments') NOT BETWEEN 1 AND 100 THEN
        RAISE EXCEPTION 'Receipt requires 1 to 100 allocations and instruments.' USING ERRCODE = '22023';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM clio_source.contacts c WHERE c.clio_contact_id=d.client_id) THEN
        RAISE EXCEPTION 'Client not found in directory.' USING ERRCODE = '22023';
    END IF;
    FOR a IN SELECT value FROM jsonb_array_elements(p_payload->'allocations') LOOP
        IF jsonb_typeof(a) IS DISTINCT FROM 'object' OR
           jsonb_typeof(a->'attorneyId') IS DISTINCT FROM 'number' OR
           jsonb_typeof(a->'amount') IS DISTINCT FROM 'number' OR
           jsonb_typeof(a->'purpose') IS DISTINCT FROM 'string' OR
           nullif(btrim(a->>'purpose'),'') IS NULL OR
           coalesce(a->>'account','') NOT IN ('Trust','Operating') THEN
            RAISE EXCEPTION 'Invalid allocation.' USING ERRCODE = '22023';
        END IF;
        aid := (a->>'attorneyId')::bigint;
        IF NOT EXISTS (SELECT 1 FROM directory.attorneys t WHERE t.attorney_id=aid AND t.is_active) THEN
            RAISE EXCEPTION 'Allocation requires an active attorney.' USING ERRCODE = '22023';
        END IF;
        mid := (a->>'matterId')::bigint;
        IF mid IS NOT NULL AND NOT EXISTS (SELECT 1 FROM clio_source.matters m WHERE m.clio_matter_id=mid AND m.payload #>> '{client,id}'=d.client_id::text) THEN
            RAISE EXCEPTION 'Matter is not associated with this client.' USING ERRCODE = '22023';
        END IF;
        IF fund_name IS NULL THEN fund_name := a->>'account'; END IF;
        IF fund_name <> a->>'account' THEN RAISE EXCEPTION 'Mixed Trust/Operating receipts require a deposit policy before posting.' USING ERRCODE = '22023'; END IF;
        amt := (a->>'amount')::numeric::neolaw.positive_money;
        total_a := total_a + amt;
    END LOOP;
    FOR i IN SELECT value FROM jsonb_array_elements(p_payload->'instruments') LOOP
        IF jsonb_typeof(i) IS DISTINCT FROM 'object' OR jsonb_typeof(i->'amount') IS DISTINCT FROM 'number' OR
           coalesce(i->>'method','') NOT IN ('Cash','Check','Credit Card','Debit Card','Money Order','Cashier''s Check','ACH','Wire') OR
           jsonb_typeof(i->'isThirdPartyPayer') IS DISTINCT FROM 'boolean' OR
           (i->>'method' <> 'Cash' AND nullif(btrim(i->>'reference'),'') IS NULL) OR
           ((i->>'isThirdPartyPayer')::boolean AND (jsonb_typeof(i->'payerName') IS DISTINCT FROM 'string' OR nullif(btrim(i->>'payerName'),'') IS NULL)) THEN
            RAISE EXCEPTION 'Invalid payment instrument or payer.' USING ERRCODE = '22023';
        END IF;
        amt := (i->>'amount')::numeric::neolaw.positive_money;
        total_i := total_i + amt;
    END LOOP;
    IF total_a <> total_i OR total_i <= 0 OR total_i > 999999999999.99 THEN
        RAISE EXCEPTION 'Allocated and received totals must match.' USING ERRCODE = '22023';
    END IF;
    -- One row lock serializes receipt numbers. Counter increment rolls back on failure.
    UPDATE neolaw.pos_receipt_number_control c SET next_number=c.next_number+1
        WHERE c.singleton AND c.next_number IS NOT NULL AND c.next_number < 9223372036854775807
        RETURNING c.next_number-1 INTO next_no;
    IF NOT FOUND THEN RAISE EXCEPTION 'Official receipt numbering has not been configured.' USING ERRCODE = '55000'; END IF;
    at_time := clock_timestamp();
    INSERT INTO neolaw.pos_receipts (receipt_number,draft_key,client_id,client_name,memo,total_received,posted_at,
        receipt_date,posted_by_db_role,workstation_user,submission)
    VALUES (next_no,p_draft_key,d.client_id,btrim(p_payload->>'clientName'),coalesce(p_payload->>'memo',''),total_i,at_time,
        (at_time AT TIME ZONE 'America/Chicago')::date,session_user,d.workstation_user,p_payload)
    RETURNING pos_receipts.receipt_id INTO rid;
    n := 0;
    FOR a IN SELECT value FROM jsonb_array_elements(p_payload->'allocations') LOOP
        n := n+1;
        aid := (a->>'attorneyId')::bigint; mid := (a->>'matterId')::bigint;
        SELECT t.initials INTO STRICT initials FROM directory.attorneys t WHERE t.attorney_id=aid AND t.is_active;
        INSERT INTO neolaw.pos_receipt_allocations VALUES (rid,n,mid,
            CASE WHEN mid IS NULL THEN 'Client account — no matter' ELSE coalesce(a->>'matterDisplay','') END,
            aid,initials,a->>'account',btrim(a->>'purpose'),(a->>'amount')::numeric);
    END LOOP;
    n := 0;
    FOR i IN SELECT value FROM jsonb_array_elements(p_payload->'instruments') LOOP
        n := n+1;
        INSERT INTO neolaw.pos_payment_instruments VALUES (rid,n,i->>'method',(i->>'amount')::numeric,
            coalesce(btrim(i->>'reference'),''),
            CASE WHEN (i->>'isThirdPartyPayer')::boolean THEN btrim(i->>'payerName') ELSE btrim(p_payload->>'clientName') END,
            (i->>'isThirdPartyPayer')::boolean,
            CASE WHEN (i->>'isThirdPartyPayer')::boolean THEN NULL ELSE d.client_id END);
    END LOOP;
    INSERT INTO neolaw.fin_journal_entries (receipt_id,entry_type,posted_at) VALUES (rid,'receipt',at_time)
        RETURNING entry_id INTO jid;
    INSERT INTO neolaw.fin_journal_lines (entry_id,receipt_id,line_no,account_code,side,amount,instrument_line_no)
        SELECT jid,rid,t.line_no,neolaw.receipt_debit_account(fund_name,t.method),'D',t.amount,t.line_no
        FROM neolaw.pos_payment_instruments t WHERE t.receipt_id=rid;
    GET DIAGNOSTICS debit_count = ROW_COUNT;
    INSERT INTO neolaw.fin_journal_lines (entry_id,receipt_id,line_no,account_code,side,amount,allocation_line_no)
        SELECT jid,rid,debit_count+al.line_no,CASE al.destination WHEN 'Trust' THEN 'TR_CLIENT_LIABILITY' ELSE 'OP_RECEIPT_CLEARING' END,
            'C',al.amount,al.line_no FROM neolaw.pos_receipt_allocations al WHERE al.receipt_id=rid;
    INSERT INTO neolaw.fin_audit_events (receipt_id,event_type,occurred_at,actor_db_role) VALUES (rid,'receipt_posted',at_time,session_user);
    UPDATE neolaw.pos_receipt_drafts SET status='posted', posted_at=at_time, updated_at=at_time WHERE draft_key=p_draft_key;
    PERFORM neolaw.assert_receipt_consistent(rid);
    RETURN QUERY SELECT rid,next_no,false;
END;
$$;

-- Explicitly revoke PUBLIC's default EXECUTE privilege. No connector permissions
-- are granted in this migration. Review existing default ACLs before deployment.
REVOKE ALL ON FUNCTION neolaw.post_receipt_v1(uuid,jsonb,jsonb) FROM PUBLIC;
REVOKE ALL ON TABLE neolaw.pos_receipt_number_control,neolaw.pos_receipts,
    neolaw.pos_receipt_allocations,neolaw.pos_payment_instruments,neolaw.fin_accounts,
    neolaw.fin_journal_entries,neolaw.fin_journal_lines,neolaw.fin_audit_events FROM PUBLIC;
COMMIT;
