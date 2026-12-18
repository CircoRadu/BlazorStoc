-- version: 124
-- description: Un proiect nou se leaga de un obiectiv SAU de un punct de lucru existent al beneficiarului (PROP-0074)
-- note: projects.work_point_id is NULL for a project linked to an objective; exactly one of objective_id / work_point_id is set for a project that is not mandatory (the application checks it; old rows stay on "General")
-- note: the name of a project is unique inside its work point as it is inside its objective; a work point with projects cannot be deleted (RESTRICT)
-- column: projects.work_point_id
-- statement
ALTER TABLE `projects` ADD COLUMN IF NOT EXISTS `work_point_id` BIGINT NULL
-- statement
ALTER TABLE `projects` ADD CONSTRAINT `fk_projects_work_point` FOREIGN KEY IF NOT EXISTS (`work_point_id`) REFERENCES `beneficiary_work_points` (`id`) ON DELETE RESTRICT ON UPDATE NO ACTION
-- statement
ALTER TABLE `projects` ADD UNIQUE KEY IF NOT EXISTS `uq_projects_work_point_name` (`work_point_id`, `normalized_name`)
