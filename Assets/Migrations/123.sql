-- version: 123
-- description: Obiectivele beneficiarului (PROP-0074): un proiect apartine unui obiectiv al beneficiarului (denumire obligatorie, adresa si coordonate GPS optionale)
-- note: beneficiary_objectives are separate from the work points; is_default = 1 marks the "General" objective that the application gives to the projects that existed before this migration (the migrator has no data rights, so the application creates it and links those projects: MariaObjectiveRepository.EnsureDefaultsAsync); a default objective is not shown next to the project name.
-- note: projects.objective_id stays NULL-able in the database (the old rows are filled by the application right after the update); the application refuses a project without an objective.
-- column: beneficiary_objectives.id
-- column: beneficiary_objectives.beneficiary_id
-- column: beneficiary_objectives.name
-- column: beneficiary_objectives.name_key
-- column: beneficiary_objectives.address
-- column: beneficiary_objectives.latitude
-- column: beneficiary_objectives.longitude
-- column: beneficiary_objectives.is_default
-- column: beneficiary_objectives.version
-- column: projects.objective_id
-- note: the name of a project is unique inside its objective (uq_projects_objective_name) instead of inside its beneficiary: the same project name can exist at two objectives of one beneficiary.
-- statement
CREATE TABLE IF NOT EXISTS `beneficiary_objectives` (
  `id` BIGINT NOT NULL AUTO_INCREMENT,
  `beneficiary_id` BIGINT NOT NULL,
  `name` VARCHAR(200) NOT NULL,
  `name_key` VARCHAR(200) NOT NULL,
  `address` VARCHAR(300) NOT NULL DEFAULT '',
  `latitude` DECIMAL(9,6) NULL,
  `longitude` DECIMAL(9,6) NULL,
  `is_default` TINYINT(1) NOT NULL DEFAULT 0,
  `version` BIGINT NOT NULL DEFAULT 0,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_beneficiary_objectives_name` (`beneficiary_id`, `name_key`),
  CONSTRAINT `fk_beneficiary_objectives_beneficiary` FOREIGN KEY (`beneficiary_id`) REFERENCES `beneficiaries` (`id`) ON DELETE RESTRICT ON UPDATE NO ACTION,
  CONSTRAINT `ck_beneficiary_objectives_coordinates` CHECK ((`latitude` IS NULL) = (`longitude` IS NULL))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_nopad_bin
-- statement
ALTER TABLE `projects` ADD COLUMN IF NOT EXISTS `objective_id` BIGINT NULL
-- statement
ALTER TABLE `projects` ADD CONSTRAINT `fk_projects_objective` FOREIGN KEY IF NOT EXISTS (`objective_id`) REFERENCES `beneficiary_objectives` (`id`) ON DELETE RESTRICT ON UPDATE NO ACTION
-- statement
ALTER TABLE `projects` ADD UNIQUE KEY IF NOT EXISTS `uq_projects_objective_name` (`objective_id`, `normalized_name`)
-- statement
ALTER TABLE `projects` DROP INDEX IF EXISTS `uq_projects_1`
