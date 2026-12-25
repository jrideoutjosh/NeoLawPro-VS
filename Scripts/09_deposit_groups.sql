-- NeoLaw Deposit Builder v1: test-only physical deposit preparation.
-- Run as trusted database owner. No bank settlement or journal posting occurs.
BEGIN;
DO $$ BEGIN
 IF right(current_database(),5) <> '_test' THEN RAISE EXCEPTION 'Test database required'; END IF;
END $$;
CREATE TABLE neolaw.pos_deposit_groups (
 group_id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
 request_key uuid NOT NULL UNIQUE CHECK (request_key <> '00000000-0000-0000-0000-000000000000'::uuid),
 fund text NOT NULL CHECK (fund IN ('Trust','Operating')),
 deposit_date date NOT NULL CHECK (isfinite(deposit_date)),
 reference text NOT NULL DEFAULT '' CHECK (length(reference)<=200),
 prepared_at timestamptz NOT NULL DEFAULT clock_timestamp(),
 workstation_user text NOT NULL CHECK (length(btrim(workstation_user)) BETWEEN 1 AND 300),
 prepared_by_db_role text NOT NULL,
 selection jsonb NOT NULL CHECK (jsonb_typeof(selection)='array' AND jsonb_array_length(selection) BETWEEN 1 AND 200)
);
CREATE TABLE neolaw.pos_deposit_group_items (
 group_id bigint NOT NULL REFERENCES neolaw.pos_deposit_groups(group_id),
 receipt_id bigint NOT NULL,
 instrument_line_no integer NOT NULL,
 PRIMARY KEY(receipt_id,instrument_line_no),
 FOREIGN KEY(receipt_id,instrument_line_no) REFERENCES neolaw.pos_payment_instruments(receipt_id,line_no)
);
CREATE INDEX ix_pos_deposit_items_group ON neolaw.pos_deposit_group_items(group_id);
CREATE TRIGGER immutable_deposit_group BEFORE UPDATE OR DELETE ON neolaw.pos_deposit_groups
 FOR EACH ROW EXECUTE FUNCTION neolaw.reject_financial_mutation();
CREATE TRIGGER immutable_deposit_item BEFORE UPDATE OR DELETE ON neolaw.pos_deposit_group_items
 FOR EACH ROW EXECUTE FUNCTION neolaw.reject_financial_mutation();
-- All eligible physical instruments, including previously grouped ones.
-- Use immutable receipt-stage journal debit to identify the fund, never the current Clio record.
CREATE VIEW neolaw.v_pos_physical_deposit_instruments AS
 SELECT i.receipt_id,i.line_no,r.receipt_number,r.receipt_date,r.client_name,
 i.method,i.amount,i.reference,i.payer_name,i.is_third_party_payer,f.fund,
 (SELECT string_agg(DISTINCT a.attorney_initials,', ' ORDER BY a.attorney_initials)
  FROM neolaw.pos_receipt_allocations a WHERE a.receipt_id=r.receipt_id) AS attorneys
 FROM neolaw.pos_payment_instruments i
 JOIN neolaw.pos_receipts r ON r.receipt_id=i.receipt_id
 JOIN neolaw.pos_receipt_drafts d ON d.draft_key=r.draft_key AND d.status='posted'
 JOIN neolaw.fin_journal_lines j ON j.receipt_id=i.receipt_id AND j.instrument_line_no=i.line_no AND j.side='D'
 JOIN neolaw.fin_accounts f ON f.account_code=j.account_code
 WHERE i.method IN ('Cash','Check','Money Order','Cashier''s Check')
 AND j.amount=i.amount AND j.account_code IN ('TR_CASH_PENDING','TR_CHECK_PENDING','OP_CASH_PENDING','OP_CHECK_PENDING')
 AND j.account_code=neolaw.receipt_debit_account(f.fund,i.method);
-- Private helper: assert the immutable header and membership are consistent at commit.
CREATE FUNCTION neolaw.assert_deposit_group_v1() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
DECLARE g neolaw.pos_deposit_groups%ROWTYPE; actual jsonb; bad_count bigint;
BEGIN
 SELECT * INTO STRICT g FROM neolaw.pos_deposit_groups WHERE group_id=NEW.group_id;
 SELECT coalesce(jsonb_agg(jsonb_build_object('receiptId',m.receipt_id,'lineNo',m.instrument_line_no)
 ORDER BY m.receipt_id,m.instrument_line_no),'[]'::jsonb),
 count(*) FILTER (WHERE v.receipt_id IS NULL OR v.fund<>g.fund OR v.receipt_date>g.deposit_date)
 INTO actual,bad_count
 FROM neolaw.pos_deposit_group_items m LEFT JOIN neolaw.v_pos_physical_deposit_instruments v
 ON v.receipt_id=m.receipt_id AND v.line_no=m.instrument_line_no WHERE m.group_id=g.group_id;
 IF actual<>g.selection OR bad_count<>0 THEN RAISE EXCEPTION 'Deposit membership inconsistent.' USING ERRCODE='23514'; END IF;
 RETURN NULL;
END $$;
CREATE CONSTRAINT TRIGGER check_deposit_group AFTER INSERT ON neolaw.pos_deposit_groups
 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION neolaw.assert_deposit_group_v1();
CREATE CONSTRAINT TRIGGER check_deposit_items AFTER INSERT ON neolaw.pos_deposit_group_items
 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION neolaw.assert_deposit_group_v1();
-- Cursor order is stable even when several instruments share a receipt.
CREATE FUNCTION neolaw.pos_deposit_pending_v1(p_fund text,p_after_receipt bigint,p_after_line integer) RETURNS jsonb
LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
 SELECT jsonb_build_object('testOnly',true,'items',coalesce(jsonb_agg(to_jsonb(q) ORDER BY q."receiptId",q."lineNo"),'[]'::jsonb))
 FROM (SELECT v.receipt_id AS "receiptId",v.line_no AS "lineNo",v.receipt_number AS "receiptNumber",
 v.receipt_date AS "receiptDate",v.client_name AS "clientName",v.method,v.amount,v.reference,
 v.payer_name AS payer,v.is_third_party_payer AS "thirdParty",v.attorneys,v.fund
 FROM neolaw.v_pos_physical_deposit_instruments v
 WHERE right(current_database(),5)='_test' AND v.fund=p_fund
 AND (v.receipt_id,v.line_no)>(coalesce(p_after_receipt,0),coalesce(p_after_line,0))
 AND NOT EXISTS(SELECT 1 FROM neolaw.pos_deposit_group_items m WHERE m.receipt_id=v.receipt_id AND m.instrument_line_no=v.line_no)
 ORDER BY v.receipt_id,v.line_no LIMIT 200) q;
$$;
CREATE FUNCTION neolaw.pos_deposit_document_v1(p_group bigint) RETURNS jsonb
LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
 SELECT jsonb_build_object('groupId',g.group_id,'requestKey',g.request_key,'fund',g.fund,
 'depositDate',g.deposit_date,'preparedAt',g.prepared_at,'reference',g.reference,'workstationUser',g.workstation_user,
 'status','prepared','testOnly',true,'instrumentCount',count(*),'receiptCount',count(DISTINCT v.receipt_id),
 'cashTotal',coalesce(sum(v.amount) FILTER(WHERE v.method='Cash'),0),
 'checkTotal',coalesce(sum(v.amount) FILTER(WHERE v.method<>'Cash'),0),'total',sum(v.amount),
 'items',jsonb_agg(jsonb_build_object('receiptId',v.receipt_id,'lineNo',v.line_no,'receiptNumber',v.receipt_number,
 'receiptDate',v.receipt_date,'clientName',v.client_name,'attorneys',v.attorneys,'method',v.method,
 'amount',v.amount,'reference',v.reference,'payer',v.payer_name,'thirdParty',v.is_third_party_payer) ORDER BY v.receipt_number,v.line_no))
 FROM neolaw.pos_deposit_groups g JOIN neolaw.pos_deposit_group_items m ON m.group_id=g.group_id
 JOIN neolaw.v_pos_physical_deposit_instruments v ON v.receipt_id=m.receipt_id AND v.line_no=m.instrument_line_no
 WHERE g.group_id=p_group AND right(current_database(),5)='_test' GROUP BY g.group_id;
$$;
CREATE FUNCTION neolaw.pos_deposit_by_key_v1(p_key uuid) RETURNS jsonb
LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
 SELECT neolaw.pos_deposit_document_v1(g.group_id) FROM neolaw.pos_deposit_groups g WHERE g.request_key=p_key AND right(current_database(),5)='_test';
$$;
CREATE FUNCTION neolaw.pos_deposit_history_v1(p_before bigint) RETURNS jsonb
LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
 SELECT jsonb_build_object('testOnly',true,'items',coalesce(jsonb_agg(to_jsonb(q) ORDER BY q."groupId" DESC),'[]'::jsonb))
 FROM (SELECT g.group_id AS "groupId",g.deposit_date AS "depositDate",g.fund,g.reference,
 count(*) AS "instrumentCount",sum(v.amount) AS total
 FROM neolaw.pos_deposit_groups g JOIN neolaw.pos_deposit_group_items m ON m.group_id=g.group_id
 JOIN neolaw.v_pos_physical_deposit_instruments v ON v.receipt_id=m.receipt_id AND v.line_no=m.instrument_line_no
 WHERE right(current_database(),5)='_test' AND (p_before IS NULL OR g.group_id<p_before)
 GROUP BY g.group_id ORDER BY g.group_id DESC LIMIT 100) q;
$$;
CREATE FUNCTION neolaw.pos_finalize_deposit_v1(p_key uuid,p_fund text,p_date date,p_reference text,p_owner text,p_selection jsonb) RETURNS jsonb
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
 AND NOT EXISTS(SELECT 1 FROM neolaw.pos_deposit_group_items m WHERE m.receipt_id=v.receipt_id AND m.instrument_line_no=v.line_no);
 IF valid_count<>n THEN RAISE EXCEPTION 'One or more instruments unavailable, already grouped, wrong fund, nonphysical, or later than deposit date.' USING ERRCODE='55000'; END IF;
 INSERT INTO neolaw.pos_deposit_groups(request_key,fund,deposit_date,reference,workstation_user,prepared_by_db_role,selection)
 VALUES(p_key,p_fund,p_date,ref,btrim(p_owner),session_user,canon) RETURNING * INTO g;
 INSERT INTO neolaw.pos_deposit_group_items(group_id,receipt_id,instrument_line_no)
 SELECT g.group_id,(e.value->>'receiptId')::bigint,(e.value->>'lineNo')::integer FROM jsonb_array_elements(canon) e(value);
 RETURN jsonb_build_object('groupId',g.group_id,'requestKey',p_key,'status','prepared','replayed',false,'testOnly',true);
END $$;
REVOKE ALL ON neolaw.pos_deposit_groups,neolaw.pos_deposit_group_items,neolaw.v_pos_physical_deposit_instruments FROM PUBLIC,neolaw_importer;
REVOKE ALL ON FUNCTION neolaw.assert_deposit_group_v1(),neolaw.pos_deposit_pending_v1(text,bigint,integer),neolaw.pos_deposit_document_v1(bigint),neolaw.pos_deposit_by_key_v1(uuid),neolaw.pos_deposit_history_v1(bigint),neolaw.pos_finalize_deposit_v1(uuid,text,date,text,text,jsonb) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION neolaw.pos_deposit_pending_v1(text,bigint,integer),neolaw.pos_deposit_document_v1(bigint),neolaw.pos_deposit_by_key_v1(uuid),neolaw.pos_deposit_history_v1(bigint),neolaw.pos_finalize_deposit_v1(uuid,text,date,text,text,jsonb) TO neolaw_importer;
COMMIT;
