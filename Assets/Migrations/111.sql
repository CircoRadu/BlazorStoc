-- version: 111
-- description: Pontaj: telefon, e-mail si data nasterii ale angajatului
-- note: the phone, the e-mail and the date of birth belong to the person: like the name, they are kept equal on all the positions (rows of pontaj_angajati) of the person by the application.
-- column: pontaj_angajati.phone
-- column: pontaj_angajati.email
-- column: pontaj_angajati.birth_date
-- statement
ALTER TABLE `pontaj_angajati` ADD COLUMN IF NOT EXISTS `phone` VARCHAR(50) NOT NULL DEFAULT ''
-- statement
ALTER TABLE `pontaj_angajati` ADD COLUMN IF NOT EXISTS `email` VARCHAR(200) NOT NULL DEFAULT ''
-- statement
ALTER TABLE `pontaj_angajati` ADD COLUMN IF NOT EXISTS `birth_date` DATE NULL
