-- Run once as the NeoLaw database owner, in the existing NeoLaw database.
-- No receipts, ledger entries or official receipt numbers are created here.
BEGIN;
CREATE SCHEMA IF NOT EXISTS neolaw;
CREATE TABLE IF NOT EXISTS neolaw.pos_receipt_drafts (
    draft_key uuid PRIMARY KEY,
    draft_number bigint GENERATED ALWAYS AS IDENTITY UNIQUE NOT NULL,
    workstation_user text NOT NULL CHECK (length(workstation_user) BETWEEN 1 AND 300),
    client_id bigint NOT NULL CHECK (client_id > 0),
    status text NOT NULL DEFAULT 'in_progress' CHECK (status IN ('in_progress','discarded')),
    snapshot_version integer NOT NULL DEFAULT 1 CHECK (snapshot_version = 1),
    snapshot jsonb NOT NULL CHECK (jsonb_typeof(snapshot) = 'object'),
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    discarded_at timestamptz,
    CHECK ((status = 'discarded') = (discarded_at IS NOT NULL))
);
CREATE INDEX IF NOT EXISTS ix_pos_drafts_recovery
ON neolaw.pos_receipt_drafts (workstation_user, updated_at DESC)
WHERE status = 'in_progress';
COMMIT;

-- Replace connector_username with the Username from the connector's NeoLaw
-- connection string, then execute these grants separately as the owner.
-- GRANT USAGE ON SCHEMA neolaw TO connector_username;
-- GRANT SELECT, INSERT, UPDATE ON neolaw.pos_receipt_drafts TO connector_username;
-- GRANT USAGE ON SEQUENCE neolaw.pos_receipt_drafts_draft_number_seq TO connector_username;
-- Do not grant DELETE; discarded drafts are retained.
