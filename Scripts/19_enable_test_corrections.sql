-- Run only after all test workstations have the revised history/printing guards installed.
BEGIN;
DO $$ BEGIN IF current_database()<>'neolaw_test' THEN RAISE EXCEPTION 'neolaw_test required'; END IF; END $$;
GRANT EXECUTE ON FUNCTION neolaw.pos_submit_correction_test_v1(uuid,bigint,bigint,text,integer,date,text,text,text,jsonb) TO neolaw_importer;
COMMIT;
