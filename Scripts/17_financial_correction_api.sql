-- Test only. Install after 15/16 as the trusted database owner.
BEGIN;
DO $$ BEGIN IF current_database()<>'neolaw_test' THEN RAISE EXCEPTION 'neolaw_test required'; END IF; END $$;
CREATE FUNCTION neolaw.pos_correction_detail_v1(p_number bigint) RETURNS jsonb
LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
 SELECT jsonb_build_object('receiptId',r.receipt_id,'receiptNumber',r.receipt_number,'receiptDate',r.receipt_date,
 'clientName',r.client_name,'total',s.total_received,'reversedAmount',s.reversed_amount,'remainingAmount',s.remaining_amount,
 'status',s.status,'bankReviewRequired',s.bank_review_required,'testOnly',true,
 'instruments',coalesce((SELECT jsonb_agg(jsonb_build_object('lineNo',i.line_no,'method',i.method,'amount',i.amount,
 'reference',CASE WHEN i.method IN ('Check','Money Order','Cashier''s Check') THEN i.reference ELSE '' END,
 'grouped',EXISTS(SELECT 1 FROM neolaw.pos_deposit_group_items g WHERE g.receipt_id=i.receipt_id AND g.instrument_line_no=i.line_no),
 'reversed',EXISTS(SELECT 1 FROM neolaw.fin_correction_instruments x WHERE x.receipt_id=i.receipt_id AND x.instrument_line_no=i.line_no)) ORDER BY i.line_no)
 FROM neolaw.pos_payment_instruments i WHERE i.receipt_id=r.receipt_id),'[]'::jsonb),
 'allocations',coalesce((SELECT jsonb_agg(jsonb_build_object('lineNo',a.line_no,'matter',a.matter_display,'attorney',a.attorney_initials,'destination',a.destination,'amount',a.amount,
 'remaining',a.amount-coalesce((SELECT sum(x.amount) FROM neolaw.fin_correction_allocations x WHERE x.receipt_id=a.receipt_id AND x.allocation_line_no=a.line_no),0)) ORDER BY a.line_no)
 FROM neolaw.pos_receipt_allocations a WHERE a.receipt_id=r.receipt_id),'[]'::jsonb),
 'events',coalesce((SELECT jsonb_agg(jsonb_build_object('correctionId',c.correction_id,'requestKey',c.request_key,'kind',c.kind,'effectiveDate',c.effective_date,
 'reason',c.reason,'bankReference',c.bank_reference,'recordedAt',c.recorded_at,'workstationUser',c.workstation_user,
 'amount',(SELECT sum(i.amount) FROM neolaw.fin_correction_instruments x JOIN neolaw.pos_payment_instruments i ON i.receipt_id=x.receipt_id AND i.line_no=x.instrument_line_no WHERE x.correction_id=c.correction_id),
 'instrumentLines',(SELECT jsonb_agg(x.instrument_line_no ORDER BY x.instrument_line_no) FROM neolaw.fin_correction_instruments x WHERE x.correction_id=c.correction_id),
 'allocationBreakdown',(SELECT jsonb_object_agg(x.allocation_line_no::text,x.amount) FROM neolaw.fin_correction_allocations x WHERE x.correction_id=c.correction_id)) ORDER BY c.correction_id)
 FROM neolaw.fin_corrections c WHERE c.receipt_id=r.receipt_id),'[]'::jsonb))
 FROM neolaw.pos_receipts r JOIN neolaw.v_pos_receipt_correction_status s USING(receipt_id) WHERE r.receipt_number=p_number AND current_database()='neolaw_test';
$$;
CREATE FUNCTION neolaw.pos_deposit_correction_review_v1(p_group bigint) RETURNS jsonb
LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
 SELECT jsonb_build_object('groupId',g.group_id,'requestKey',g.request_key,'testOnly',true,'returns',coalesce((
 SELECT jsonb_agg(jsonb_build_object('receiptNumber',r.receipt_number,'lineNo',m.instrument_line_no,'amount',i.amount,'correctionId',c.correction_id,'effectiveDate',c.effective_date,'reason',c.reason) ORDER BY r.receipt_number,m.instrument_line_no)
 FROM neolaw.pos_deposit_group_items m JOIN neolaw.fin_correction_instruments x ON x.receipt_id=m.receipt_id AND x.instrument_line_no=m.instrument_line_no
 JOIN neolaw.fin_corrections c ON c.correction_id=x.correction_id AND c.receipt_id=x.receipt_id
 JOIN neolaw.pos_receipts r ON r.receipt_id=m.receipt_id JOIN neolaw.pos_payment_instruments i ON i.receipt_id=m.receipt_id AND i.line_no=m.instrument_line_no
 WHERE m.group_id=g.group_id),'[]'::jsonb))
 FROM neolaw.pos_deposit_groups g WHERE g.group_id=p_group AND current_database()='neolaw_test';
$$;
-- A dedicated restricted wrapper, rather than granting the application table access.
-- Serialize under the existing deposit lock; exact UUID/payload replay is handled by v1.
CREATE FUNCTION neolaw.pos_submit_correction_test_v1(p_key uuid,p_number bigint,p_receipt bigint,p_kind text,p_instrument integer,p_date date,p_reason text,p_bank_ref text,p_owner text,p_allocations jsonb) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
DECLARE result jsonb;
BEGIN
 IF current_database()<>'neolaw_test' THEN RAISE EXCEPTION 'neolaw_test required'; END IF;
 IF NOT EXISTS(SELECT 1 FROM neolaw.pos_receipts WHERE receipt_id=p_receipt AND receipt_number=p_number) THEN RAISE EXCEPTION 'Receipt identity mismatch'; END IF;
 SET CONSTRAINTS ALL DEFERRED;
 result:=neolaw.post_correction_v1(p_key,p_receipt,p_kind,p_instrument,p_date,p_reason,p_bank_ref,p_owner,p_allocations);
 -- Force deferred checks while still running as the trusted function owner.
 -- This function is called in its own API transaction.
 SET CONSTRAINTS ALL IMMEDIATE;
 SET CONSTRAINTS ALL DEFERRED;
 RETURN result||jsonb_build_object('requestKey',p_key,'receiptId',p_receipt,'receiptNumber',p_number);
END $$;
REVOKE ALL ON FUNCTION neolaw.pos_correction_detail_v1(bigint),neolaw.pos_deposit_correction_review_v1(bigint),neolaw.pos_submit_correction_test_v1(uuid,bigint,bigint,text,integer,date,text,text,text,jsonb) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION neolaw.pos_correction_detail_v1(bigint),neolaw.pos_deposit_correction_review_v1(bigint) TO neolaw_importer;
REVOKE ALL ON FUNCTION neolaw.pos_submit_correction_test_v1(uuid,bigint,bigint,text,integer,date,text,text,text,jsonb) FROM neolaw_importer;

CREATE OR REPLACE FUNCTION neolaw.pos_receipt_history_v1(p_query text,p_before bigint) RETURNS jsonb
LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
 SELECT coalesce(jsonb_agg(to_jsonb(q) ORDER BY q."receiptNumber" DESC),'[]'::jsonb)
 FROM (SELECT r.receipt_number AS "receiptNumber",r.receipt_date AS "receiptDate",r.client_name AS "clientName",r.total_received AS total,
 s.reversed_amount AS "reversedAmount",s.remaining_amount AS "remainingAmount",s.status AS status,
 (SELECT min(a.destination) FROM neolaw.pos_receipt_allocations a WHERE a.receipt_id=r.receipt_id) AS destination
 FROM neolaw.pos_receipts r JOIN neolaw.v_pos_receipt_correction_status s USING(receipt_id)
 WHERE right(current_database(),5)='_test' AND (p_before IS NULL OR r.receipt_number<p_before)
 AND length(coalesce(p_query,''))<=200 AND (
 coalesce(btrim(p_query),'')='' OR
 strpos(lower(r.client_name),lower(btrim(p_query)))>0 OR
 r.receipt_number::text=btrim(p_query) OR lpad(r.receipt_number::text,greatest(6,length(r.receipt_number::text)),'0')=btrim(p_query) OR
 r.receipt_date::text=btrim(p_query) OR
 EXISTS(SELECT 1 FROM neolaw.pos_receipt_allocations a WHERE a.receipt_id=r.receipt_id AND
 (strpos(lower(a.matter_display),lower(btrim(p_query)))>0 OR lower(a.attorney_initials)=lower(btrim(p_query)) OR lower(a.destination)=lower(btrim(p_query)))) OR
 EXISTS(SELECT 1 FROM neolaw.pos_payment_instruments i WHERE i.receipt_id=r.receipt_id AND
 (strpos(lower(i.method),lower(btrim(p_query)))>0 OR strpos(lower(i.payer_name),lower(btrim(p_query)))>0)))
 ORDER BY r.receipt_number DESC LIMIT 100) q;
$$;

COMMIT;
