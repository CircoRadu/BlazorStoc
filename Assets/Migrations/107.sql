-- version: 107
-- description: Pontaj: foile de pontaj generate (una pe angajat si luna), pastrate ca date ale foii
-- note: pontaj_foi keeps the data a generated timesheet is drawn from (the firm, the number and the name of the employee, the month and the days off), not the PDF: the PDF, the view and the print are drawn from it on request. One row per employee and month (ux_pontaj_foi_month): generating again replaces the row, so the last generated sheet stays. off_days is the list of the days off of the month at the time of the generation (day numbers separated by commas); when the calendar changes later the sheet is shown as outdated. The rows go with their employee (ON DELETE CASCADE).
-- column: pontaj_foi.id
-- column: pontaj_foi.employee_id
-- column: pontaj_foi.sheet_year
-- column: pontaj_foi.sheet_month
-- column: pontaj_foi.off_days
-- column: pontaj_foi.generated_utc
-- statement
CREATE TABLE IF NOT EXISTS `pontaj_foi` (
  `id` INT NOT NULL AUTO_INCREMENT,
  `employee_id` INT NOT NULL,
  `sheet_year` INT NOT NULL,
  `sheet_month` INT NOT NULL,
  `employee_name` VARCHAR(210) NOT NULL DEFAULT '',
  `list_number` INT NOT NULL DEFAULT 0,
  `company_name` VARCHAR(200) NOT NULL DEFAULT '',
  `off_days` VARCHAR(120) NOT NULL DEFAULT '',
  `generated_by` VARCHAR(100) NOT NULL DEFAULT '',
  `generated_utc` VARCHAR(40) NOT NULL DEFAULT '',
  PRIMARY KEY (`id`),
  UNIQUE KEY `ux_pontaj_foi_month` (`employee_id`, `sheet_year`, `sheet_month`),
  KEY `ix_pontaj_foi_month` (`sheet_year`, `sheet_month`),
  CONSTRAINT `fk_pontaj_foi_employee` FOREIGN KEY (`employee_id`) REFERENCES `pontaj_angajati` (`id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_nopad_bin
