-- version: 122
-- description: Nomenclator monede: tabelul de monede si moneda facturii
-- note: Nomenclator -> Monede: the currencies offered where a currency is chosen (name shown, ISO code, order, active, one default). `supplier_invoices.currency_id`
-- note: ties an invoice to its currency (null = not known: invoices taken before this existed). RESTRICT: a currency an invoice uses cannot be deleted.
-- note: The migrator account has no data rights: the first currencies (Lei, EURO, USD) and the currency of the old manual invoices are written by the application at startup.
-- column: currencies.id
-- column: currencies.name
-- column: currencies.name_key
-- column: currencies.code
-- column: currencies.active
-- column: currencies.is_default
-- column: currencies.sort_order
-- column: currencies.version
-- column: currencies.created_utc
-- column: currencies.updated_utc
-- column: supplier_invoices.currency_id
-- statement
CREATE TABLE IF NOT EXISTS `currencies` (
  `id` BIGINT NOT NULL AUTO_INCREMENT,
  `name` VARCHAR(30) NOT NULL,
  `name_key` VARCHAR(30) NOT NULL,
  `code` CHAR(3) NOT NULL,
  `active` TINYINT(1) NOT NULL DEFAULT 1,
  `is_default` TINYINT(1) NOT NULL DEFAULT 0,
  `sort_order` INT NOT NULL DEFAULT 0,
  `version` BIGINT NOT NULL DEFAULT 0,
  `created_utc` VARCHAR(40) NOT NULL,
  `updated_utc` VARCHAR(40) NOT NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `ux_currencies_name_key` (`name_key`),
  UNIQUE KEY `ux_currencies_code` (`code`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_nopad_bin
-- statement
ALTER TABLE `supplier_invoices` ADD COLUMN IF NOT EXISTS `currency_id` BIGINT NULL
-- statement
ALTER TABLE `supplier_invoices` ADD CONSTRAINT `fk_supplier_invoices_currency` FOREIGN KEY (`currency_id`) REFERENCES `currencies` (`id`) ON DELETE RESTRICT
