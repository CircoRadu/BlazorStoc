-- version: 116
-- description: Setari -> Date firma: CUI-ul firmei (folosit la listarea facturilor din e-Factura)
-- note: company_settings.cui is the tax id of the firm as digits (without RO), written by the administrator (Setari -> Date firma). Empty while none is saved. The migrator account has DDL rights only.
-- column: company_settings.cui
-- statement
ALTER TABLE `company_settings` ADD COLUMN IF NOT EXISTS `cui` VARCHAR(20) NOT NULL DEFAULT ''
