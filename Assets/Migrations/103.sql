-- version: 103
-- description: Test view al modulelor: comutator in Setari -> Module (modulul este vizibil doar tipului de utilizator dev)
-- note: one row per module whose test view was set by the administrator; a module without a row keeps the default declared in its class (IModule.TestView).
-- column: module_test_view.module_id
-- column: module_test_view.test_view
-- statement
CREATE TABLE IF NOT EXISTS `module_test_view` (
  `module_id` VARCHAR(60) NOT NULL,
  `test_view` TINYINT(1) NOT NULL,
  `changed_by` VARCHAR(100) NOT NULL DEFAULT '',
  `changed_utc` DATETIME NOT NULL,
  PRIMARY KEY (`module_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_nopad_bin
