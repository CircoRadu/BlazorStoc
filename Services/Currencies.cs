using System.Globalization;
using System.Text;

namespace BlazorStoc.Services;

// The nomenclator "Monede": the currencies offered where a currency is chosen (the manual invoice pickup). A currency has the name shown (and written in the
// description of an entry), its ISO 4217 code (it matches the currency read from an e-Factura or a PDF), an order, an active flag and, for exactly one, the
// default mark. A currency an invoice uses cannot be deleted (it can be deactivated: existing invoices keep it, new choices do not list it); changing a used
// currency needs a reason. Everyone who works with invoices reads the list; only an administrator changes it.
public sealed record Currency(int Id, string Name, string Code, bool Active, bool IsDefault, int SortOrder, int InvoiceCount, long Version)
{
    public bool InUse => InvoiceCount > 0;
}

public class CurrencyOperationException(string message) : Exception(message);

public static class CurrencyRules
{
    public const int NameMaximumLength = 30;
    public const string StaleMessage = "Moneda a fost modificată între timp. Actualizează lista și reia operația.";
    public const string NameRequiredMessage = "Completează denumirea.";
    public static string NameTooLongMessage => $"Denumirea poate avea cel mult {NameMaximumLength} de caractere.";
    public const string CodeProblemMessage = "Codul ISO are exact 3 litere.";
    public const string DuplicateMessage = "Există deja o monedă cu această denumire sau cu acest cod (litera mare/mică, diacriticele și separatorii nu contează).";
    public const string NoChangeMessage = "Moneda nu s-a modificat.";
    public const string DefaultCannotDeactivateMessage = "Moneda implicită nu se poate dezactiva: alege întâi altă monedă implicită.";
    public const string DefaultMustBeActiveMessage = "Moneda implicită trebuie să fie activă.";
    public const string DefaultCannotDeleteMessage = "Moneda implicită nu se poate șterge: alege întâi altă monedă implicită.";

    public static string DeleteBlockedMessage(int invoices) =>
        $"Moneda este folosită de {invoices} {(invoices == 1 ? "factură" : "facturi")} și nu poate fi ștearsă. O poți dezactiva, ca să nu se mai ofere la facturi noi.";

    // The identity of a name or of a code: without case, diacritics and anything that is not a letter or a digit.
    public static string Key(string? text)
    {
        var builder = new StringBuilder();
        foreach (var character in (text ?? string.Empty).Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(character)) builder.Append(char.ToLowerInvariant(character));
        }
        return builder.ToString();
    }

    public static string Clean(string? text) => string.Join(' ', (text ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    // "eur " -> "EUR"; anything that is not three letters is returned as typed (upper case) so the problem can be shown.
    public static string CleanCode(string? text) => (text ?? string.Empty).Trim().ToUpperInvariant();

    public static bool IsCode(string? code) => code is { Length: 3 } && code.All(character => character is >= 'A' and <= 'Z');

    // Null when the name and the code can be those of the currency (ignoreId = the currency being changed).
    public static string? Problem(string name, string code, IEnumerable<Currency> all, int? ignoreId = null)
    {
        if (name.Length == 0 || Key(name).Length == 0) return NameRequiredMessage;
        if (name.Length > NameMaximumLength) return NameTooLongMessage;
        if (!IsCode(code)) return CodeProblemMessage;
        var key = Key(name);
        foreach (var currency in all)
        {
            if (currency.Id == ignoreId) continue;
            if (Key(currency.Name) == key || currency.Code == code) return DuplicateMessage;
        }
        return null;
    }

    public static string Target(Currency currency) => $"{currency.Name} ({currency.Code})";

    // ---- the common currencies: the code is filled in when the name is known (and the other way round) ----

    // The name written in Romania first; the other names people type for the same currency follow.
    private static readonly (string Code, string Name, string[] Others)[] Common =
    [
        ("RON", "Lei", ["leu", "ron", "lei romanesti"]), ("EUR", "EURO", ["eur", "euro", "euroi"]), ("USD", "USD", ["dolari", "dolar", "dolari americani", "usd"]),
        ("GBP", "Lire sterline", ["lira sterlina", "lire", "gbp"]), ("CHF", "Franci elvețieni", ["franc elvetian", "franci", "chf"]),
        ("HUF", "Forinți", ["forint", "forinti maghiari", "huf"]), ("PLN", "Zloți", ["zlot", "zloti polonezi", "pln"]),
        ("BGN", "Leva", ["lev", "leva bulgaresti", "bgn"]), ("CZK", "Coroane cehe", ["coroana ceha", "czk"]),
        ("SEK", "Coroane suedeze", ["coroana suedeza", "sek"]), ("DKK", "Coroane daneze", ["coroana daneza", "dkk"]),
        ("NOK", "Coroane norvegiene", ["coroana norvegiana", "nok"]), ("JPY", "Yeni", ["yen", "yeni japonezi", "jpy"]),
        ("CNY", "Yuani", ["yuan", "renminbi", "cny"]), ("TRY", "Lire turcești", ["lira turceasca", "try"]),
        ("MDL", "Lei moldovenești", ["leu moldovenesc", "mdl"]), ("RSD", "Dinari sârbești", ["dinar", "dinari", "rsd"]),
        ("UAH", "Hrivne", ["hrivna", "uah"]), ("CAD", "Dolari canadieni", ["dolar canadian", "cad"]),
        ("AUD", "Dolari australieni", ["dolar australian", "aud"]), ("AED", "Dirhami", ["dirham", "aed"])
    ];

    public static IReadOnlyList<(string Code, string Name)> Suggestions => [.. Common.Select(item => (item.Code, item.Name))];

    // The ISO code of a name the user typed ("lei", "Euro", "dolari"), null when the name is not known.
    public static string? CodeOfName(string? name)
    {
        var key = Key(name);
        if (key.Length == 0) return null;
        foreach (var item in Common)
            if (Key(item.Name) == key || item.Others.Any(other => Key(other) == key)) return item.Code;
        return null;
    }

    // The name proposed for a code typed first, null when the code is not known.
    public static string? NameOfCode(string? code) { var clean = CleanCode(code); return IsCode(clean) ? Common.Where(item => item.Code == clean).Select(item => item.Name).FirstOrDefault() : null; }
}

public static class CurrencyNavigation
{
    public const string Url = "/nomenclator?tab=monede";
    public static string PageUrl(int id) => Url;
}

public interface ICurrencyRepository
{
    // All currencies by their order (inactive ones too, each with the number of invoices that use it).
    Task<IReadOnlyList<Currency>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<Currency> CreateAsync(string name, string code, CancellationToken cancellationToken = default);
    // Name and/or code; a used currency needs a reason (the journal keeps it).
    Task<Currency> UpdateAsync(Currency original, string name, string code, string reason, CancellationToken cancellationToken = default);
    Task<Currency> SetActiveAsync(Currency original, bool active, CancellationToken cancellationToken = default);
    Task<Currency> SetDefaultAsync(Currency original, CancellationToken cancellationToken = default);
    // direction -1 = earlier in the order, +1 = later.
    Task<Currency> MoveAsync(Currency original, int direction, CancellationToken cancellationToken = default);
    // A currency used by an invoice (or the default one) is refused.
    Task DeleteAsync(Currency original, CancellationToken cancellationToken = default);
}
