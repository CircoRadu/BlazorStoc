-- version: 108
-- description: Backup: pragul de retentie al pachetelor de pe NAS
-- note: backup_settings.retention_nas_enabled switches on the removal of old packages from the NAS and retention_nas_days is its own threshold (never lower than the one of the server, checked by the application); off by default, so nothing is removed from the NAS unless an administrator asks for it. The row is the single settings row and keeps its data.
-- column: backup_settings.retention_nas_enabled
-- column: backup_settings.retention_nas_days
-- statement
ALTER TABLE `backup_settings` ADD COLUMN IF NOT EXISTS `retention_nas_enabled` TINYINT(1) NOT NULL DEFAULT 0
-- statement
ALTER TABLE `backup_settings` ADD COLUMN IF NOT EXISTS `retention_nas_days` INT NOT NULL DEFAULT 90
