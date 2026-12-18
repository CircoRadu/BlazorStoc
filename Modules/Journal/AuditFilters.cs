using System.Globalization;

namespace BlazorStoc.Services;

// The text and the selects of the journal filters, shared by the journal (latest events) and the complete journal pages.
public sealed class AuditFilterValues
{
    public string Query { get; set; } = "";
    public string Entity { get; set; } = "";
    public string Action { get; set; } = "";
    public string Actor { get; set; } = "";

    public bool Any => Query.Trim().Length > 0 || Entity.Length > 0 || Action.Length > 0 || Actor.Length > 0;
    public void Clear() => Query = Entity = Action = Actor = "";
}

public static class AuditFilterOptions
{
    public static readonly IReadOnlyList<(string Value, string Label)> Entities =
    [
        (AuditEntities.Product, "Produse"), (AuditEntities.Beneficiary, "Beneficiari"), (AuditEntities.Vehicle, "Vehicule"), (AuditEntities.PackageServer, "Server de pachete"), (AuditEntities.Timesheet, "Pontaj"),
        (AuditEntities.User, "Utilizatori"), (AuditEntities.Inventory, "Inventar"), (AuditEntities.NotificationTemplate, "Șabloane notificări"),
        (AuditEntities.Notification, "Notificări"), (AuditEntities.MaintenanceComponent, "Componente mentenanță"), (AuditEntities.NotificationSettings, "Setări notificări"), (AuditEntities.BugReport, "Rapoarte erori"),
        (AuditEntities.WorkPoint, "Puncte de lucru (ștergeri)"), (AuditEntities.ServicePhoto, "Fotografii puncte de lucru (ștergeri)"), (AuditEntities.AttachedWorkPoint, "Puncte arondate (ștergeri)"),
        (AuditEntities.ServiceContract, "Contracte mentenanță (ștergeri)"), (AuditEntities.ServiceIntervention, "Intervenții mentenanță (ștergeri)"),
        (AuditEntities.RiskAnalysis, "Analize de risc (ștergeri)"),
        (AuditEntities.UserTask, "Taskuri utilizatori"), (AuditEntities.Proposal, "Propuneri"), (AuditEntities.Announcement, "Anunțuri"),
        (AuditEntities.Journal, "Jurnalul (exporturi)"), (AuditEntities.MapEngine, "Furnizor hartă"), (AuditEntities.MapPinType, "Tipuri de pinuri hartă"),
        (AuditEntities.InvoiceTemplate, "Șabloane facturi"), (AuditEntities.Supplier, "Furnizori"), (AuditEntities.SupplierInvoice, "Facturi furnizori"),
        (AuditEntities.SystemType, "Tipuri de sisteme"), (AuditEntities.Currency, "Monede"), (AuditEntities.BeneficiaryProjectType, "Proiecte obligatorii"), (AuditEntities.ConsumptionNote, "Bonuri de consum"), (AuditEntities.RiskAnalyzer, "Analizori de risc"), (AuditEntities.OfferTemplate, "Șabloane oferte"),
        (AuditEntities.UserType, "Tipuri de utilizatori"), (AuditEntities.Module, "Module"), (AuditEntities.Application, "Aplicație"),
        (AuditEntities.Database, "Baza de date (conexiune, port, conturi)"), (AuditEntities.ActivityImport, "Preluare ActivityApp"), (AuditEntities.Elcomtur, "Preluare Elcomtur")
    ];

    public static readonly IReadOnlyList<(string Value, string Label)> Actions =
    [
        (AuditActions.CreateUserType, AuditActions.CreateUserType), (AuditActions.RenameUserType, AuditActions.RenameUserType),
        (AuditActions.EditUserTypeDescription, AuditActions.EditUserTypeDescription), (AuditActions.GrantPermission, AuditActions.GrantPermission),
        (AuditActions.RevokePermission, AuditActions.RevokePermission), (AuditActions.DeleteUserType, AuditActions.DeleteUserType),
        (AuditActions.ChangeUserType, AuditActions.ChangeUserType), (AuditActions.GrantDeveloper, AuditActions.GrantDeveloper), (AuditActions.RevokeDeveloper, AuditActions.RevokeDeveloper), (AuditActions.AccessDenied, AuditActions.AccessDenied),
        (AuditActions.ModuleDisabled, AuditActions.ModuleDisabled), (AuditActions.ModuleRecovered, AuditActions.ModuleRecovered),
        (AuditActions.ModuleRetry, AuditActions.ModuleRetry), (AuditActions.ModuleManualStop, AuditActions.ModuleManualStop),
        (AuditActions.ModuleManualStart, AuditActions.ModuleManualStart), (AuditActions.ModuleTestViewOn, AuditActions.ModuleTestViewOn), (AuditActions.ModuleTestViewOff, AuditActions.ModuleTestViewOff), (AuditActions.PackageServerSettingsEdited, AuditActions.PackageServerSettingsEdited), (AuditActions.DevMachineFingerprinted, AuditActions.DevMachineFingerprinted), (AuditActions.DevMachineRequestMade, AuditActions.DevMachineRequestMade), (AuditActions.DevMachineApproved, AuditActions.DevMachineApproved), (AuditActions.DevMachineNamed, AuditActions.DevMachineNamed), (AuditActions.DevMachineNameRemoved, AuditActions.DevMachineNameRemoved), (AuditActions.TrustStatementUploaded, AuditActions.TrustStatementUploaded), (AuditActions.TrustKeyRevoked, AuditActions.TrustKeyRevoked), (AuditActions.PackageSent, AuditActions.PackageSent), (AuditActions.PackageRemoved, AuditActions.PackageRemoved), (AuditActions.PackageImported, AuditActions.PackageImported), (AuditActions.UpdatePackageDownloaded, AuditActions.UpdatePackageDownloaded), (AuditActions.ApplicationUnexpectedStop, AuditActions.ApplicationUnexpectedStop),
        (AuditActions.ApplicationUpdate, AuditActions.ApplicationUpdate), (AuditActions.ApplicationUpdateCancelled, AuditActions.ApplicationUpdateCancelled), (AuditActions.ApplicationUpdateInterrupted, AuditActions.ApplicationUpdateInterrupted),
        (AuditActions.ApplicationUpdateSucceeded, AuditActions.ApplicationUpdateSucceeded), (AuditActions.ApplicationUpdateInstaller, AuditActions.ApplicationUpdateInstaller),
        (AuditActions.ApplicationUpdateFailed, AuditActions.ApplicationUpdateFailed), (AuditActions.ApplicationUpdateRefused, AuditActions.ApplicationUpdateRefused),
        (AuditActions.ApplicationRollback, AuditActions.ApplicationRollback), (AuditActions.ApplicationUpdateAcknowledged, AuditActions.ApplicationUpdateAcknowledged),
        (AuditActions.SaveOcrCorrections, AuditActions.SaveOcrCorrections), (AuditActions.LearnOcr, AuditActions.LearnOcr),
        (AuditActions.IgnoreOcrCorrection, AuditActions.IgnoreOcrCorrection), (AuditActions.ResetOcrLearning, AuditActions.ResetOcrLearning),
        (AuditActions.Create, "Adăugare"), (AuditActions.Edit, "Editare"), (AuditActions.Delete, "Ștergere"), (AuditActions.Login, "Conectare"),
        (AuditActions.Logout, "Deconectare"), (AuditActions.LoginFailed, AuditActions.LoginFailed), (AuditActions.Unlock, "Deblocare"), (AuditActions.Generate, "Generare"),
        (AuditActions.ExportJournal, AuditActions.ExportJournal),
        (AuditActions.EditMapEngine, AuditActions.EditMapEngine), (AuditActions.ResetMapEngine, AuditActions.ResetMapEngine), (AuditActions.EditMapGeocoding, AuditActions.EditMapGeocoding),
        (AuditActions.CreateMapPinType, AuditActions.CreateMapPinType), (AuditActions.EditMapPinType, AuditActions.EditMapPinType), (AuditActions.DeleteMapPinType, AuditActions.DeleteMapPinType),
        (AuditActions.ExpiryItp, AuditActions.ExpiryItp), (AuditActions.ExpiryInsurance, AuditActions.ExpiryInsurance), (AuditActions.ExpiryRovinieta, AuditActions.ExpiryRovinieta),
        (AuditActions.MoveEquipment, AuditActions.MoveEquipment), (AuditActions.ReturnEquipment, AuditActions.ReturnEquipment),
        (AuditActions.PontajEmployeeAdded, AuditActions.PontajEmployeeAdded), (AuditActions.PontajEmployeeEdited, AuditActions.PontajEmployeeEdited), (AuditActions.PontajEmployeeDeactivated, AuditActions.PontajEmployeeDeactivated),
        (AuditActions.PontajEmployeeReactivated, AuditActions.PontajEmployeeReactivated), (AuditActions.PontajEmployeeDeleted, AuditActions.PontajEmployeeDeleted), (AuditActions.PontajEmployeeMoved, AuditActions.PontajEmployeeMoved),
        (AuditActions.PontajDayTypeAdded, AuditActions.PontajDayTypeAdded), (AuditActions.PontajDayTypeEdited, AuditActions.PontajDayTypeEdited), (AuditActions.PontajDayTypeDeactivated, AuditActions.PontajDayTypeDeactivated),
        (AuditActions.PontajDayTypeReactivated, AuditActions.PontajDayTypeReactivated), (AuditActions.PontajDayTypeMoved, AuditActions.PontajDayTypeMoved), (AuditActions.PontajDayTypeDeleted, AuditActions.PontajDayTypeDeleted),
        (AuditActions.PontajCommonTypesRestored, AuditActions.PontajCommonTypesRestored), (AuditActions.PontajDaysTimed, AuditActions.PontajDaysTimed), (AuditActions.PontajMonthPrefilled, AuditActions.PontajMonthPrefilled), (AuditActions.PontajMonthPrinted, AuditActions.PontajMonthPrinted), (AuditActions.PontajMealVouchersChanged, AuditActions.PontajMealVouchersChanged), (AuditActions.PontajMealVouchersPrinted, AuditActions.PontajMealVouchersPrinted), (AuditActions.PontajMealVouchersExported, AuditActions.PontajMealVouchersExported), (AuditActions.PontajMonthPdfExported, AuditActions.PontajMonthPdfExported), (AuditActions.PontajNormChanged, AuditActions.PontajNormChanged), (AuditActions.PontajDaysCleared, AuditActions.PontajDaysCleared),
        (AuditActions.PontajToRecoverAdded, AuditActions.PontajToRecoverAdded), (AuditActions.PontajToRecoverEdited, AuditActions.PontajToRecoverEdited), (AuditActions.PontajToRecoverDeleted, AuditActions.PontajToRecoverDeleted),
        (AuditActions.PontajRecovered, AuditActions.PontajRecovered), (AuditActions.PontajRecoveryReopened, AuditActions.PontajRecoveryReopened),
        (AuditActions.PontajExtraAdded, AuditActions.PontajExtraAdded), (AuditActions.PontajExtraEdited, AuditActions.PontajExtraEdited), (AuditActions.PontajExtraDeleted, AuditActions.PontajExtraDeleted),
        (AuditActions.PontajCompensated, AuditActions.PontajCompensated), (AuditActions.PontajCompensationReopened, AuditActions.PontajCompensationReopened), (AuditActions.PontajBalancesLinked, AuditActions.PontajBalancesLinked),
        (AuditActions.PontajHolidaysGenerated, AuditActions.PontajHolidaysGenerated), (AuditActions.PontajCalendarDayAdded, AuditActions.PontajCalendarDayAdded), (AuditActions.PontajCalendarDayEdited, AuditActions.PontajCalendarDayEdited),
        (AuditActions.PontajCalendarDayDeleted, AuditActions.PontajCalendarDayDeleted), (AuditActions.PontajSheetGenerated, AuditActions.PontajSheetGenerated), (AuditActions.PontajMonthExported, AuditActions.PontajMonthExported), (AuditActions.PontajSheetExported, AuditActions.PontajSheetExported), (AuditActions.PontajSheetReplaced, AuditActions.PontajSheetReplaced), (AuditActions.PontajSheetDeleted, AuditActions.PontajSheetDeleted),
        (AuditActions.PontajSheetMonthDeleted, AuditActions.PontajSheetMonthDeleted), (AuditActions.PontajSheetsPrinted, AuditActions.PontajSheetsPrinted),
        (AuditActions.PontajLeaveExported, AuditActions.PontajLeaveExported), (AuditActions.PontajBalanceExported, AuditActions.PontajBalanceExported), (AuditActions.PontajBalancePrinted, AuditActions.PontajBalancePrinted), (AuditActions.PontajLeaveEntitlementSet, AuditActions.PontajLeaveEntitlementSet), (AuditActions.PontajLeaveManualSet, AuditActions.PontajLeaveManualSet), (AuditActions.PontajLeaveExcluded, AuditActions.PontajLeaveExcluded),
        (AuditActions.PontajLeaveIncluded, AuditActions.PontajLeaveIncluded), (AuditActions.PontajRecoveryFromTimesheet, AuditActions.PontajRecoveryFromTimesheet), (AuditActions.PontajRecoveryFromTimesheetRemoved, AuditActions.PontajRecoveryFromTimesheetRemoved),
        (AuditActions.PontajHoursEdited, AuditActions.PontajHoursEdited), (AuditActions.PontajHoursBalance, AuditActions.PontajHoursBalance), (AuditActions.PontajHoursBalanceRemoved, AuditActions.PontajHoursBalanceRemoved),
        (AuditActions.CreateNotificationTemplate, AuditActions.CreateNotificationTemplate), (AuditActions.EditNotificationTemplate, AuditActions.EditNotificationTemplate),
        (AuditActions.DeleteNotificationTemplate, AuditActions.DeleteNotificationTemplate), (AuditActions.NotificationCreated, AuditActions.NotificationCreated),
        (AuditActions.AcknowledgeNotification, AuditActions.AcknowledgeNotification), (AuditActions.SnoozeNotification, AuditActions.SnoozeNotification),
        (AuditActions.ResolveNotification, AuditActions.ResolveNotification), (AuditActions.AutoResolveNotification, AuditActions.AutoResolveNotification),
        (AuditActions.ReopenNotification, AuditActions.ReopenNotification), (AuditActions.EditNotificationSettings, AuditActions.EditNotificationSettings),
        (AuditActions.PurgeResolvedNotifications, AuditActions.PurgeResolvedNotifications),
        (AuditActions.CreateWorkPoint, AuditActions.CreateWorkPoint), (AuditActions.EditWorkPoint, AuditActions.EditWorkPoint),
        (AuditActions.EditWorkPointDescription, AuditActions.EditWorkPointDescription), (AuditActions.EditWorkPointCoordinates, AuditActions.EditWorkPointCoordinates),
        (AuditActions.AddWorkPointPhoto, AuditActions.AddWorkPointPhoto),
        (AuditActions.CreateAttachedWorkPoint, AuditActions.CreateAttachedWorkPoint), (AuditActions.EditAttachedWorkPoint, AuditActions.EditAttachedWorkPoint),
        (AuditActions.CreateObjective, AuditActions.CreateObjective), (AuditActions.EditObjective, AuditActions.EditObjective),
        (AuditActions.DeleteObjective, AuditActions.DeleteObjective), (AuditActions.ChangeProjectObjective, AuditActions.ChangeProjectObjective), (AuditActions.ChangeProjectWorkPoint, AuditActions.ChangeProjectWorkPoint),
        (AuditActions.AddAttachedFile, AuditActions.AddAttachedFile), (AuditActions.DeleteAttachedFile, AuditActions.DeleteAttachedFile),
        (AuditActions.RenameAttachedFile, AuditActions.RenameAttachedFile),
        (AuditActions.CreateServiceContract, AuditActions.CreateServiceContract), (AuditActions.EditServiceContract, AuditActions.EditServiceContract),
        (AuditActions.EditServiceContractExpiry, AuditActions.EditServiceContractExpiry), (AuditActions.ActivateServiceContract, AuditActions.ActivateServiceContract),
        (AuditActions.DeactivateServiceContract, AuditActions.DeactivateServiceContract), (AuditActions.AddContractPoint, AuditActions.AddContractPoint),
        (AuditActions.RemoveContractPoint, AuditActions.RemoveContractPoint), (AuditActions.EditMaintenanceCycle, AuditActions.EditMaintenanceCycle),
        (AuditActions.RescheduleMaintenance, AuditActions.RescheduleMaintenance), (AuditActions.MoveContractPoint, AuditActions.MoveContractPoint),
        (AuditActions.EditContractReferenceDate, AuditActions.EditContractReferenceDate), (AuditActions.EditContractComponents, AuditActions.EditContractComponents),
        (AuditActions.FreezeServiceContract, AuditActions.FreezeServiceContract), (AuditActions.UnfreezeServiceContract, AuditActions.UnfreezeServiceContract),
        (AuditActions.CreateRiskAnalysis, AuditActions.CreateRiskAnalysis), (AuditActions.EditRiskAnalysis, AuditActions.EditRiskAnalysis),
        (AuditActions.EditRiskAnalysisValidity, AuditActions.EditRiskAnalysisValidity), (AuditActions.RenewRiskAnalysis, AuditActions.RenewRiskAnalysis),
        (AuditActions.UndoRiskAnalysisRenewal, AuditActions.UndoRiskAnalysisRenewal), (AuditActions.ActivateRiskAnalysis, AuditActions.ActivateRiskAnalysis),
        (AuditActions.DeactivateRiskAnalysis, AuditActions.DeactivateRiskAnalysis),
        (AuditActions.RecordMaintenance, AuditActions.RecordMaintenance), (AuditActions.EditMaintenanceIntervention, AuditActions.EditMaintenanceIntervention),
        (AuditActions.RecordOnDemand, AuditActions.RecordOnDemand), (AuditActions.EditOnDemandIntervention, AuditActions.EditOnDemandIntervention), (AuditActions.ChangeInterventionKind, AuditActions.ChangeInterventionKind),
        (AuditActions.AddInterventionPhoto, AuditActions.AddInterventionPhoto),
        (AuditActions.CreateInvoiceTemplate, AuditActions.CreateInvoiceTemplate), (AuditActions.EditInvoiceTemplate, AuditActions.EditInvoiceTemplate),
        (AuditActions.EditInvoiceTemplateDetails, AuditActions.EditInvoiceTemplateDetails), (AuditActions.DeleteInvoiceTemplate, AuditActions.DeleteInvoiceTemplate),
        (AuditActions.ActivateInvoiceTemplate, AuditActions.ActivateInvoiceTemplate), (AuditActions.DeactivateInvoiceTemplate, AuditActions.DeactivateInvoiceTemplate),
        (AuditActions.RenameInvoiceTemplateSupplier, AuditActions.RenameInvoiceTemplateSupplier), (AuditActions.LinkInvoiceTemplateSupplier, AuditActions.LinkInvoiceTemplateSupplier),
        (AuditActions.CreateSupplier, AuditActions.CreateSupplier), (AuditActions.EditSupplier, AuditActions.EditSupplier),
        (AuditActions.RecheckSupplier, AuditActions.RecheckSupplier), (AuditActions.RecordSupplierInvoice, AuditActions.RecordSupplierInvoice), (AuditActions.LinkSupplierInvoiceEFactura, AuditActions.LinkSupplierInvoiceEFactura), (AuditActions.SetSupplierInvoicePickupType, AuditActions.SetSupplierInvoicePickupType), (AuditActions.AnafEFacturaError, AuditActions.AnafEFacturaError), (AuditActions.StartEFacturaPickup, AuditActions.StartEFacturaPickup), (AuditActions.EndEFacturaPickup, AuditActions.EndEFacturaPickup), (AuditActions.PauseEFacturaPickup, AuditActions.PauseEFacturaPickup), (AuditActions.ResumeEFacturaPickup, AuditActions.ResumeEFacturaPickup), (AuditActions.TerminateEFacturaPickup, AuditActions.TerminateEFacturaPickup), (AuditActions.ExcludeEFacturaIssuer, AuditActions.ExcludeEFacturaIssuer), (AuditActions.IncludeEFacturaIssuer, AuditActions.IncludeEFacturaIssuer),
        (AuditActions.EditSupplierInvoiceNumber, AuditActions.EditSupplierInvoiceNumber), (AuditActions.EditSupplierInvoiceDate, AuditActions.EditSupplierInvoiceDate),
        (AuditActions.MoveSupplierInvoice, AuditActions.MoveSupplierInvoice),
        (AuditActions.AddSupplierAlias, AuditActions.AddSupplierAlias), (AuditActions.RemoveSupplierAlias, AuditActions.RemoveSupplierAlias),
        (AuditActions.DeleteCategory, AuditActions.DeleteCategory), (AuditActions.DeleteSubcategory, AuditActions.DeleteSubcategory),
        (AuditActions.ReorderCategories, AuditActions.ReorderCategories), (AuditActions.ReorderSubcategories, AuditActions.ReorderSubcategories),
        (AuditActions.AddSubcategoryParameter, AuditActions.AddSubcategoryParameter), (AuditActions.EditSubcategoryParameter, AuditActions.EditSubcategoryParameter),
        (AuditActions.DeleteSubcategoryParameter, AuditActions.DeleteSubcategoryParameter), (AuditActions.AddParameterFamily, AuditActions.AddParameterFamily), (AuditActions.EditParameterFamily, AuditActions.EditParameterFamily), (AuditActions.DeleteParameterFamily, AuditActions.DeleteParameterFamily), (AuditActions.AddParameterValue, AuditActions.AddParameterValue),
        (AuditActions.DeleteParameterValue, AuditActions.DeleteParameterValue), (AuditActions.EditParameterValue, AuditActions.EditParameterValue),
        (AuditActions.AddChildSubcategory, AuditActions.AddChildSubcategory), (AuditActions.MoveProductsToChildSubcategory, AuditActions.MoveProductsToChildSubcategory),
        (AuditActions.SetMaxSubcategoryDepth, AuditActions.SetMaxSubcategoryDepth),
        (AuditActions.EditCompanyName, AuditActions.EditCompanyName), (AuditActions.EditCompanyCui, AuditActions.EditCompanyCui), (AuditActions.EditGlobalTheme, AuditActions.EditGlobalTheme),
        (AuditActions.MoveSubcategory, AuditActions.MoveSubcategory), (AuditActions.PromoteSubcategory, AuditActions.PromoteSubcategory),
        (AuditActions.AddSubcategoryTag, AuditActions.AddSubcategoryTag), (AuditActions.RenameSubcategoryTag, AuditActions.RenameSubcategoryTag),
        (AuditActions.DeleteSubcategoryTag, AuditActions.DeleteSubcategoryTag), (AuditActions.EditProductTags, AuditActions.EditProductTags),
        (AuditActions.ArchiveSubcategoryParameter, AuditActions.ArchiveSubcategoryParameter), (AuditActions.RestoreSubcategoryParameter, AuditActions.RestoreSubcategoryParameter),
        (AuditActions.GiveUpParameterRestore, AuditActions.GiveUpParameterRestore), (AuditActions.DeleteUnusedParameter, AuditActions.DeleteUnusedParameter),
        (AuditActions.ArchiveParameterFamily, AuditActions.ArchiveParameterFamily), (AuditActions.RestoreParameterFamily, AuditActions.RestoreParameterFamily),
        (AuditActions.GiveUpFamilyRestore, AuditActions.GiveUpFamilyRestore), (AuditActions.DeleteUnusedFamily, AuditActions.DeleteUnusedFamily),
        (AuditActions.ArchiveSubcategoryTag, AuditActions.ArchiveSubcategoryTag), (AuditActions.RestoreSubcategoryTag, AuditActions.RestoreSubcategoryTag),
        (AuditActions.GiveUpTagRestore, AuditActions.GiveUpTagRestore), (AuditActions.DeleteUnusedTag, AuditActions.DeleteUnusedTag),
        (AuditActions.SetRestoreRetention, AuditActions.SetRestoreRetention), (AuditActions.RelocateDefinition, AuditActions.RelocateDefinition), (AuditActions.MergeDefinitions, AuditActions.MergeDefinitions),
        (AuditActions.RenameProductByParameter, AuditActions.RenameProductByParameter),
        (AuditActions.LinkSupplierProductCode, AuditActions.LinkSupplierProductCode), (AuditActions.ChangeSupplierProductCode, AuditActions.ChangeSupplierProductCode),
        (AuditActions.RecordFreeEntry, AuditActions.RecordFreeEntry), (AuditActions.AttachEntryToInvoice, AuditActions.AttachEntryToInvoice),
        (AuditActions.DetachEntryFromInvoice, AuditActions.DetachEntryFromInvoice), (AuditActions.DuplicateEntryOnInvoice, AuditActions.DuplicateEntryOnInvoice),
        (AuditActions.RegularizeNegativeStock, AuditActions.RegularizeNegativeStock), (AuditActions.ExitOverStock, AuditActions.ExitOverStock),
        (AuditActions.ExitToBeneficiary, AuditActions.ExitToBeneficiary), (AuditActions.ExitToVehicle, AuditActions.ExitToVehicle),
        (AuditActions.GenericSale, AuditActions.GenericSale), (AuditActions.StockCorrection, AuditActions.StockCorrection), (AuditActions.ExitOtherReason, AuditActions.ExitOtherReason),
        (AuditActions.DuplicateExit, AuditActions.DuplicateExit), (AuditActions.VoidExitOperation, AuditActions.VoidExitOperation),
        (AuditActions.ReturnFromBeneficiary, AuditActions.ReturnFromBeneficiary), (AuditActions.ReturnFromProject, AuditActions.ReturnFromProject),
        (AuditActions.ImportOffer, AuditActions.ImportOffer), (AuditActions.ReviseOffer, AuditActions.ReviseOffer), (AuditActions.LinkOfferLine, AuditActions.LinkOfferLine),
        (AuditActions.AddBeneficiaryAlias, AuditActions.AddBeneficiaryAlias),
        (AuditActions.CreateUserTask, AuditActions.CreateUserTask), (AuditActions.EditUserTask, AuditActions.EditUserTask), (AuditActions.EditUserTaskDueDate, AuditActions.EditUserTaskDueDate), (AuditActions.EditUserTaskPriority, AuditActions.EditUserTaskPriority),
        (AuditActions.MoveUserTask, AuditActions.MoveUserTask), (AuditActions.DeleteUserTask, AuditActions.DeleteUserTask), (AuditActions.ChangeUserTaskStatus, AuditActions.ChangeUserTaskStatus), (AuditActions.EditUserTaskNote, AuditActions.EditUserTaskNote), (AuditActions.ReorderUserTasks, AuditActions.ReorderUserTasks),
        (AuditActions.AcceptUserTask, AuditActions.AcceptUserTask), (AuditActions.AddUserTaskFile, AuditActions.AddUserTaskFile), (AuditActions.DeleteUserTaskFile, AuditActions.DeleteUserTaskFile),
        (AuditActions.EditTaskWarningDays, AuditActions.EditTaskWarningDays),
        (AuditActions.CreateOfferTemplate, AuditActions.CreateOfferTemplate), (AuditActions.EditOfferTemplate, AuditActions.EditOfferTemplate),
        (AuditActions.ActivateOfferTemplate, AuditActions.ActivateOfferTemplate), (AuditActions.DeactivateOfferTemplate, AuditActions.DeactivateOfferTemplate),
        (AuditActions.DeleteOfferTemplate, AuditActions.DeleteOfferTemplate),
        (AuditActions.AddProjectComponent, AuditActions.AddProjectComponent), (AuditActions.ChangeProjectComponentState, AuditActions.ChangeProjectComponentState),
        (AuditActions.ArchiveProjectComponent, AuditActions.ArchiveProjectComponent), (AuditActions.ReactivateProjectComponent, AuditActions.ReactivateProjectComponent),
        (AuditActions.AddMaintenanceFamily, AuditActions.AddMaintenanceFamily), (AuditActions.RenameMaintenanceFamily, AuditActions.RenameMaintenanceFamily), (AuditActions.ActivateMaintenanceFamily, AuditActions.ActivateMaintenanceFamily), (AuditActions.DeactivateMaintenanceFamily, AuditActions.DeactivateMaintenanceFamily), (AuditActions.MoveMaintenanceFamily, AuditActions.MoveMaintenanceFamily), (AuditActions.AddMaintenanceComponent, AuditActions.AddMaintenanceComponent), (AuditActions.RenameMaintenanceComponent, AuditActions.RenameMaintenanceComponent), (AuditActions.ActivateMaintenanceComponent, AuditActions.ActivateMaintenanceComponent), (AuditActions.DeactivateMaintenanceComponent, AuditActions.DeactivateMaintenanceComponent), (AuditActions.MoveMaintenanceComponent, AuditActions.MoveMaintenanceComponent), (AuditActions.ChangeMaintenanceComponentFamily, AuditActions.ChangeMaintenanceComponentFamily), (AuditActions.AddMaintenanceComponentAlias, AuditActions.AddMaintenanceComponentAlias), (AuditActions.RemoveMaintenanceComponentAlias, AuditActions.RemoveMaintenanceComponentAlias),
        (AuditActions.CreateServiceContractAddendum, AuditActions.CreateServiceContractAddendum), (AuditActions.EditServiceContractAddendum, AuditActions.EditServiceContractAddendum),
        (AuditActions.CancelServiceContractAddendum, AuditActions.CancelServiceContractAddendum), (AuditActions.DeleteServiceContractAddendum, AuditActions.DeleteServiceContractAddendum),
        (AuditActions.CreateBugReport, AuditActions.CreateBugReport), (AuditActions.ChangeBugReportState, AuditActions.ChangeBugReportState), (AuditActions.EditBugReportContent, AuditActions.EditBugReportContent), (AuditActions.DeleteBugReport, AuditActions.DeleteBugReport), (AuditActions.DeleteAllClosedBugReports, AuditActions.DeleteAllClosedBugReports), (AuditActions.ExportBugReport, AuditActions.ExportBugReport),
        (AuditActions.CreateAnnouncement, AuditActions.CreateAnnouncement), (AuditActions.PublishAnnouncement, AuditActions.PublishAnnouncement), (AuditActions.EditAnnouncement, AuditActions.EditAnnouncement), (AuditActions.ArchiveAnnouncement, AuditActions.ArchiveAnnouncement),
        (AuditActions.RepublishAnnouncement, AuditActions.RepublishAnnouncement), (AuditActions.DeleteAnnouncement, AuditActions.DeleteAnnouncement), (AuditActions.ConfirmAnnouncementRead, AuditActions.ConfirmAnnouncementRead),
        (AuditActions.CreateProposal, AuditActions.CreateProposal), (AuditActions.ChangeProposalState, AuditActions.ChangeProposalState), (AuditActions.EditProposalContent, AuditActions.EditProposalContent), (AuditActions.AddProposalNote, AuditActions.AddProposalNote), (AuditActions.DeleteProposal, AuditActions.DeleteProposal), (AuditActions.DeleteAllClosedProposals, AuditActions.DeleteAllClosedProposals), (AuditActions.ExportProposal, AuditActions.ExportProposal),
        (AuditActions.SetNasBackup, AuditActions.SetNasBackup), (AuditActions.ImportElcomtur, AuditActions.ImportElcomtur), (AuditActions.SetElcomturAuto, AuditActions.SetElcomturAuto), (AuditActions.TestElcomturAuto, AuditActions.TestElcomturAuto), (AuditActions.CheckElcomturAuto, AuditActions.CheckElcomturAuto), (AuditActions.ImportElcomturAuto, AuditActions.ImportElcomturAuto), (AuditActions.FailElcomturAuto, AuditActions.FailElcomturAuto), (AuditActions.SetActivityImport, AuditActions.SetActivityImport), (AuditActions.SetJournalDisplay, AuditActions.SetJournalDisplay), (AuditActions.IncludeActivityPartner, AuditActions.IncludeActivityPartner), (AuditActions.TestActivityImport, AuditActions.TestActivityImport), (AuditActions.SetActivityImportTypes, AuditActions.SetActivityImportTypes), (AuditActions.SetActivityFieldMap, AuditActions.SetActivityFieldMap), (AuditActions.DecideActivityMaintenance, AuditActions.DecideActivityMaintenance), (AuditActions.AddActivityKeyword, AuditActions.AddActivityKeyword), (AuditActions.EditActivityKeyword, AuditActions.EditActivityKeyword), (AuditActions.DeleteActivityKeyword, AuditActions.DeleteActivityKeyword), (AuditActions.RetryActivityPartnerCheck, AuditActions.RetryActivityPartnerCheck), (AuditActions.AcceptActivityPartnerCheck, AuditActions.AcceptActivityPartnerCheck), (AuditActions.DiscardActivityPartner, AuditActions.DiscardActivityPartner), (AuditActions.DiscardActivityTicket, AuditActions.DiscardActivityTicket), (AuditActions.ReactivateActivityTicket, AuditActions.ReactivateActivityTicket), (AuditActions.ResetActivityWatermark, AuditActions.ResetActivityWatermark), (AuditActions.SuspendActivityImport, AuditActions.SuspendActivityImport),(AuditActions.SimulateActivityImport, AuditActions.SimulateActivityImport), (AuditActions.ImportActivityPartners, AuditActions.ImportActivityPartners), (AuditActions.TakeActivityPartnersManual, AuditActions.TakeActivityPartnersManual), (AuditActions.ImportActivityTickets, AuditActions.ImportActivityTickets), (AuditActions.SyncActivityImport, AuditActions.SyncActivityImport), (AuditActions.ResolveActivityImportIssue, AuditActions.ResolveActivityImportIssue), (AuditActions.SetBackupSettings, AuditActions.SetBackupSettings),
        (AuditActions.SetDatabaseConnection, AuditActions.SetDatabaseConnection), (AuditActions.TestDatabaseConnection, AuditActions.TestDatabaseConnection),
        (AuditActions.RevertDatabaseConnection, AuditActions.RevertDatabaseConnection), (AuditActions.ResetDatabaseConnection, AuditActions.ResetDatabaseConnection),
        (AuditActions.SetAppPort, AuditActions.SetAppPort), (AuditActions.SetReverseProxy, AuditActions.SetReverseProxy), (AuditActions.SetAccessSecurity, AuditActions.SetAccessSecurity), (AuditActions.SetUserPassword, AuditActions.SetUserPassword), (AuditActions.ForcedPasswordChange, AuditActions.ForcedPasswordChange), (AuditActions.ChangeOwnPassword, AuditActions.ChangeOwnPassword), (AuditActions.ChangeOwnPasswordFailed, AuditActions.ChangeOwnPasswordFailed), (AuditActions.ProvisionTwoFactor, AuditActions.ProvisionTwoFactor), (AuditActions.ConfirmTwoFactor, AuditActions.ConfirmTwoFactor), (AuditActions.RevokeTwoFactor, AuditActions.RevokeTwoFactor), (AuditActions.SuspendTwoFactor, AuditActions.SuspendTwoFactor), (AuditActions.ResumeTwoFactor, AuditActions.ResumeTwoFactor), (AuditActions.DeleteTwoFactor, AuditActions.DeleteTwoFactor), (AuditActions.ReplaceTwoFactor, AuditActions.ReplaceTwoFactor), (AuditActions.RegenerateRecoveryCodes, AuditActions.RegenerateRecoveryCodes), (AuditActions.UnlockTwoFactor, AuditActions.UnlockTwoFactor), (AuditActions.RefreshActivityTickets, AuditActions.RefreshActivityTickets), (AuditActions.ViewActivityTicketSample, AuditActions.ViewActivityTicketSample), (AuditActions.ConfirmActivityTicketStructure, AuditActions.ConfirmActivityTicketStructure),
        (AuditActions.StopDatabaseServer, AuditActions.StopDatabaseServer), (AuditActions.StartDatabaseServer, AuditActions.StartDatabaseServer),
        (AuditActions.RestartDatabaseServer, AuditActions.RestartDatabaseServer), (AuditActions.ChangeDatabaseServerPort, AuditActions.ChangeDatabaseServerPort),
        (AuditActions.RestartApplication, AuditActions.RestartApplication),
        (AuditActions.ChangeDatabaseAccountPassword, AuditActions.ChangeDatabaseAccountPassword), (AuditActions.VerifyDatabaseAccounts, AuditActions.VerifyDatabaseAccounts),
        (AuditActions.ResetDatabaseAccounts, AuditActions.ResetDatabaseAccounts), (AuditActions.ExportDatabaseConfiguration, AuditActions.ExportDatabaseConfiguration),
        (AuditActions.ImportDatabaseConfiguration, AuditActions.ImportDatabaseConfiguration), (AuditActions.CloseOpenSession, AuditActions.CloseOpenSession),
        (AuditActions.RetentionDelete, AuditActions.RetentionDelete), (AuditActions.RetentionDeleteNas, AuditActions.RetentionDeleteNas), (AuditActions.BackupLocked, AuditActions.BackupLocked), (AuditActions.IntegrityViolation, AuditActions.IntegrityViolation), (AuditActions.IntegrityUnverified, AuditActions.IntegrityUnverified), (AuditActions.IntegrityRestored, AuditActions.IntegrityRestored), (AuditActions.IntegrityWarningOnly, AuditActions.IntegrityWarningOnly), (AuditActions.IntegrityRepaired, AuditActions.IntegrityRepaired), (AuditActions.IntegrityRolledBack, AuditActions.IntegrityRolledBack), (AuditActions.IntegritySafeMode, AuditActions.IntegritySafeMode), (AuditActions.BackupUnlocked, AuditActions.BackupUnlocked), (AuditActions.FetchBackupFromNas, AuditActions.FetchBackupFromNas), (AuditActions.DownloadBackup, AuditActions.DownloadBackup), (AuditActions.TestNasBackup, AuditActions.TestNasBackup), (AuditActions.CopyBackupToNas, AuditActions.CopyBackupToNas), (AuditActions.SetMinStock, AuditActions.SetMinStock), (AuditActions.RemoveMinStock, AuditActions.RemoveMinStock), (AuditActions.SetProjectDeadline, AuditActions.SetProjectDeadline), (AuditActions.RemoveProjectDeadline, AuditActions.RemoveProjectDeadline),
        (AuditActions.SetVehicleTarget, AuditActions.SetVehicleTarget), (AuditActions.RemoveVehicleTarget, AuditActions.RemoveVehicleTarget),
        (AuditActions.ReserveStock, AuditActions.ReserveStock), (AuditActions.ReduceReservation, AuditActions.ReduceReservation), (AuditActions.ReleaseReservation, AuditActions.ReleaseReservation),
        (AuditActions.ReservationConsumed, AuditActions.ReservationConsumed), (AuditActions.ReservationReducedByExit, AuditActions.ReservationReducedByExit),
        (AuditActions.ReservationReleasedByComponent, AuditActions.ReservationReleasedByComponent),
        (AuditActions.ComponentExitReturned, AuditActions.ComponentExitReturned), (AuditActions.ComponentExitLeft, AuditActions.ComponentExitLeft),
        (AuditActions.ComponentExitMoved, AuditActions.ComponentExitMoved), (AuditActions.ComponentExitConsumed, AuditActions.ComponentExitConsumed),
        (AuditActions.CreateInstallerAdministrator, AuditActions.CreateInstallerAdministrator),
        (AuditActions.AddRiskAnalyzer, AuditActions.AddRiskAnalyzer), (AuditActions.EditRiskAnalyzer, AuditActions.EditRiskAnalyzer),
        (AuditActions.DeleteRiskAnalyzer, AuditActions.DeleteRiskAnalyzer),
        (AuditActions.GenerateConsumptionNote, AuditActions.GenerateConsumptionNote), (AuditActions.DeactivateConsumptionNote, AuditActions.DeactivateConsumptionNote), (AuditActions.DeleteConsumptionNote, AuditActions.DeleteConsumptionNote), (AuditActions.AddMandatoryProjectType, AuditActions.AddMandatoryProjectType), (AuditActions.RenameMandatoryProjectType, AuditActions.RenameMandatoryProjectType),
        (AuditActions.ActivateMandatoryProjectType, AuditActions.ActivateMandatoryProjectType), (AuditActions.DeactivateMandatoryProjectType, AuditActions.DeactivateMandatoryProjectType),
        (AuditActions.MoveMandatoryProjectType, AuditActions.MoveMandatoryProjectType), (AuditActions.EnsureMandatoryProjects, AuditActions.EnsureMandatoryProjects),
        (AuditActions.AddSystemType, AuditActions.AddSystemType), (AuditActions.RenameSystemType, AuditActions.RenameSystemType),
        (AuditActions.ActivateSystemType, AuditActions.ActivateSystemType), (AuditActions.DeactivateSystemType, AuditActions.DeactivateSystemType),
        (AuditActions.MoveSystemType, AuditActions.MoveSystemType), (AuditActions.AddSystemTypeAlias, AuditActions.AddSystemTypeAlias),
        (AuditActions.RemoveSystemTypeAlias, AuditActions.RemoveSystemTypeAlias),
        (AuditActions.AddCurrency, AuditActions.AddCurrency), (AuditActions.EditCurrency, AuditActions.EditCurrency), (AuditActions.ActivateCurrency, AuditActions.ActivateCurrency),
        (AuditActions.DeactivateCurrency, AuditActions.DeactivateCurrency), (AuditActions.SetDefaultCurrency, AuditActions.SetDefaultCurrency), (AuditActions.MoveCurrency, AuditActions.MoveCurrency),
        (AuditActions.DeleteCurrency, AuditActions.DeleteCurrency), (AuditActions.SetInvoiceCurrencies, AuditActions.SetInvoiceCurrencies),
        (AuditActions.DeleteAnafVersion, AuditActions.DeleteAnafVersion), (AuditActions.ActivateAnafVersion, AuditActions.ActivateAnafVersion),
        (AuditActions.EditAnafAuthSettings, AuditActions.EditAnafAuthSettings), (AuditActions.ConnectAnafAuth, AuditActions.ConnectAnafAuth),
        (AuditActions.EFacturaRetentionSet, AuditActions.EFacturaRetentionSet), (AuditActions.EFacturaRetentionDelete, AuditActions.EFacturaRetentionDelete),
        (AuditActions.ElcomturRetentionSet, AuditActions.ElcomturRetentionSet), (AuditActions.ElcomturRetentionDelete, AuditActions.ElcomturRetentionDelete),
        (AuditActions.RefreshAnafAuth, AuditActions.RefreshAnafAuth), (AuditActions.DisconnectAnafAuth, AuditActions.DisconnectAnafAuth), (AuditActions.RefreshAnafAuthRefused, AuditActions.RefreshAnafAuthRefused)
    ];
}

// The range of local days a user chose, as UTC instants (computed in the browser, whose time zone is the one the journal shows).
public sealed record AuditUtcRange(string? FromUtc, string? ToUtc)
{
    public DateTime? From => Parse(FromUtc);
    public DateTime? To => Parse(ToUtc);

    private static DateTime? Parse(string? value) =>
        DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed)
            ? DateTime.SpecifyKind(parsed, DateTimeKind.Utc) : null;
}

// Filters, page size and page of the complete journal (/jurnal/complet). Like AuditListState they live in the address. Without a date
// range in the address the last month is shown; "tot=1" asks for the whole journal.
public sealed record AuditCompleteState(string Query, string Entity, string Action, string Actor, string? From, string? To, bool All, int PageSize, int Page)
{
    public const string Path = "/jurnal/complet";

    public static AuditCompleteState Default(DateOnly today) =>
        new("", "", "", "", today.AddMonths(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), null, false, AuditQueryRules.DefaultCompletePageSize, 1);

    public static AuditCompleteState Parse(DateOnly today, string? query, string? entity, string? action, string? actor, string? from, string? to,
        string? all, int? pageSize, int? page)
    {
        var fromKey = AuditListState.ValidDateKey(from);
        var toKey = AuditListState.ValidDateKey(to);
        var whole = all == "1";
        if (fromKey is not null && toKey is not null && string.CompareOrdinal(fromKey, toKey) > 0) (fromKey, toKey) = (toKey, fromKey);
        if (!whole && fromKey is null && toKey is null) fromKey = Default(today).From;
        if (whole) fromKey = toKey = null;
        return new((query ?? "").Trim(), (entity ?? "").Trim(), (action ?? "").Trim(), (actor ?? "").Trim(), fromKey, toKey, whole,
            pageSize is { } size && AuditQueryRules.CompletePageSizes.Contains(size) ? size : AuditQueryRules.DefaultCompletePageSize, Math.Max(1, page ?? 1));
    }

    public string Url()
    {
        var parts = new List<string>();
        void Add(string name, string? value) { if (!string.IsNullOrEmpty(value)) parts.Add($"{name}={Uri.EscapeDataString(value)}"); }
        Add("q", Query);
        Add("tip", Entity);
        Add("operatie", Action);
        Add("operator", Actor);
        Add("de-la", From);
        Add("pana-la", To);
        if (All) parts.Add("tot=1");
        if (PageSize != AuditQueryRules.DefaultCompletePageSize) parts.Add($"pe-pagina={PageSize}");
        if (Page > 1) parts.Add($"pagina={Page}");
        return Path + (parts.Count == 0 ? "" : "?" + string.Join('&', parts));
    }
}
