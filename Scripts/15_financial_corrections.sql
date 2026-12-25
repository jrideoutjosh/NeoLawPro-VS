-- Owner-only test migration. Receipt-stage reversals, not bank settlement.
BEGIN;
DO $$ BEGIN IF current_database() <> 'neolaw_test' THEN RAISE EXCEPTION 'neolaw_test required'; END IF; END $$;
CREATE TABLE neolaw.fin_corrections (
 correction_id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
 request_key uuid NOT NULL UNIQUE,
 receipt_id bigint NOT NULL REFERENCES neolaw.pos_receipts(receipt_id),
 kind text NOT NULL CHECK(kind IN ('void','return')),
 reason text NOT NULL CHECK(length(btrim(reason)) BETWEEN 1 AND 1000),
 effective_date date NOT NULL,
 bank_reference text NOT NULL,
 workstation_user text NOT NULL,
 actor_db_role text NOT NULL DEFAULT session_user,
 recorded_at timestamptz NOT NULL DEFAULT clock_timestamp(),
 request_payload jsonb NOT NULL,
 UNIQUE(correction_id,receipt_id)
);
CREATE TABLE neolaw.fin_correction_instruments (
 correction_id bigint NOT NULL, receipt_id bigint NOT NULL, instrument_line_no integer NOT NULL,
 PRIMARY KEY(receipt_id,instrument_line_no),
 FOREIGN KEY(correction_id,receipt_id) REFERENCES neolaw.fin_corrections(correction_id,receipt_id),
 FOREIGN KEY(receipt_id,instrument_line_no) REFERENCES neolaw.pos_payment_instruments(receipt_id,line_no)
);
CREATE TABLE neolaw.fin_correction_allocations (
 correction_id bigint NOT NULL, receipt_id bigint NOT NULL, allocation_line_no integer NOT NULL,
 amount neolaw.positive_money NOT NULL,
 PRIMARY KEY(correction_id,allocation_line_no),
 FOREIGN KEY(correction_id,receipt_id) REFERENCES neolaw.fin_corrections(correction_id,receipt_id),
 FOREIGN KEY(receipt_id,allocation_line_no) REFERENCES neolaw.pos_receipt_allocations(receipt_id,line_no)
);
DO $$ DECLARE t text; BEGIN
 FOREACH t IN ARRAY ARRAY['fin_corrections','fin_correction_instruments','fin_correction_allocations'] LOOP
 EXECUTE format('CREATE TRIGGER immutable_correction BEFORE UPDATE OR DELETE ON neolaw.%I FOR EACH ROW EXECUTE FUNCTION neolaw.reject_financial_mutation()',t);
 END LOOP;
END $$;
-- Derive compensating entries from the exact original journal accounts, never user-supplied GL codes.
CREATE VIEW neolaw.v_fin_correction_lines AS
 SELECT c.correction_id,c.receipt_id,c.effective_date,c.recorded_at,j.account_code,'C'::char(1) AS side,j.amount,j.instrument_line_no,NULL::integer AS allocation_line_no
 FROM neolaw.fin_corrections c JOIN neolaw.fin_correction_instruments i USING(correction_id,receipt_id)
 JOIN neolaw.fin_journal_lines j ON j.receipt_id=i.receipt_id AND j.instrument_line_no=i.instrument_line_no AND j.side='D'
 UNION ALL
 SELECT c.correction_id,c.receipt_id,c.effective_date,c.recorded_at,j.account_code,'D'::char(1),a.amount,NULL::integer,a.allocation_line_no
 FROM neolaw.fin_corrections c JOIN neolaw.fin_correction_allocations a USING(correction_id,receipt_id)
 JOIN neolaw.fin_journal_lines j ON j.receipt_id=a.receipt_id AND j.allocation_line_no=a.allocation_line_no AND j.side='C';
CREATE VIEW neolaw.v_fin_receipt_stage_journal AS
 SELECT 'receipt'::text AS source,j.entry_id AS event_id,j.receipt_id,r.receipt_date AS effective_date,e.posted_at AS recorded_at,j.account_code,j.side,j.amount,j.instrument_line_no,j.allocation_line_no
 FROM neolaw.fin_journal_lines j JOIN neolaw.fin_journal_entries e USING(entry_id,receipt_id) JOIN neolaw.pos_receipts r USING(receipt_id)
 UNION ALL SELECT 'correction',correction_id,receipt_id,effective_date,recorded_at,account_code,side,amount,instrument_line_no,allocation_line_no FROM neolaw.v_fin_correction_lines;
CREATE VIEW neolaw.v_pos_receipt_correction_status AS
 SELECT r.receipt_id,r.receipt_number,r.total_received,coalesce(x.reversed,0) AS reversed_amount,r.total_received-coalesce(x.reversed,0) AS remaining_amount,
 CASE WHEN x.reversed IS NULL THEN 'posted' WHEN x.has_void THEN 'voided' WHEN x.reversed=r.total_received THEN 'returned' ELSE 'partially_returned' END AS status,
 coalesce(x.has_return,false) AS bank_review_required
 FROM neolaw.pos_receipts r LEFT JOIN LATERAL (
 SELECT sum(i.amount) AS reversed,bool_or(c.kind='void') AS has_void,bool_or(c.kind='return') AS has_return
 FROM neolaw.fin_correction_instruments m JOIN neolaw.fin_corrections c USING(correction_id,receipt_id)
 JOIN neolaw.pos_payment_instruments i ON i.receipt_id=m.receipt_id AND i.line_no=m.instrument_line_no WHERE m.receipt_id=r.receipt_id
 ) x ON true;
-- Enforce complete balanced entries at transaction end, including direct owner inserts.
CREATE FUNCTION neolaw.assert_correction_v1() RETURNS trigger LANGUAGE plpgsql SET search_path=pg_catalog,pg_temp AS $$
DECLARE deb numeric; cre numeric; k text;
BEGIN
 SELECT kind INTO STRICT k FROM neolaw.fin_corrections WHERE correction_id=NEW.correction_id;
 SELECT coalesce(sum(amount) FILTER(WHERE side='D'),0),coalesce(sum(amount) FILTER(WHERE side='C'),0) INTO deb,cre FROM neolaw.v_fin_correction_lines WHERE correction_id=NEW.correction_id;
 IF deb<=0 OR deb<>cre THEN RAISE EXCEPTION 'Unbalanced correction'; END IF;
 IF EXISTS(SELECT 1 FROM neolaw.pos_receipt_allocations a JOIN neolaw.fin_correction_allocations x ON x.receipt_id=a.receipt_id AND x.allocation_line_no=a.line_no WHERE a.receipt_id=NEW.receipt_id GROUP BY a.line_no,a.amount HAVING sum(x.amount)>a.amount) THEN RAISE EXCEPTION 'Allocation over-reversed'; END IF;
 RETURN NULL;
END $$;
DO $$ DECLARE t text; BEGIN FOREACH t IN ARRAY ARRAY['fin_corrections','fin_correction_instruments','fin_correction_allocations'] LOOP
 EXECUTE format('CREATE CONSTRAINT TRIGGER correction_balanced AFTER INSERT ON neolaw.%I DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION neolaw.assert_correction_v1()',t);
END LOOP; END $$;
-- Full void only before grouping; full instrument returns (including NSF) after or before grouping.
-- Partial multi-allocation returns require an explicit allocation map, no guessed proration.
CREATE FUNCTION neolaw.post_correction_v1(p_key uuid,p_receipt bigint,p_kind text,p_instrument integer,p_date date,p_reason text,p_bank_ref text,p_owner text,p_allocations jsonb DEFAULT NULL) RETURNS jsonb
LANGUAGE plpgsql SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $$
DECLARE r neolaw.pos_receipts%ROWTYPE; c neolaw.fin_corrections%ROWTYPE; payload jsonb; amt numeric; acount integer; method_name text; alloc jsonb; total numeric; grouped boolean;
BEGIN
 IF current_database()<>'neolaw_test' THEN RAISE EXCEPTION 'neolaw_test required'; END IF;
 IF p_key IS NULL OR p_key='00000000-0000-0000-0000-000000000000' OR p_kind IS NULL OR p_kind NOT IN ('void','return') OR p_date IS NULL OR NOT isfinite(p_date) OR p_date>(clock_timestamp() AT TIME ZONE 'America/Chicago')::date OR coalesce(length(btrim(p_reason)),0) NOT BETWEEN 1 AND 1000 OR coalesce(length(btrim(p_owner)),0) NOT BETWEEN 1 AND 300 OR length(coalesce(p_bank_ref,''))>200 THEN RAISE EXCEPTION 'Invalid correction request'; END IF;
 IF (p_kind='void' AND (p_instrument IS NOT NULL OR p_allocations IS NOT NULL)) OR (p_kind='return' AND (p_instrument IS NULL OR coalesce(length(btrim(p_bank_ref)),0)=0)) THEN RAISE EXCEPTION 'Invalid void or return arguments'; END IF;
 payload:=jsonb_build_object('receipt',p_receipt,'kind',p_kind,'instrument',p_instrument,'date',p_date,'reason',btrim(p_reason),'bankReference',coalesce(btrim(p_bank_ref),''),'owner',btrim(p_owner),'allocations',p_allocations);
 -- Same lock as deposit finalization; prevents grouping a reversed instrument concurrently.
 PERFORM pg_advisory_xact_lock(17421963,9021);
 SELECT * INTO c FROM neolaw.fin_corrections WHERE request_key=p_key;
 IF FOUND THEN
 IF c.request_payload IS DISTINCT FROM payload THEN RAISE EXCEPTION 'Request key reused with changed payload'; END IF;
 RETURN jsonb_build_object('correctionId',c.correction_id,'replayed',true,'testOnly',true);
 END IF;
 SELECT * INTO STRICT r FROM neolaw.pos_receipts WHERE receipt_id=p_receipt FOR UPDATE;
 IF p_date<r.receipt_date THEN RAISE EXCEPTION 'Correction predates receipt'; END IF;
 PERFORM neolaw.assert_receipt_consistent(p_receipt);
 IF EXISTS(SELECT 1 FROM neolaw.fin_correction_instruments m WHERE m.receipt_id=p_receipt AND (p_kind='void' OR m.instrument_line_no=p_instrument)) THEN RAISE EXCEPTION 'Instrument already reversed; full void after return not permitted'; END IF;
 SELECT EXISTS(SELECT 1 FROM neolaw.pos_deposit_group_items m WHERE m.receipt_id=p_receipt AND (p_kind='void' OR m.instrument_line_no=p_instrument)) INTO grouped;
 IF p_kind='void' THEN
 IF grouped THEN RAISE EXCEPTION 'Grouped receipt requires deposit correction review'; END IF;
 amt:=r.total_received;
 SELECT jsonb_object_agg(line_no::text,amount) INTO alloc FROM neolaw.pos_receipt_allocations WHERE receipt_id=p_receipt;
 ELSE
 SELECT amount,method INTO STRICT amt,method_name FROM neolaw.pos_payment_instruments WHERE receipt_id=p_receipt AND line_no=p_instrument;
 IF method_name='Cash' THEN RAISE EXCEPTION 'Cash cannot be a returned bank instrument'; END IF;
 SELECT count(*) INTO acount FROM neolaw.pos_receipt_allocations WHERE receipt_id=p_receipt;
 IF p_allocations IS NULL AND acount=1 THEN SELECT jsonb_build_object(line_no::text,amt) INTO alloc FROM neolaw.pos_receipt_allocations WHERE receipt_id=p_receipt;
 ELSE alloc:=p_allocations; END IF;
 END IF;
 IF jsonb_typeof(alloc) IS DISTINCT FROM 'object' OR alloc='{}'::jsonb THEN RAISE EXCEPTION 'Explicit allocation map required'; END IF;
 IF EXISTS(SELECT 1 FROM jsonb_each(alloc) e WHERE e.key !~ '^[1-9][0-9]*$' OR jsonb_typeof(e.value)<>'number') THEN RAISE EXCEPTION 'Invalid allocation map'; END IF;
 SELECT sum(e.value::text::numeric::neolaw.positive_money) INTO total FROM jsonb_each(alloc) e;
 IF total IS DISTINCT FROM amt THEN RAISE EXCEPTION 'Allocation total must match reversal'; END IF;
 IF EXISTS(SELECT 1 FROM jsonb_each(alloc) e LEFT JOIN neolaw.pos_receipt_allocations a ON a.receipt_id=p_receipt AND a.line_no=e.key::integer WHERE a.line_no IS NULL OR e.value::text::numeric>a.amount-coalesce((SELECT sum(x.amount) FROM neolaw.fin_correction_allocations x WHERE x.receipt_id=a.receipt_id AND x.allocation_line_no=a.line_no),0)) THEN RAISE EXCEPTION 'Allocation missing or exceeds remaining amount'; END IF;
 INSERT INTO neolaw.fin_corrections(request_key,receipt_id,kind,reason,effective_date,bank_reference,workstation_user,request_payload) VALUES(p_key,p_receipt,p_kind,btrim(p_reason),p_date,coalesce(btrim(p_bank_ref),''),btrim(p_owner),payload) RETURNING * INTO c;
 INSERT INTO neolaw.fin_correction_instruments SELECT c.correction_id,p_receipt,i.line_no FROM neolaw.pos_payment_instruments i WHERE i.receipt_id=p_receipt AND (p_kind='void' OR i.line_no=p_instrument);
 INSERT INTO neolaw.fin_correction_allocations SELECT c.correction_id,p_receipt,e.key::integer,e.value::text::numeric FROM jsonb_each(alloc) e;
 RETURN jsonb_build_object('correctionId',c.correction_id,'replayed',false,'amount',amt,'bankReviewRequired',p_kind='return','originalDepositRetained',grouped,'testOnly',true);
END $$;
CREATE OR REPLACE FUNCTION neolaw.pos_deposit_pending_v1(p_fund text,p_after_receipt bigint,p_after_line integer) RETURNS jsonb

LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$

 SELECT jsonb_build_object('testOnly',true,'items',coalesce(jsonb_agg(to_jsonb(q) ORDER BY q."receiptId",q."lineNo"),'[]'::jsonb))

 FROM (SELECT v.receipt_id AS "receiptId",v.line_no AS "lineNo",v.receipt_number AS "receiptNumber",

 v.receipt_date AS "receiptDate",v.client_name AS "clientName",v.method,v.amount,v.reference,

 v.payer_name AS payer,v.is_third_party_payer AS "thirdParty",v.attorneys,v.fund

 FROM neolaw.v_pos_physical_deposit_instruments v

 WHERE right(current_database(),5)='_test' AND v.fund=p_fund

 AND (v.receipt_id,v.line_no)>(coalesce(p_after_receipt,0),coalesce(p_after_line,0))

 AND NOT EXISTS(SELECT 1 FROM neolaw.pos_deposit_group_items m WHERE m.receipt_id=v.receipt_id AND m.instrument_line_no=v.line_no)
 AND NOT EXISTS(SELECT 1 FROM neolaw.fin_correction_instruments x WHERE x.receipt_id=v.receipt_id AND x.instrument_line_no=v.line_no)

 ORDER BY v.receipt_id,v.line_no LIMIT 200) q;

$$;
CREATE OR REPLACE FUNCTION neolaw.pos_finalize_deposit_v1(p_key uuid,p_fund text,p_date date,p_reference text,p_owner text,p_selection jsonb) RETURNS jsonb

LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$

DECLARE canon jsonb; n integer; valid_count bigint; g neolaw.pos_deposit_groups%ROWTYPE; ref text:=btrim(coalesce(p_reference,''));

BEGIN

 IF right(current_database(),5)<>'_test' THEN RAISE EXCEPTION 'Test database required' USING ERRCODE='55000'; END IF;

 IF p_key IS NULL OR p_key='00000000-0000-0000-0000-000000000000'::uuid OR p_fund IS NULL OR p_fund NOT IN ('Trust','Operating')

 OR p_date IS NULL OR NOT isfinite(p_date) OR length(ref)>200 OR p_owner IS NULL OR length(btrim(p_owner)) NOT BETWEEN 1 AND 300

 OR p_selection IS NULL OR jsonb_typeof(p_selection)<>'array' THEN RAISE EXCEPTION 'Invalid deposit request.' USING ERRCODE='22023'; END IF;

 n:=jsonb_array_length(p_selection);

 IF n NOT BETWEEN 1 AND 200 THEN RAISE EXCEPTION 'Select between 1 and 200 instruments.' USING ERRCODE='22023'; END IF;

 IF EXISTS(SELECT 1 FROM jsonb_array_elements(p_selection) AS e(value)

 WHERE jsonb_typeof(e.value)<>'object' OR jsonb_typeof(e.value->'receiptId') IS DISTINCT FROM 'number'

 OR jsonb_typeof(e.value->'lineNo') IS DISTINCT FROM 'number'

 OR (e.value->>'receiptId') !~ '^[1-9][0-9]*$' OR (e.value->>'lineNo') !~ '^[1-9][0-9]*$') THEN

 RAISE EXCEPTION 'Invalid instrument identifier.' USING ERRCODE='22023'; END IF;

 SELECT jsonb_agg(jsonb_build_object('receiptId',x.r,'lineNo',x.l) ORDER BY x.r,x.l),count(*)

 INTO canon,valid_count FROM (SELECT DISTINCT (e.value->>'receiptId')::bigint r,(e.value->>'lineNo')::integer l FROM jsonb_array_elements(p_selection) e(value)) x;

 IF valid_count<>n THEN RAISE EXCEPTION 'Duplicate instrument in selection.' USING ERRCODE='22023'; END IF;

 -- Low-volume preparation operations serialize; unique membership is the final defense.

 PERFORM pg_advisory_xact_lock(17421963,9021);

 SELECT * INTO g FROM neolaw.pos_deposit_groups WHERE request_key=p_key;

 IF FOUND THEN

  IF g.fund<>p_fund OR g.deposit_date<>p_date OR g.reference<>ref OR g.workstation_user<>btrim(p_owner) OR g.selection<>canon THEN

   RAISE EXCEPTION 'Request key already used for different deposit.' USING ERRCODE='55000'; END IF;

  RETURN jsonb_build_object('groupId',g.group_id,'requestKey',p_key,'status','prepared','replayed',true,'testOnly',true);

 END IF;

 SELECT count(*) INTO valid_count FROM jsonb_array_elements(canon) e(value)

 JOIN neolaw.v_pos_physical_deposit_instruments v ON v.receipt_id=(e.value->>'receiptId')::bigint AND v.line_no=(e.value->>'lineNo')::integer

 WHERE v.fund=p_fund AND v.receipt_date<=p_date

 AND NOT EXISTS(SELECT 1 FROM neolaw.pos_deposit_group_items m WHERE m.receipt_id=v.receipt_id AND m.instrument_line_no=v.line_no)
 AND NOT EXISTS(SELECT 1 FROM neolaw.fin_correction_instruments x WHERE x.receipt_id=v.receipt_id AND x.instrument_line_no=v.line_no);

 IF valid_count<>n THEN RAISE EXCEPTION 'One or more instruments unavailable, already grouped, wrong fund, nonphysical, or later than deposit date.' USING ERRCODE='55000'; END IF;

 INSERT INTO neolaw.pos_deposit_groups(request_key,fund,deposit_date,reference,workstation_user,prepared_by_db_role,selection)

 VALUES(p_key,p_fund,p_date,ref,btrim(p_owner),session_user,canon) RETURNING * INTO g;

 INSERT INTO neolaw.pos_deposit_group_items(group_id,receipt_id,instrument_line_no)

 SELECT g.group_id,(e.value->>'receiptId')::bigint,(e.value->>'lineNo')::integer FROM jsonb_array_elements(canon) e(value);

 RETURN jsonb_build_object('groupId',g.group_id,'requestKey',p_key,'status','prepared','replayed',false,'testOnly',true);

END $$;
REVOKE ALL ON neolaw.fin_corrections,neolaw.fin_correction_instruments,neolaw.fin_correction_allocations,neolaw.v_fin_correction_lines,neolaw.v_fin_receipt_stage_journal,neolaw.v_pos_receipt_correction_status FROM PUBLIC,neolaw_importer;
REVOKE ALL ON FUNCTION neolaw.post_correction_v1(uuid,bigint,text,integer,date,text,text,text,jsonb),neolaw.assert_correction_v1() FROM PUBLIC,neolaw_importer;
COMMIT;
