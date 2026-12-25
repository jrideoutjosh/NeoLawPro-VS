-- Development posting adapter. Run on a TEST COPY of Financial Foundation v1.
-- No receipt numbers initialized, no posting grants issued by this migration.
BEGIN;
DO $$
BEGIN
    IF right(current_database(),5) <> '_test' THEN
        RAISE EXCEPTION 'Install the posting adapter on a separate database whose name ends in _test.';
    END IF;
END;
$$;

-- Current MetroShell snapshot v1 uses en-US currency text for the visible payment.
-- Reject rather than round or interpret ambiguous locale formats.
CREATE FUNCTION neolaw.pos_parse_editor_money_v1(p_text text) RETURNS numeric
LANGUAGE plpgsql IMMUTABLE SET search_path = pg_catalog, pg_temp AS $$
DECLARE v text := btrim(p_text); n numeric;
BEGIN
    IF v IS NULL OR length(v)>32 OR v !~ '^[$]?([0-9]+|[0-9]{1,3}(,[0-9]{3})+)([.][0-9]{1,2})?$' THEN
        RAISE EXCEPTION 'Enter a valid payment amount in dollars and cents.' USING ERRCODE='22023';
    END IF;
    n := replace(replace(v,'$',''),',','')::numeric;
    IF n <= 0 OR n > 999999999999.99 THEN
        RAISE EXCEPTION 'Enter a positive payment amount within the supported limit.' USING ERRCODE='22023';
    END IF;
    RETURN n;
END;
$$;

CREATE FUNCTION neolaw.pos_canonical_snapshot_v1(s jsonb, p_client bigint) RETURNS jsonb
LANGUAGE plpgsql SET search_path = pg_catalog, pg_temp AS $$
DECLARE
    a jsonb; i jsonb; allocations jsonb := '[]'; instruments jsonb := '[]';
    received numeric := 0; allocated numeric := 0; amt numeric; remainder numeric;
    client_name text; third_party text; fund text; method_name text;
BEGIN
    IF jsonb_typeof(s) IS DISTINCT FROM 'object' OR
       jsonb_typeof(s->'clientId') IS DISTINCT FROM 'number' OR
       (s->>'clientId')::bigint IS DISTINCT FROM p_client OR
       jsonb_typeof(s->'clientName') IS DISTINCT FROM 'string' OR
       jsonb_typeof(s->'memo') IS DISTINCT FROM 'string' OR
       jsonb_typeof(s->'reference') IS DISTINCT FROM 'string' OR
       jsonb_typeof(s->'thirdPartyName') IS DISTINCT FROM 'string' OR
       jsonb_typeof(s->'matterText') IS DISTINCT FROM 'string' OR
       jsonb_typeof(s->'purpose') IS DISTINCT FROM 'string' OR
       jsonb_typeof(s->'account') IS DISTINCT FROM 'string' OR
       coalesce(jsonb_typeof(s->'matterId'),'missing') NOT IN ('number','null') OR
       jsonb_typeof(s->'allocations') IS DISTINCT FROM 'array' OR
       jsonb_typeof(s->'instruments') IS DISTINCT FROM 'array' THEN
        RAISE EXCEPTION 'Unsupported or incomplete receipt draft.' USING ERRCODE='22023';
    END IF;
    client_name := btrim(s->>'clientName');
    IF client_name='' OR length(client_name)>500 OR length(coalesce(s->>'memo',''))>4000 THEN
        RAISE EXCEPTION 'Complete the client name and shorten the memo if necessary.' USING ERRCODE='22023';
    END IF;
    IF jsonb_array_length(s->'allocations')>99 OR jsonb_array_length(s->'instruments')>99 THEN
        RAISE EXCEPTION 'A receipt can contain at most 100 allocations and instruments.' USING ERRCODE='22023';
    END IF;
    -- Earlier saved instruments, followed by the visible mandatory final instrument.
    FOR i IN SELECT value FROM jsonb_array_elements(s->'instruments') LOOP
        IF jsonb_typeof(i) IS DISTINCT FROM 'object' OR jsonb_typeof(i->'amount') IS DISTINCT FROM 'number' OR
           jsonb_typeof(i->'isThirdPartyPayer') IS DISTINCT FROM 'boolean' OR
           jsonb_typeof(i->'method') IS DISTINCT FROM 'string' OR
           jsonb_typeof(i->'reference') IS DISTINCT FROM 'string' OR
           jsonb_typeof(i->'payerName') IS DISTINCT FROM 'string' THEN
            RAISE EXCEPTION 'Invalid earlier payment instrument.' USING ERRCODE='22023';
        END IF;
        amt := (i->>'amount')::numeric::neolaw.positive_money;
        received := received + amt;
        instruments := instruments || jsonb_build_array(jsonb_build_object(
            'method',i->>'method','amount',amt,'reference',coalesce(i->>'reference',''),
            'isThirdPartyPayer',(i->>'isThirdPartyPayer')::boolean,
            'payerName',CASE WHEN (i->>'isThirdPartyPayer')::boolean THEN btrim(i->>'payerName') ELSE client_name END));
    END LOOP;
    IF jsonb_typeof(s->'amount') IS DISTINCT FROM 'string' OR
       jsonb_typeof(s->'method') IS DISTINCT FROM 'string' OR coalesce(s->>'method','')='' THEN
        RAISE EXCEPTION 'Complete the visible payment instrument or restore the preceding instrument.' USING ERRCODE='22023';
    END IF;
    amt := neolaw.pos_parse_editor_money_v1(s->>'amount');
    third_party := btrim(coalesce(s->>'thirdPartyName',''));
    received := received + amt;
    instruments := instruments || jsonb_build_array(jsonb_build_object(
        'method',s->>'method','amount',amt,'reference',coalesce(s->>'reference',''),
        'isThirdPartyPayer',third_party<>'','payerName',CASE WHEN third_party<>'' THEN third_party ELSE client_name END));
    FOR i IN SELECT value FROM jsonb_array_elements(instruments) LOOP
        method_name := coalesce(i->>'method','');
        IF method_name NOT IN ('Cash','Check','Credit Card','Debit Card','Money Order','Cashier''s Check','ACH','Wire') THEN
            RAISE EXCEPTION 'Select a supported payment method.' USING ERRCODE='22023';
        END IF;
        IF method_name<>'Cash' AND nullif(btrim(i->>'reference'),'') IS NULL THEN
            RAISE EXCEPTION 'Enter a payment reference for every non-cash instrument.' USING ERRCODE='22023';
        END IF;
        IF length(coalesce(i->>'reference',''))>200 OR nullif(btrim(i->>'payerName'),'') IS NULL OR length(i->>'payerName')>500 THEN
            RAISE EXCEPTION 'Complete the payer name and verify the payment reference length.' USING ERRCODE='22023';
        END IF;
    END LOOP;
    -- Earlier explicit allocations; the visible final allocation receives the remainder.
    FOR a IN SELECT value FROM jsonb_array_elements(s->'allocations') LOOP
        IF jsonb_typeof(a) IS DISTINCT FROM 'object' OR jsonb_typeof(a->'clientId') IS DISTINCT FROM 'number' OR
           (a->>'clientId')::bigint IS DISTINCT FROM p_client OR jsonb_typeof(a->'amount') IS DISTINCT FROM 'number' OR
           jsonb_typeof(a->'purpose') IS DISTINCT FROM 'string' OR
           jsonb_typeof(a->'account') IS DISTINCT FROM 'string' OR
           jsonb_typeof(a->'matterDisplay') IS DISTINCT FROM 'string' OR
           coalesce(jsonb_typeof(a->'matterId'),'missing') NOT IN ('number','null') THEN
            RAISE EXCEPTION 'Invalid earlier allocation or client mismatch.' USING ERRCODE='22023';
        END IF;
        amt := (a->>'amount')::numeric::neolaw.positive_money;
        allocated := allocated + amt;
        allocations := allocations || jsonb_build_array(jsonb_build_object(
            'matterId',a->'matterId','matterDisplay',coalesce(a->>'matterDisplay',''),
            'attorneyId',a->'attorneyId','account',a->>'account','purpose',a->>'purpose','amount',amt));
    END LOOP;
    remainder := received-allocated;
    IF remainder<=0 THEN
        RAISE EXCEPTION 'No funds remain for the final allocation. Adjust the earlier allocations or payments.' USING ERRCODE='22023';
    END IF;
    IF s->>'matterId' IS NULL AND btrim(coalesce(s->>'matterText',''))<>'' THEN
        RAISE EXCEPTION 'Select a valid matter or clear the matter field.' USING ERRCODE='22023';
    END IF;
    allocations := allocations || jsonb_build_array(jsonb_build_object(
        'matterId',s->'matterId','matterDisplay',coalesce(s->>'matterText',''),
        'attorneyId',s->'attorneyId','account',s->>'account','purpose',s->>'purpose','amount',remainder));
    FOR a IN SELECT value FROM jsonb_array_elements(allocations) LOOP
        IF jsonb_typeof(a->'attorneyId') IS DISTINCT FROM 'number' OR
           (a->>'attorneyId')::bigint<=0 THEN
            RAISE EXCEPTION 'Select an active attorney for every allocation.' USING ERRCODE='22023';
        END IF;
        IF jsonb_typeof(a->'matterId') NOT IN ('number','null') OR
           ((a->>'matterId') IS NOT NULL AND (a->>'matterId')::bigint<=0) THEN
            RAISE EXCEPTION 'Invalid matter identifier.' USING ERRCODE='22023';
        END IF;
        IF nullif(btrim(a->>'purpose'),'') IS NULL OR length(a->>'purpose')>2000 OR length(a->>'matterDisplay')>2000 THEN
            RAISE EXCEPTION 'Enter a valid purpose for every allocation.' USING ERRCODE='22023';
        END IF;
        IF coalesce(a->>'account','') NOT IN ('Trust','Operating') THEN
            RAISE EXCEPTION 'Select Trust or Operating for every allocation.' USING ERRCODE='22023';
        END IF;
        IF fund IS NULL THEN fund := a->>'account'; END IF;
        IF fund<>a->>'account' THEN
            RAISE EXCEPTION 'Mixed Trust and Operating allocations are not enabled. Allocate mixed funds to Trust and disburse separately.' USING ERRCODE='22023';
        END IF;
    END LOOP;
    IF received>999999999999.99 THEN RAISE EXCEPTION 'Receipt total exceeds the supported limit.' USING ERRCODE='22023'; END IF;
    -- allocationAmount is intentionally ignored for the final visible row: in MetroShell
    -- it is the proposed split amount only, used when the operator clicks Add allocation.
    RETURN jsonb_build_object('clientId',p_client,'clientName',client_name,'memo',coalesce(s->>'memo',''),
        'allocations',allocations,'instruments',instruments);
END;
$$;

-- Only the saved draft and exact expected snapshot are accepted. No caller-supplied
-- canonical financial payload. SECURITY DEFINER permits a narrow test-role grant.
-- Install as a dedicated trusted database owner; keep schema DDL away from app roles.
CREATE FUNCTION neolaw.pos_post_saved_draft_v1(p_key uuid,p_owner text,p_expected jsonb)
RETURNS TABLE(receipt_id bigint,receipt_number bigint,replayed boolean)
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
DECLARE d neolaw.pos_receipt_drafts%ROWTYPE; canonical jsonb; result record;
BEGIN
    IF right(current_database(),5) <> '_test' THEN
        RAISE EXCEPTION 'Development posting requires a test database.' USING ERRCODE='55000';
    END IF;
    SELECT * INTO d FROM neolaw.pos_receipt_drafts WHERE draft_key=p_key AND workstation_user=p_owner FOR UPDATE;
    IF NOT FOUND THEN RAISE EXCEPTION 'Draft not found in this recovery scope.' USING ERRCODE='22023'; END IF;
    IF d.snapshot IS DISTINCT FROM p_expected THEN RAISE EXCEPTION 'Draft changed; reload before posting.' USING ERRCODE='22023'; END IF;
    IF d.status='posted' THEN
        RETURN QUERY SELECT r.receipt_id,r.receipt_number,true FROM neolaw.pos_receipts r WHERE r.draft_key=p_key;
        RETURN;
    END IF;
    IF d.status<>'in_progress' OR d.snapshot_version<>1 THEN
        RAISE EXCEPTION 'Draft is not open or uses an unsupported snapshot version.' USING ERRCODE='22023';
    END IF;
    canonical := neolaw.pos_canonical_snapshot_v1(d.snapshot,d.client_id);
    -- This adapter is called in a dedicated transaction. Force deferred checks
    -- while executing under the trusted function owner, before returning.
    SET CONSTRAINTS ALL DEFERRED;
    SELECT * INTO STRICT result FROM neolaw.post_receipt_v1(p_key,d.snapshot,canonical);
    SET CONSTRAINTS ALL IMMEDIATE;
    RETURN QUERY SELECT result.receipt_id,result.receipt_number,result.replayed;
END;
$$;

CREATE FUNCTION neolaw.pos_receipt_status_v1(p_key uuid,p_owner text)
RETURNS TABLE(draft_status text,receipt_id bigint,receipt_number bigint)
LANGUAGE sql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
    SELECT d.status,r.receipt_id,r.receipt_number
      FROM neolaw.pos_receipt_drafts d LEFT JOIN neolaw.pos_receipts r ON r.draft_key=d.draft_key
     WHERE d.draft_key=p_key AND d.workstation_user=p_owner;
$$;

CREATE FUNCTION neolaw.pos_posting_ready_v1() RETURNS boolean
LANGUAGE sql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
    SELECT right(current_database(),5) = '_test' AND EXISTS(SELECT 1 FROM neolaw.pos_receipt_number_control WHERE singleton AND next_number IS NOT NULL AND next_number<9223372036854775807);
$$;

REVOKE ALL ON FUNCTION neolaw.pos_parse_editor_money_v1(text),
    neolaw.pos_canonical_snapshot_v1(jsonb,bigint),
    neolaw.pos_post_saved_draft_v1(uuid,text,jsonb),
    neolaw.pos_receipt_status_v1(uuid,text),neolaw.pos_posting_ready_v1() FROM PUBLIC;
COMMIT;
-- No application grants here. See README for restricted TEST-ONLY grants.
