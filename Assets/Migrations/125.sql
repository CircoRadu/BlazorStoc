-- version: 125
-- description: Pontaj: normarea functiei pe ore pe zi sau pe ore pe luna (PROP-0076)
-- note: norm_kind = 'daily' (norma pe zi, daily_norm_hours) or 'monthly' (norma pe luna, monthly_norm_hours); the existing positions keep the default 'daily', so no UPDATE is needed (the migrator account has DDL rights only)
-- column: pontaj_angajati.norm_kind
-- column: pontaj_angajati.monthly_norm_hours
-- statement
ALTER TABLE `pontaj_angajati` ADD COLUMN IF NOT EXISTS `norm_kind` VARCHAR(10) NOT NULL DEFAULT 'daily'
-- statement
ALTER TABLE `pontaj_angajati` ADD COLUMN IF NOT EXISTS `monthly_norm_hours` DECIMAL(6,2) NOT NULL DEFAULT 0
