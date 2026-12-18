using BlazorStoc.Services;
using Microsoft.AspNetCore.Components;

namespace BlazorStoc.Modules.Pontaj;

// Common part of the pages of the Pontaj module: the repository, the permissions of the module, the busy / error / notice state and one place that runs an operation and turns its
// expected answers (PontajOperationException, AccessDeniedException) into the message shown on the page; any other failure is logged and shown as a general message.
public abstract class PontajPageBase : ComponentBase
{
    [Inject] protected IPontajRepository Repository { get; set; } = default!;
    [Inject] protected IAccessControl Access { get; set; } = default!;
    [Inject] protected ILogger<PontajPageBase> Logger { get; set; } = default!;

    protected string? Problem { get; set; }
    protected string? Notice { get; set; }
    protected bool Busy { get; set; }
    protected bool Loaded { get; set; }
    protected bool CanAdd { get; private set; }
    protected bool CanEdit { get; private set; }
    protected bool CanEditBase => CanEdit;
    protected bool CanDeleteBase => CanDelete;
    protected bool CanDelete { get; private set; }
    protected bool CanExport { get; private set; }

    protected abstract Task LoadAsync();

    protected override async Task OnInitializedAsync()
    {
        await RunAsync(async () =>
        {
            CanAdd = await Access.HasAsync("pontaj.add");
            CanEdit = await Access.HasAsync("pontaj.edit");
            CanDelete = await Access.HasAsync("pontaj.delete");
            CanExport = await Access.HasAsync("pontaj.export");
            await LoadAsync();
        });
        Loaded = true;
    }

    /// <summary>Runs an operation; true when it succeeded. The notice (when given) is shown after it.</summary>
    protected async Task<bool> RunAsync(Func<Task> action, string? notice = null, bool reload = false)
    {
        Problem = null;
        Notice = null;
        Busy = true;
        try
        {
            await action();
            if (reload) await LoadAsync();
            Notice = notice;
            return true;
        }
        catch (Exception exception) when (exception is PontajOperationException or AccessDeniedException)
        {
            Problem = exception.Message;
            return false;
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Pontaj: operația a eșuat.");
            Problem = "Operația nu a reușit. Reîncearcă; dacă problema continuă, raportează eroarea.";
            return false;
        }
        finally { Busy = false; }
    }

    protected static string Date(DateOnly date) => PontajRules.DisplayDate(date);
    protected static string Hours(decimal hours) => hours.ToString("0.##", System.Globalization.CultureInfo.GetCultureInfo("ro-RO"));
    protected static string DateInput(DateOnly? date) => date?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) ?? "";
    protected static DateOnly? ParseDate(string? text) => DateOnly.TryParseExact(text, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var date) ? date : null;
}
