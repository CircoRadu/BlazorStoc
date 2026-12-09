namespace BlazorStoc.Services;

// The name the application shows where it used to show "BlazorStoc" (sidebar, tab titles of the sign-in pages, the line of the main page): the name of the firm saved in Setari -> Firma
// without its legal forms, or "BlazorStoc" while none is saved or the database does not answer.
public sealed class BrandName(ICompanySettings settings)
{
    public const string Default = "BlazorStoc";

    public async Task<string> GetAsync(CancellationToken cancellationToken = default)
    {
        try { return await settings.GetSavedNameAsync(cancellationToken).ConfigureAwait(false) is { Length: > 0 } saved ? CompanySettingsRules.DisplayName(saved) : Default; }
        catch (Exception exception) when (exception is not OperationCanceledException) { return Default; }
    }
}
