-- version: 102
-- description: Modulul Pontaj: angajati, tipuri de zile, zile pontate, solduri (de recuperat / lucrat in plus) si calendar de zile nelucratoare
-- note: pontaj_angajati is the register of the employees timed in (separate from the application users); pontaj_tipuri_zi is the editable register of day types (hours_mode: ore_lucrate = hours are asked and counted as worked, zi_fara_ore = a whole day without worked hours, absenta = unexcused absence), filled by the application with the usual types of the labour law on first use, because the migrator account has no data rights (is_common marks them, informative only); pontaj_zile holds one day of one employee; pontaj_solduri holds one day to recover (kind de_recuperat) or one day worked extra (kind lucrat_in_plus) with its state, linked_id pairs an extra day with a day to recover; pontaj_solduri_date holds the dates (and hours) on which a balance entry was recovered / compensated; pontaj_calendar holds the non-working days (legal holidays generated per year and days off added by hand).
-- column: pontaj_angajati.id
-- column: pontaj_angajati.daily_norm_hours
-- column: pontaj_tipuri_zi.id
-- column: pontaj_tipuri_zi.hours_mode
-- column: pontaj_zile.id
-- column: pontaj_zile.day_type_id
-- column: pontaj_solduri.id
-- column: pontaj_solduri.kind
-- column: pontaj_solduri_date.balance_id
-- column: pontaj_calendar.calendar_date
-- statement
CREATE TABLE IF NOT EXISTS `pontaj_angajati` (
  `id` INT NOT NULL AUTO_INCREMENT,
  `last_name` VARCHAR(100) NOT NULL,
  `first_name` VARCHAR(100) NOT NULL DEFAULT '',
  `job_title` VARCHAR(150) NOT NULL DEFAULT '',
  `daily_norm_hours` DECIMAL(4,2) NOT NULL DEFAULT 8.00,
  `hire_date` DATE NULL,
  `end_date` DATE NULL,
  `notes` VARCHAR(1000) NOT NULL DEFAULT '',
  `active` TINYINT(1) NOT NULL DEFAULT 1,
  `version` INT NOT NULL DEFAULT 0,
  PRIMARY KEY (`id`),
  KEY `ix_pontaj_angajati_name` (`last_name`, `first_name`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_nopad_bin
-- statement
CREATE TABLE IF NOT EXISTS `pontaj_tipuri_zi` (
  `id` INT NOT NULL AUTO_INCREMENT,
  `name` VARCHAR(100) NOT NULL,
  `code` VARCHAR(10) NOT NULL,
  `color` VARCHAR(20) NOT NULL DEFAULT 'gri',
  `hours_mode` VARCHAR(20) NOT NULL DEFAULT 'zi_fara_ore',
  `sort_order` INT NOT NULL DEFAULT 0,
  `is_common` TINYINT(1) NOT NULL DEFAULT 0,
  `active` TINYINT(1) NOT NULL DEFAULT 1,
  PRIMARY KEY (`id`),
  UNIQUE KEY `ux_pontaj_tipuri_zi_name` (`name`),
  UNIQUE KEY `ux_pontaj_tipuri_zi_code` (`code`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_nopad_bin
-- statement
CREATE TABLE IF NOT EXISTS `pontaj_zile` (
  `id` INT NOT NULL AUTO_INCREMENT,
  `employee_id` INT NOT NULL,
  `work_date` DATE NOT NULL,
  `day_type_id` INT NOT NULL,
  `hours` DECIMAL(5,2) NOT NULL DEFAULT 0,
  `notes` VARCHAR(500) NOT NULL DEFAULT '',
  PRIMARY KEY (`id`),
  UNIQUE KEY `ux_pontaj_zile_day` (`employee_id`, `work_date`),
  KEY `ix_pontaj_zile_date` (`work_date`),
  KEY `ix_pontaj_zile_type` (`day_type_id`),
  CONSTRAINT `fk_pontaj_zile_employee` FOREIGN KEY (`employee_id`) REFERENCES `pontaj_angajati` (`id`) ON DELETE RESTRICT,
  CONSTRAINT `fk_pontaj_zile_type` FOREIGN KEY (`day_type_id`) REFERENCES `pontaj_tipuri_zi` (`id`) ON DELETE RESTRICT
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_nopad_bin
-- statement
CREATE TABLE IF NOT EXISTS `pontaj_solduri` (
  `id` INT NOT NULL AUTO_INCREMENT,
  `employee_id` INT NOT NULL,
  `kind` VARCHAR(20) NOT NULL,
  `entry_date` DATE NOT NULL,
  `hours` DECIMAL(6,2) NOT NULL,
  `state` VARCHAR(20) NOT NULL DEFAULT 'deschis',
  `description` VARCHAR(500) NOT NULL DEFAULT '',
  `linked_id` INT NULL,
  PRIMARY KEY (`id`),
  KEY `ix_pontaj_solduri_employee` (`employee_id`, `kind`, `state`),
  KEY `ix_pontaj_solduri_date` (`entry_date`),
  CONSTRAINT `fk_pontaj_solduri_employee` FOREIGN KEY (`employee_id`) REFERENCES `pontaj_angajati` (`id`) ON DELETE RESTRICT
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_nopad_bin
-- statement
CREATE TABLE IF NOT EXISTS `pontaj_solduri_date` (
  `id` INT NOT NULL AUTO_INCREMENT,
  `balance_id` INT NOT NULL,
  `settled_date` DATE NOT NULL,
  `hours` DECIMAL(6,2) NOT NULL,
  `description` VARCHAR(500) NOT NULL DEFAULT '',
  PRIMARY KEY (`id`),
  KEY `ix_pontaj_solduri_date_balance` (`balance_id`),
  CONSTRAINT `fk_pontaj_solduri_date_balance` FOREIGN KEY (`balance_id`) REFERENCES `pontaj_solduri` (`id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_nopad_bin
-- statement
CREATE TABLE IF NOT EXISTS `pontaj_calendar` (
  `id` INT NOT NULL AUTO_INCREMENT,
  `calendar_date` DATE NOT NULL,
  `name` VARCHAR(150) NOT NULL,
  `day_type_id` INT NOT NULL,
  `generated` TINYINT(1) NOT NULL DEFAULT 0,
  PRIMARY KEY (`id`),
  UNIQUE KEY `ux_pontaj_calendar_date` (`calendar_date`),
  KEY `ix_pontaj_calendar_type` (`day_type_id`),
  CONSTRAINT `fk_pontaj_calendar_type` FOREIGN KEY (`day_type_id`) REFERENCES `pontaj_tipuri_zi` (`id`) ON DELETE RESTRICT
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_nopad_bin
