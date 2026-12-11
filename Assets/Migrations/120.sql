-- version: 120
-- description: Facturi preluate: tipul preluarii (totala sau partiala)
-- note: supplier_invoices.pickup_type says how much of the invoice the user declared taken when the pickup was finished: 'total', 'partial', or empty for the invoices taken before this was kept. Set by the pickup flows (PDF, manual) and changed when a partly taken invoice is continued. The migrator account has DDL rights only.
-- column: supplier_invoices.pickup_type
-- statement
ALTER TABLE `supplier_invoices` ADD COLUMN IF NOT EXISTS `pickup_type` VARCHAR(8) NOT NULL DEFAULT ''
