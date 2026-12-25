-- Also set PosCorrections:Enabled=false and restart the connector.
BEGIN;
DO $$ BEGIN IF current_database()<>'neolaw_test' THEN RAISE EXCEPTION 'neolaw_test required'; END IF; END $$;
REVOKE EXECUTE ON FUNCTION neolaw.pos_submit_correction_test_v1(uuid,bigint,bigint,text,integer,date,text,text,text,jsonb) FROM neolaw_importer;
COMMIT;
