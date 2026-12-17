using BlazorStoc.Components.Shared;
using BlazorStoc.Services;
using Bunit;
using Microsoft.Extensions.DependencyInjection;

namespace BlazorStoc.Checks;

// Nomenclator -> Monede: the rules (key, code, the code filled in from the name, the messages), the journal actions and the panel (add with the automatic ISO code,
// the used currency: delete disabled, warning popup before the editor, reason required). The repository is a fake (the real one is checked against MariaDB).
public static class CurrencyChecks
{
    public static async Task RunAsync(Action<bool, string> check)
    {
        check(CurrencyRules.Key("  Lei  ") == CurrencyRules.Key("LEI") && CurrencyRules.Key("Zloți") == CurrencyRules.Key("zloti") && CurrencyRules.Key("Euro-") == "euro",
            "Currency rules: the name key ignores case, diacritics and separators");
        check(CurrencyRules.IsCode("RON") && !CurrencyRules.IsCode("RO") && !CurrencyRules.IsCode("RO1") && !CurrencyRules.IsCode("ronn") && CurrencyRules.CleanCode(" eur ") == "EUR",
            "Currency rules: the ISO code is exactly three letters (spaces and case are cleaned)");
        check(CurrencyRules.CodeOfName("lei") == "RON" && CurrencyRules.CodeOfName("Euro") == "EUR" && CurrencyRules.CodeOfName("dolari") == "USD" && CurrencyRules.CodeOfName("Zloți") == "PLN" && CurrencyRules.CodeOfName("necunoscuta") is null
              && CurrencyRules.NameOfCode("gbp") == "Lire sterline" && CurrencyRules.NameOfCode("QQQ") is null,
            "Currency rules: the ISO code of a known name (and the name of a known code) is proposed; an unknown name has none");
        var items = new List<Currency> { new(1, "Lei", "RON", true, true, 1, 2, 0) };
        check(CurrencyRules.Problem("lei", "AAA", items) == CurrencyRules.DuplicateMessage && CurrencyRules.Problem("Alta", "ron", items) is null == false
              && CurrencyRules.Problem("Lei", "RON", items, 1) is null && CurrencyRules.Problem("", "RON", []) == CurrencyRules.NameRequiredMessage && CurrencyRules.Problem("X", "R", []) == CurrencyRules.CodeProblemMessage,
            "Currency rules: a duplicate name or code, a missing name and a bad code are refused; the currency itself is ignored when changed");
        var actions = new[] { AuditActions.AddCurrency, AuditActions.EditCurrency, AuditActions.ActivateCurrency, AuditActions.DeactivateCurrency, AuditActions.SetDefaultCurrency, AuditActions.MoveCurrency };
        check(actions.Distinct().Count() == actions.Length && actions.All(AuditActions.IsCreateOrEdit) && !AuditActions.IsCreateOrEdit(AuditActions.DeleteCurrency),
            "Currencies: each operation has its own journal action (the deletion has no page to link to)");

        var access = new TestAccessControl(true, "monede.admin");
        var repository = new MemoryCurrencyRepository();
        repository.Items[1] = repository.Items[1] with { InvoiceCount = 2 };   // EURO is used by two invoices
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddLogging();
        context.Services.AddSingleton<IAccessControl>(access);
        context.Services.AddSingleton<ICurrencyRepository>(repository);
        var cut = context.Render<CurrenciesPanel>();
        cut.WaitForAssertion(() => cut.Find("#currencies-table"), TimeSpan.FromSeconds(5));
        var rows = cut.FindAll("#currencies-table tbody tr");
        check(rows.Count == 3 && rows[0].TextContent.Contains("Lei") && rows[0].TextContent.Contains("RON") && rows[0].TextContent.Contains("Implicită") && rows[1].TextContent.Contains("2 facturi"),
            "Currencies panel: the list shows name, code, the default mark and the number of invoices that use the currency");
        check(rows[1].QuerySelector("button.row-icon.delete")!.HasAttribute("disabled") && rows[0].QuerySelector("button.row-icon.delete")!.HasAttribute("disabled") && !rows[2].QuerySelector("button.row-icon.delete")!.HasAttribute("disabled")
              && (rows[1].QuerySelector("button.row-icon.delete")!.GetAttribute("title") ?? "").Contains("2 facturi"),
            "Currencies panel: a used or default currency cannot be deleted (the reason is in the title); an unused one can");

        cut.Find("#currency-new-name").Input("Lire sterline");
        check(cut.Find("#currency-new-code").GetAttribute("value") == "GBP", "Currencies panel: the ISO code is filled in from a known name");
        cut.Find("#currency-new-code").Input("gbx");
        cut.Find("#currency-new-name").Input("Lire sterline");
        check(cut.Find("#currency-new-code").GetAttribute("value") == "GBX", "Currencies panel: a code typed by the user is not overwritten by the name");
        cut.Find("form.filters").Submit();
        cut.WaitForAssertion(() => { if (cut.FindAll("#currencies-table tbody tr").Count != 4) throw new Exception("pending"); }, TimeSpan.FromSeconds(5));
        check(repository.Items.Any(item => item.Name == "Lire sterline" && item.Code == "GBX") && cut.Markup.Contains("Moneda a fost adăugată"), "Currencies panel: the currency is added with the typed code");

        cut.Find("#currency-2 button.row-icon.edit").Click();
        check(cut.FindAll("#currency-warning-text").Count == 1 && cut.FindAll("#currency-edit-reason").Count == 0 && cut.Find("#currency-warning-text").TextContent.Contains("2 facturi"),
            "Currencies panel: changing a used currency first shows the warning with the number of invoices");
        cut.Find("#currency-warning-continue").Click();
        check(cut.FindAll("#currency-edit-reason").Count == 1 && cut.FindAll("#currency-warning-text").Count == 0, "Currencies panel: after the warning the editor asks for the reason");
        cut.Find("#currency-edit-name").Input("Euro nou");
        cut.Find("#currency-edit-save").Click();
        check(cut.Markup.Contains("motiv", StringComparison.OrdinalIgnoreCase) && repository.Items.All(item => item.Name != "Euro nou"), "Currencies panel: without a reason the used currency is not changed");
        cut.Find("#currency-edit-reason").Input("Corectare denumire");
        cut.Find("#currency-edit-save").Click();
        cut.WaitForAssertion(() => { if (repository.Items.All(item => item.Name != "Euro nou")) throw new Exception("pending"); }, TimeSpan.FromSeconds(5));
        check(cut.FindAll("#currency-edit-reason").Count == 0 && cut.Markup.Contains("Moneda a fost modificată"), "Currencies panel: with the reason the used currency is changed");

        cut.Find("#currency-3 button.row-icon.edit").Click();
        check(cut.FindAll("#currency-warning-text").Count == 0 && cut.FindAll("#currency-edit-name").Count == 1 && cut.FindAll("#currency-edit-reason").Count == 0, "Currencies panel: an unused currency opens the editor directly, without reason");
        cut.Find("button.danger").Click();
        cut.Find("#currency-3 button.row-icon.delete").Click();
        cut.Find("#currency-delete-confirm").Click();
        cut.WaitForAssertion(() => { if (repository.Items.Any(item => item.Id == 3)) throw new Exception("pending"); }, TimeSpan.FromSeconds(5));
        check(cut.Markup.Contains("Moneda a fost ștearsă"), "Currencies panel: an unused currency is deleted after the confirmation");
        await Task.CompletedTask;
    }
}
