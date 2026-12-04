-- version: 105
-- description: PROP-0055: index pe entity_files.relative_path (un fisier de pe disc poate fi folosit de mai multe randuri: fisierul unui task si copia lui din Fisiere beneficiar)
-- note: a file attached to a task is also a free file of the beneficiary and shares the file on disk with it; the code deletes the file from disk only when no row points to it any more, so the lookup by relative_path gets an index. The copy of the files of the tasks that existed before is done by the application at start (Modules/Tasks/TaskFilesBackfill.cs): the account of the migrations has no right to write data.
-- column: entity_files.relative_path
-- statement
ALTER TABLE `entity_files` ADD INDEX IF NOT EXISTS `ix_entity_files_relative_path` (`relative_path`);
