-- version: 113
-- description: Chei de amprentare: numele calculatoarelor de dezvoltare (Setari -> Dezvoltare -> Chei de amprentare)
-- note: dev_machine_keys keeps a name and a note for each fingerprint of a development machine (the fingerprint is the key). It is only a label for people: trust is decided by the updater of each server (trusted-keys.json), never by this table, and a restored backup brings the names but no trust.
-- column: dev_machine_keys.fingerprint
-- column: dev_machine_keys.name
-- column: dev_machine_keys.note
-- column: dev_machine_keys.updated_utc
-- statement
CREATE TABLE IF NOT EXISTS `dev_machine_keys` (
  `fingerprint` CHAR(64) NOT NULL,
  `name` VARCHAR(60) NOT NULL,
  `note` VARCHAR(200) NOT NULL DEFAULT '',
  `created_by` VARCHAR(100) NOT NULL DEFAULT '',
  `created_utc` DATETIME NOT NULL,
  `updated_by` VARCHAR(100) NOT NULL DEFAULT '',
  `updated_utc` DATETIME NOT NULL,
  PRIMARY KEY (`fingerprint`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_nopad_bin
