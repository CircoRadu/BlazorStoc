-- version: 127
-- description: Pontaj: functia genereaza bon de masa (comutator)
-- note: meal_vouchers = 0 by default (existing positions get no meal vouchers); no UPDATE (the migrator account has DDL rights only)
-- column: pontaj_angajati.meal_vouchers
-- statement
ALTER TABLE `pontaj_angajati` ADD COLUMN IF NOT EXISTS `meal_vouchers` TINYINT(1) NOT NULL DEFAULT 0
