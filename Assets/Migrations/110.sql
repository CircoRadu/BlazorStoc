-- version: 110
-- description: Pontaj: un angajat cu mai multe functii (contracte), fiecare cu randul lui in pontaj
-- note: a row of pontaj_angajati is one position (one employment contract) of a person: its own job title, daily norm and employment dates, its own timed days, balances, leave and sheets. person_id joins the positions of the same person: NULL means the person has the one position (the person key is then the id of the row), otherwise it holds the id of the first position of the person. The name of the person is kept equal on all of its positions by the application. This migration also EMPTIES the data entered in the timesheets (timed days, balances and their settlements, generated sheets, annual leave and the days paid instead): only the employees stay, as if they had just been added (decision of the user, no timed days existed). The day types and the calendar of non-working days stay. The migrator account has no DELETE right, so TRUNCATE is used, with the foreign key checks off for the session of the migration (a table referenced by a foreign key cannot be truncated otherwise); the checks are switched on again at the end.
-- column: pontaj_angajati.person_id
-- statement
ALTER TABLE `pontaj_angajati` ADD COLUMN IF NOT EXISTS `person_id` INT NULL
-- statement
ALTER TABLE `pontaj_angajati` ADD INDEX IF NOT EXISTS `ix_pontaj_angajati_person` (`person_id`)
-- statement
SET FOREIGN_KEY_CHECKS=0
-- statement
TRUNCATE TABLE `pontaj_zile`
-- statement
TRUNCATE TABLE `pontaj_foi`
-- statement
TRUNCATE TABLE `pontaj_concediu_an`
-- statement
TRUNCATE TABLE `pontaj_concediu_exclus`
-- statement
TRUNCATE TABLE `pontaj_solduri_date`
-- statement
TRUNCATE TABLE `pontaj_solduri`
-- statement
SET FOREIGN_KEY_CHECKS=1
