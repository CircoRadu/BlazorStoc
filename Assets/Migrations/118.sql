-- version: 118
-- description: Facturi preluate: legatura cu mesajul din e-Factura
-- note: supplier_invoices.efactura_id is the id of the e-Factura message (descarcare id) the invoice is tied to: set when the invoice is taken from e-Factura, or when the user confirms that a listed e-Factura invoice is one already taken. Empty when there is none. The migrator account has DDL rights only.
-- column: supplier_invoices.efactura_id
-- statement
ALTER TABLE `supplier_invoices` ADD COLUMN IF NOT EXISTS `efactura_id` VARCHAR(24) NOT NULL DEFAULT ''
