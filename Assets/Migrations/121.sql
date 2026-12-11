-- version: 121
-- description: Facturi preluate: tipul implicit al unei facturi preluate este total
-- note: invoices recorded before the type of pickup existed have it empty, and an empty type is shown and treated as total (SupplierInvoicePickupTypes.Name), so every invoice that exists when this version is applied counts as taken whole. The column default becomes total; invoices recorded afterwards write their own type. Idempotent, nothing is dropped.
-- column: supplier_invoices.pickup_type
-- statement
ALTER TABLE `supplier_invoices` MODIFY COLUMN `pickup_type` VARCHAR(8) NOT NULL DEFAULT 'total'
