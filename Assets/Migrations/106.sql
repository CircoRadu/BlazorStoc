-- version: 106
-- description: Setari -> Firma: numele firmei (tiparit pe foile de pontaj)
-- note: company_settings has one row (id 1). name is the name of the firm as it is printed at the top of the documents of the application (the timesheets of the module Pontaj); empty until the administrator saves it, and then the code uses the default SC ELECTRIC STANDARD PREST SRL.
-- column: company_settings.id
-- column: company_settings.name
-- column: company_settings.updated_by
-- column: company_settings.updated_utc
-- statement
CREATE TABLE IF NOT EXISTS `company_settings` (
  `id` INT NOT NULL,
  `name` VARCHAR(200) NOT NULL DEFAULT '',
  `updated_by` VARCHAR(100) NOT NULL DEFAULT '',
  `updated_utc` VARCHAR(40) NOT NULL DEFAULT '',
  PRIMARY KEY (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_nopad_bin
