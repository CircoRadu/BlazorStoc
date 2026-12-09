-- version: 114
-- description: Pontaj: ordinea angajatilor din nomenclator aranjata prin drag and drop (PROP-0066)
-- note: pontaj_angajati.sort_order is the place of a row (one position of a person) in the register of the employees; the register, the monthly timesheet and the sheets follow it. The migrator account has schema rights only, so the existing rows keep 0 and stay in the order they had (last name, first name, id) until the first move, which numbers the whole register 1..N; a new row goes after the highest place.
-- column: pontaj_angajati.sort_order
-- statement
ALTER TABLE `pontaj_angajati` ADD COLUMN IF NOT EXISTS `sort_order` INT NOT NULL DEFAULT 0
