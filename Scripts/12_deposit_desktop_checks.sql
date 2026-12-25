-- Read-only diagnostics. Run in neolaw_test before and after desktop tests.
SELECT current_database() AS database_name,
       (SELECT count(*) FROM neolaw.pos_receipts) AS posted_receipts,
       (SELECT next_number FROM neolaw.pos_receipt_number_control) AS next_receipt_number,
       (SELECT count(*) FROM neolaw.fin_journal_lines) AS journal_lines,
       (SELECT coalesce(sum(amount),0) FROM neolaw.fin_journal_lines WHERE side='D') AS total_debits,
       (SELECT coalesce(sum(amount),0) FROM neolaw.fin_journal_lines WHERE side='C') AS total_credits,
       (SELECT count(*) FROM neolaw.pos_deposit_groups) AS prepared_groups,
       (SELECT count(*) FROM neolaw.pos_deposit_group_items) AS grouped_instruments;

SELECT g.group_id,g.fund,g.deposit_date,g.reference,
       count(*) AS instruments,
       sum(i.amount) FILTER (WHERE i.method='Cash') AS cash,
       sum(i.amount) FILTER (WHERE i.method<>'Cash') AS checks,
       sum(i.amount) AS total
FROM neolaw.pos_deposit_groups g
JOIN neolaw.pos_deposit_group_items m ON m.group_id=g.group_id
JOIN neolaw.pos_payment_instruments i ON i.receipt_id=m.receipt_id AND i.line_no=m.instrument_line_no
GROUP BY g.group_id
ORDER BY g.group_id;
