-- version: 109
-- description: Pontaj: concediul de odihna pe an calendaristic si soldurile de recuperat create din invoire
-- note: pontaj_concediu_an keeps, per employee and calendar year, the annual entitlement in days, the days of leave already taken that were entered by hand (the year in which the timesheet was not kept in the application yet) and an optional carried-over value entered by hand (NULL = computed from the previous year). pontaj_concediu_exclus lists the days worked on a weekend or a legal holiday that are paid instead of compensated with a day of leave. pontaj_tipuri_zi.consumes_leave marks the day types that count against the annual leave and creates_recovery the ones (the leave of absence) that open a balance to recover for the day; both stay NULL on existing rows until the application sets them once by code (the migrator account has no data rights). pontaj_solduri.source_date is the day of the timesheet a balance was created from (one balance per employee and day).
-- column: pontaj_concediu_an.employee_id
-- column: pontaj_concediu_an.leave_year
-- column: pontaj_concediu_an.entitlement_days
-- column: pontaj_concediu_an.manual_used_days
-- column: pontaj_concediu_an.manual_carry_days
-- column: pontaj_concediu_exclus.employee_id
-- column: pontaj_concediu_exclus.work_date
-- column: pontaj_tipuri_zi.consumes_leave
-- column: pontaj_tipuri_zi.creates_recovery
-- column: pontaj_solduri.source_date
-- statement
CREATE TABLE IF NOT EXISTS `pontaj_concediu_an` (
  `employee_id` INT NOT NULL,
  `leave_year` INT NOT NULL,
  `entitlement_days` DECIMAL(5,2) NOT NULL DEFAULT 0,
  `manual_used_days` DECIMAL(5,2) NOT NULL DEFAULT 0,
  `manual_carry_days` DECIMAL(5,2) NULL,
  PRIMARY KEY (`employee_id`, `leave_year`),
  CONSTRAINT `fk_pontaj_concediu_an_employee` FOREIGN KEY (`employee_id`) REFERENCES `pontaj_angajati` (`id`) ON DELETE RESTRICT
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_nopad_bin
-- statement
CREATE TABLE IF NOT EXISTS `pontaj_concediu_exclus` (
  `employee_id` INT NOT NULL,
  `work_date` DATE NOT NULL,
  PRIMARY KEY (`employee_id`, `work_date`),
  CONSTRAINT `fk_pontaj_concediu_exclus_employee` FOREIGN KEY (`employee_id`) REFERENCES `pontaj_angajati` (`id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_nopad_bin
-- statement
ALTER TABLE `pontaj_tipuri_zi` ADD COLUMN IF NOT EXISTS `consumes_leave` TINYINT(1) NULL
-- statement
ALTER TABLE `pontaj_tipuri_zi` ADD COLUMN IF NOT EXISTS `creates_recovery` TINYINT(1) NULL
-- statement
ALTER TABLE `pontaj_solduri` ADD COLUMN IF NOT EXISTS `source_date` DATE NULL
-- statement
ALTER TABLE `pontaj_solduri` ADD UNIQUE INDEX IF NOT EXISTS `ux_pontaj_solduri_source` (`employee_id`, `kind`, `source_date`)
