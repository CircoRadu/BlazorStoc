-- version: 112
-- description: Jurnalul de audit devine doar pentru adaugare (triggere care refuza UPDATE si DELETE pe audit_events)
-- note: audit_events accepts INSERT only. A BEFORE UPDATE and a BEFORE DELETE trigger refuse with SQLSTATE 45000 and a clear message; the account of the application has no TRIGGER privilege, so it cannot remove them (only the migrator or an administrator of the server can). A restore from a package brings the triggers of the package (the definer is removed by the restore, see DatabaseRestore); a package older than this migration gets them again at the next start. The statements are idempotent (DROP TRIGGER IF EXISTS, then CREATE).
-- statement
DROP TRIGGER IF EXISTS `trg_audit_no_update`
-- statement
CREATE TRIGGER `trg_audit_no_update` BEFORE UPDATE ON `audit_events` FOR EACH ROW SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'audit_events este doar pentru adaugare: modificarea unui eveniment de audit este interzisa'
-- statement
DROP TRIGGER IF EXISTS `trg_audit_no_delete`
-- statement
CREATE TRIGGER `trg_audit_no_delete` BEFORE DELETE ON `audit_events` FOR EACH ROW SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'audit_events este doar pentru adaugare: stergerea unui eveniment de audit este interzisa'
