-- Test-only, read-only receipt retrieval. Run as the trusted database owner.
BEGIN;
DO $$ BEGIN
 IF right(current_database(),5) <> '_test' THEN RAISE EXCEPTION 'Test database required'; END IF;
END $$;
CREATE FUNCTION neolaw.pos_receipt_document_v1(p_number bigint) RETURNS jsonb
LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
 SELECT jsonb_build_object('receiptNumber',r.receipt_number,'receiptDate',r.receipt_date,
 'clientName',r.client_name,'total',r.total_received,
 'allocations',(SELECT jsonb_agg(jsonb_build_object('matter',a.matter_display,'attorney',a.attorney_initials,
 'destination',a.destination,'purpose',a.purpose,'amount',a.amount) ORDER BY a.line_no)
 FROM neolaw.pos_receipt_allocations a WHERE a.receipt_id=r.receipt_id),
 'instruments',(SELECT jsonb_agg(jsonb_build_object('method',i.method,'amount',i.amount,
 'payer',i.payer_name,'thirdParty',i.is_third_party_payer,'reference',CASE WHEN i.method IN ('Check','Money Order','Cashier''s Check') THEN i.reference ELSE '' END) ORDER BY i.line_no)
 FROM neolaw.pos_payment_instruments i WHERE i.receipt_id=r.receipt_id),'testOnly',true)
 FROM neolaw.pos_receipts r WHERE r.receipt_number=p_number AND right(current_database(),5)='_test';
$$;
CREATE FUNCTION neolaw.pos_receipt_history_v1(p_query text,p_before bigint) RETURNS jsonb
LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
 SELECT coalesce(jsonb_agg(to_jsonb(q) ORDER BY q."receiptNumber" DESC),'[]'::jsonb)
 FROM (SELECT r.receipt_number AS "receiptNumber",r.receipt_date AS "receiptDate",r.client_name AS "clientName",r.total_received AS total,
 (SELECT min(a.destination) FROM neolaw.pos_receipt_allocations a WHERE a.receipt_id=r.receipt_id) AS destination
 FROM neolaw.pos_receipts r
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
REVOKE ALL ON FUNCTION neolaw.pos_receipt_document_v1(bigint),neolaw.pos_receipt_history_v1(text,bigint) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION neolaw.pos_receipt_document_v1(bigint),neolaw.pos_receipt_history_v1(text,bigint) TO neolaw_importer;
COMMIT;
