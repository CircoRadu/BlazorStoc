using System.Globalization;

namespace BlazorStoc.Services;

// The search above the list of the invoices downloaded from RO-eFactura: by the issuer's name, the invoice number and the issuer's tax id, without regard
// to case and diacritics; the position of the match is also given, so the list can highlight it.
public static class EFacturaSearch
{
    private const CompareOptions Loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace | CompareOptions.IgnoreWidth;

    public static bool Matches(EFacturaMessage message, string? query)
    {
        var text = (query ?? string.Empty).Trim();
        if (text.Length == 0) return true;
        return Find(message.IssuerName, text) is not null || Find(message.Number, text) is not null || Find(message.IssuerCif, text) is not null;
    }

    /// <summary>The part of <paramref name="text"/> that matches <paramref name="query"/> (start and length in <paramref name="text"/>), or null.</summary>
    public static (int Start, int Length)? Find(string? text, string? query)
    {
        var needle = (query ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(text) || needle.Length == 0) return null;
        var start = CultureInfo.InvariantCulture.CompareInfo.IndexOf(text.AsSpan(), needle.AsSpan(), Loose, out var length);
        return start < 0 ? null : (start, length);
    }
}
