-- version: 117
-- description: Facturi preluate: sursa preluarii (manual, OCR sau e-Factura)
-- note: supplier_invoices.source is how the invoice was taken: manual (typed in the stock entry), ocr (a PDF read by Preluare factura) or efactura (an XML or ZIP of e-Factura). Empty for the invoices taken before this column existed. The migrator account has DDL rights only.
-- column: supplier_invoices.source
-- statement
ALTER TABLE `supplier_invoices` ADD COLUMN IF NOT EXISTS `source` VARCHAR(12) NOT NULL DEFAULT ''
