BEGIN;
DO $$ BEGIN IF right(current_database(),5)<>'_test' THEN RAISE EXCEPTION 'Test database required'; END IF; END $$;
CREATE TABLE neolaw.pos_deposit_cash_counts (
 group_id bigint PRIMARY KEY REFERENCES neolaw.pos_deposit_groups(group_id),
 currency numeric NOT NULL CHECK(currency>=0 AND currency=trunc(currency)),
 coins numeric NOT NULL CHECK(coins>=0 AND coins=trunc(coins,2)),
 verified_at timestamptz NOT NULL DEFAULT clock_timestamp(),
 workstation_user text NOT NULL CHECK(length(btrim(workstation_user)) BETWEEN 1 AND 300),
 verified_by_db_role text NOT NULL
);
CREATE TABLE neolaw.pos_deposit_ack_documents (
 document_id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
 group_id bigint NOT NULL REFERENCES neolaw.pos_deposit_groups(group_id),
 filename text NOT NULL CHECK(length(filename) BETWEEN 1 AND 255),
 media_type text NOT NULL CHECK(media_type IN ('application/pdf','image/png','image/jpeg')),
 content bytea NOT NULL CHECK(octet_length(content) BETWEEN 1 AND 10485760),
 sha256 text GENERATED ALWAYS AS (encode(sha256(content),'hex')) STORED,
 uploaded_at timestamptz NOT NULL DEFAULT clock_timestamp(),
 workstation_user text NOT NULL CHECK(length(btrim(workstation_user)) BETWEEN 1 AND 300),
 uploaded_by_db_role text NOT NULL,
 UNIQUE(group_id,sha256)
);
CREATE TRIGGER immutable_cash_count BEFORE UPDATE OR DELETE ON neolaw.pos_deposit_cash_counts FOR EACH ROW EXECUTE FUNCTION neolaw.reject_financial_mutation();
CREATE TRIGGER immutable_ack_document BEFORE UPDATE OR DELETE ON neolaw.pos_deposit_ack_documents FOR EACH ROW EXECUTE FUNCTION neolaw.reject_financial_mutation();
CREATE FUNCTION neolaw.pos_deposit_evidence_v1(p_group bigint) RETURNS jsonb
LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
 SELECT jsonb_build_object('groupId',g.group_id,'requestKey',g.request_key,'testOnly',true,
 'cashCount',(SELECT jsonb_build_object('currency',c.currency,'coins',c.coins,'verifiedAt',c.verified_at,'workstationUser',c.workstation_user) FROM neolaw.pos_deposit_cash_counts c WHERE c.group_id=g.group_id),
 'documents',coalesce((SELECT jsonb_agg(jsonb_build_object('documentId',d.document_id,'filename',d.filename,'mediaType',d.media_type,'size',octet_length(d.content),'sha256',d.sha256,'uploadedAt',d.uploaded_at,'workstationUser',d.workstation_user) ORDER BY d.document_id) FROM neolaw.pos_deposit_ack_documents d WHERE d.group_id=g.group_id),'[]'::jsonb))
 FROM neolaw.pos_deposit_groups g WHERE g.group_id=p_group AND right(current_database(),5)='_test';
$$;
CREATE FUNCTION neolaw.pos_verify_deposit_cash_v1(p_group bigint,p_key uuid,p_currency numeric,p_coins numeric,p_owner text) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
DECLARE expected numeric; old_count neolaw.pos_deposit_cash_counts%ROWTYPE;
BEGIN
 IF right(current_database(),5)<>'_test' THEN RAISE EXCEPTION 'Test database required' USING ERRCODE='55000'; END IF;
 IF p_currency IS NULL OR p_coins IS NULL OR p_currency<0 OR p_coins<0 OR p_currency<>trunc(p_currency) OR p_coins<>trunc(p_coins,2) OR p_currency>999999999999999 OR p_coins>999999999999999 OR p_owner IS NULL OR length(btrim(p_owner)) NOT BETWEEN 1 AND 300 THEN RAISE EXCEPTION 'Invalid cash count' USING ERRCODE='22023'; END IF;
 PERFORM 1 FROM neolaw.pos_deposit_groups WHERE group_id=p_group AND request_key=p_key FOR UPDATE;
 IF NOT FOUND THEN RAISE EXCEPTION 'Deposit identity mismatch' USING ERRCODE='55000'; END IF;
 SELECT coalesce(sum(v.amount) FILTER(WHERE v.method='Cash'),0) INTO expected FROM neolaw.pos_deposit_group_items m JOIN neolaw.v_pos_physical_deposit_instruments v ON v.receipt_id=m.receipt_id AND v.line_no=m.instrument_line_no WHERE m.group_id=p_group;
 IF p_currency+p_coins<>expected THEN RAISE EXCEPTION 'Cash total mismatch' USING ERRCODE='22023'; END IF;
 SELECT * INTO old_count FROM neolaw.pos_deposit_cash_counts WHERE group_id=p_group;
 IF FOUND THEN
  IF old_count.currency<>p_currency OR old_count.coins<>p_coins THEN RAISE EXCEPTION 'Cash count already recorded; correction required' USING ERRCODE='55000'; END IF;
 ELSE
  INSERT INTO neolaw.pos_deposit_cash_counts(group_id,currency,coins,workstation_user,verified_by_db_role) VALUES(p_group,p_currency,p_coins,btrim(p_owner),session_user);
 END IF;
 RETURN neolaw.pos_deposit_evidence_v1(p_group);
END $$;
CREATE FUNCTION neolaw.pos_attach_deposit_ack_v1(p_group bigint,p_key uuid,p_filename text,p_media text,p_content bytea,p_owner text) RETURNS jsonb
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
BEGIN
 IF right(current_database(),5)<>'_test' THEN RAISE EXCEPTION 'Test database required' USING ERRCODE='55000'; END IF;
 IF p_filename IS NULL OR length(p_filename) NOT BETWEEN 1 AND 255 OR p_filename ~ '[[:cntrl:]]' OR position('/' in p_filename)>0 OR position(chr(92) in p_filename)>0 OR p_owner IS NULL OR length(btrim(p_owner)) NOT BETWEEN 1 AND 300 OR p_content IS NULL OR octet_length(p_content) NOT BETWEEN 1 AND 10485760 OR p_media IS NULL OR NOT (CASE p_media WHEN 'application/pdf' THEN substring(p_content from 1 for 5)=decode('255044462d','hex') WHEN 'image/png' THEN substring(p_content from 1 for 8)=decode('89504e470d0a1a0a','hex') WHEN 'image/jpeg' THEN substring(p_content from 1 for 3)=decode('ffd8ff','hex') ELSE false END) THEN RAISE EXCEPTION 'Invalid attachment' USING ERRCODE='22023'; END IF;
 PERFORM 1 FROM neolaw.pos_deposit_groups WHERE group_id=p_group AND request_key=p_key FOR UPDATE;
 IF NOT FOUND THEN RAISE EXCEPTION 'Deposit identity mismatch' USING ERRCODE='55000'; END IF;
 IF NOT EXISTS(SELECT 1 FROM neolaw.pos_deposit_ack_documents WHERE group_id=p_group AND sha256=encode(sha256(p_content),'hex')) THEN
  IF (SELECT count(*) FROM neolaw.pos_deposit_ack_documents WHERE group_id=p_group)>=20 THEN RAISE EXCEPTION 'Attachment limit reached' USING ERRCODE='55000'; END IF;
  INSERT INTO neolaw.pos_deposit_ack_documents(group_id,filename,media_type,content,workstation_user,uploaded_by_db_role) VALUES(p_group,p_filename,p_media,p_content,btrim(p_owner),session_user);
 END IF;
 RETURN neolaw.pos_deposit_evidence_v1(p_group);
END $$;
CREATE FUNCTION neolaw.pos_read_deposit_ack_v1(p_group bigint,p_document bigint) RETURNS bytea
LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
 SELECT content FROM neolaw.pos_deposit_ack_documents WHERE group_id=p_group AND document_id=p_document AND right(current_database(),5)='_test';
$$;
REVOKE ALL ON neolaw.pos_deposit_cash_counts,neolaw.pos_deposit_ack_documents FROM PUBLIC,neolaw_importer;
REVOKE ALL ON FUNCTION neolaw.pos_deposit_evidence_v1(bigint),neolaw.pos_verify_deposit_cash_v1(bigint,uuid,numeric,numeric,text),neolaw.pos_attach_deposit_ack_v1(bigint,uuid,text,text,bytea,text),neolaw.pos_read_deposit_ack_v1(bigint,bigint) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION neolaw.pos_deposit_evidence_v1(bigint),neolaw.pos_verify_deposit_cash_v1(bigint,uuid,numeric,numeric,text),neolaw.pos_attach_deposit_ack_v1(bigint,uuid,text,text,bytea,text),neolaw.pos_read_deposit_ack_v1(bigint,bigint) TO neolaw_importer;
COMMIT;
