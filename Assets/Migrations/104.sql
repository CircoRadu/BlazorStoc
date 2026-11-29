-- version: 104
-- description: Server de pachete: setarile conexiunii (Setari -> Dezvoltare) si coada de trimitere a pachetelor de propuneri si bug-uri
-- note: package_server_settings holds one row (id 1): the address and port of the package server, the token (protected, never stored as plain text) and the name of this installation, which prefixes the names of the packages on the server (<instance>_PROP-0001.zip). package_server_queue holds at most one waiting operation per proposal / bug report (put = send the package kept in payload, delete = take it from the server); the background worker sends them again with growing pauses while the server does not answer.
-- column: package_server_settings.id
-- column: package_server_settings.token_protected
-- column: package_server_queue.id
-- column: package_server_queue.payload
-- statement
CREATE TABLE IF NOT EXISTS `package_server_settings` (
  `id` INT NOT NULL,
  `address` VARCHAR(255) NOT NULL DEFAULT '',
  `port` INT NOT NULL DEFAULT 8099,
  `token_protected` TEXT NOT NULL,
  `instance_name` VARCHAR(60) NOT NULL DEFAULT '',
  `enabled` TINYINT(1) NOT NULL DEFAULT 0,
  `updated_by` VARCHAR(100) NOT NULL DEFAULT '',
  `updated_utc` DATETIME NULL,
  PRIMARY KEY (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_nopad_bin
-- statement
CREATE TABLE IF NOT EXISTS `package_server_queue` (
  `id` INT NOT NULL AUTO_INCREMENT,
  `kind` VARCHAR(20) NOT NULL,
  `entity_id` INT NOT NULL,
  `number` VARCHAR(30) NOT NULL DEFAULT '',
  `action` VARCHAR(10) NOT NULL,
  `payload` LONGBLOB NULL,
  `attempts` INT NOT NULL DEFAULT 0,
  `last_error` VARCHAR(500) NOT NULL DEFAULT '',
  `created_utc` DATETIME NOT NULL,
  `next_try_utc` DATETIME NOT NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `ux_package_server_queue_item` (`kind`, `entity_id`),
  KEY `ix_package_server_queue_due` (`next_try_utc`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_nopad_bin
