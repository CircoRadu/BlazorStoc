-- version: 119
-- description: RO-eFactura: emitenti exclusi din preluare (nomenclator)
-- note: efactura_excluded_issuers holds the issuers (CUI as digits) whose invoices are hidden from the list Preluare RO-eFactura. The invoices are still downloaded to the disk (ANAF is asked once per invoice); only the display is filtered. verified is 1 when the name was read from ANAF (verification by CUI), 0 when it was typed by hand.
-- column: efactura_excluded_issuers.cui
-- column: efactura_excluded_issuers.name
-- column: efactura_excluded_issuers.verified
-- column: efactura_excluded_issuers.created_by
-- column: efactura_excluded_issuers.created_utc
-- statement
CREATE TABLE IF NOT EXISTS `efactura_excluded_issuers` (
  `cui` VARCHAR(10) NOT NULL,
  `name` VARCHAR(200) NOT NULL DEFAULT '',
  `verified` TINYINT(1) NOT NULL DEFAULT 0,
  `created_by` VARCHAR(100) NOT NULL DEFAULT '',
  `created_utc` VARCHAR(40) NOT NULL DEFAULT '',
  PRIMARY KEY (`cui`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_nopad_bin
