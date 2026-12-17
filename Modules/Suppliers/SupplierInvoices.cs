using System.Globalization;

namespace BlazorStoc.Services;

// The invoice of a supplier that stock entries were taken from (Produse -> Preluare factura). Only what identifies the invoice is kept:
// the supplier, the number and the date of issue. The same number of the same supplier is recorded once. An entry in stock is tied to an
// invoice or is free (no invoice): StockMovement.InvoiceId is null for free entries.
public sealed record SupplierInvoice(int Id, int SupplierId, string SupplierName, string Number, DateOnly Date, string CreatedBy, DateTime CreatedUtc,
    int MovementCount = 0, string Source = "", string EFacturaId = "", string PickupType = "", int? CurrencyId = null, string Currency = "")
{
    public string Label => $"{Number} din {StockMovementRules.DisplayDate(Date)}";
}

/// <summary>How an invoice was taken: typed in a stock entry (manual), read from a PDF by Preluare factura (ocr) or read from an XML/ZIP of e-Factura (efactura). Empty for the invoices taken before the source was kept (shown with their own icon).</summary>
public static class SupplierInvoiceSources
{
    public const string Manual = "manual", Ocr = "ocr", EFactura = "efactura";
    /// <summary>The short badge shown in the Source column of the invoice list.</summary>
    public static string Badge(string? source) => source switch { Manual => "Manual", Ocr => "OCR", EFactura => "RO-eFactura", _ => "—" };
    public static string Normalize(string? source) => source is Manual or Ocr or EFactura ? source : "";
    public static string Name(string? source) => source switch { Manual => "Preluată manual", Ocr => "Preluată prin OCR (PDF)", EFactura => "Preluată din e-Factura (XML)", _ => "Preluată anterior modificării bazei de date (sursa nu a fost păstrată)" };
}

/// <summary>How much of the invoice the user declared taken when the pickup was finished: total or partial (empty for the invoices taken before this was kept).</summary>
public static class SupplierInvoicePickupTypes
{
    public const string Total = "total", Partial = "partial";
    public static string Normalize(string? type) => type is Total or Partial ? type : "";
    public static string Name(string? type) => type switch { Partial => "Parțială", _ => "Totală" };
}

public sealed class SupplierInvoiceInput
{
    /// <summary>total or partial (see SupplierInvoicePickupTypes); empty when the flow does not say.</summary>
    public string PickupType { get; set; } = "";
    public string Source { get; set; } = "";
    /// <summary>The e-Factura message the invoice is taken from (digits), empty otherwise.</summary>
    public string EFacturaId { get; set; } = "";
    public int? SupplierId { get; set; }
    public string Number { get; set; } = "";
    public DateOnly? Date { get; set; }
    /// <summary>The currency of the invoice (Nomenclator -> Monede); null when the flow does not know it.</summary>
    public int? CurrencyId { get; set; }
}

public sealed class SupplierInvoiceOperationException(string message) : Exception(message);

// An entry already taken from an invoice (for the pickup that continues a partly taken invoice).
public sealed record InvoiceEntry(int MovementId, int ProductId, string ProductName, int Quantity, DateOnly Date);

public interface ISupplierInvoiceRepository
{
    Task<IReadOnlyList<SupplierInvoice>> GetForSupplierAsync(int supplierId, CancellationToken cancellationToken = default);
    // Every invoice taken, newest first (the Facturi page).
    Task<IReadOnlyList<SupplierInvoice>> GetAllAsync(CancellationToken cancellationToken = default);
    // The invoice of the supplier with that number (any writing of it), or null: a partly taken invoice is continued, not recorded again.
    Task<SupplierInvoice?> FindAsync(int supplierId, string number, CancellationToken cancellationToken = default);
    // What was already taken from the invoice, oldest first.
    Task<IReadOnlyList<InvoiceEntry>> GetEntriesAsync(int invoiceId, CancellationToken cancellationToken = default);
    // Records the invoice; throws SupplierInvoiceOperationException when the supplier already has an invoice with that number.
    Task<SupplierInvoice> CreateAsync(SupplierInvoiceInput input, CancellationToken cancellationToken = default);
    // Administrator only. Changes the number, the date and/or the supplier of the invoice (each kind is its own event in the journal);
    // throws when the invoice was changed or deleted meanwhile, or when the supplier already has that number.
    Task<SupplierInvoice> UpdateAsync(SupplierInvoice original, SupplierInvoiceInput input, string reason, CancellationToken cancellationToken = default);
    // Records how much of the invoice was taken (total or partial) when a pickup continues an invoice that already exists; journaled as its own action. Nothing happens when the type is the same.
    Task SetPickupTypeAsync(SupplierInvoice invoice, string pickupType, CancellationToken cancellationToken = default) => Task.CompletedTask;
    // Ties the invoice to an e-Factura message (the user confirmed it is the same invoice, or a part of it is taken from it); journaled as its own action.
    Task LinkEFacturaAsync(SupplierInvoice invoice, string messageId, string how, CancellationToken cancellationToken = default);
    // Administrator only. An invoice with entries in stock cannot be deleted.
    Task DeleteAsync(SupplierInvoice original, string reason, CancellationToken cancellationToken = default);
}

/// <summary>Is a taken invoice the same as an e-Factura invoice? e-Factura writes the series and the number together (ATU123); the user may have typed only the number (123).
/// The digits must be the same, in the same order, with no digit more or less (ATU1234 is not 123, ATU0123 is not 123); the stored number has digits, and its letters, when it has some, are found in the letters of the e-Factura number.
/// Some suppliers put a code before the number, set apart by a space or a sign (EMPTM26 900, F435143326-25279): the last group of digits, when it is at least MinGroupDigits long, is the number the user types (900, 25279).</summary>
public static class EFacturaNumberMatch
{
    private static string Digits(string? value) => new((value ?? "").Where(char.IsAsciiDigit).ToArray());
    private static string Letters(string? value) => new((value ?? "").Where(char.IsLetter).Select(char.ToUpperInvariant).ToArray());

    public const int MinGroupDigits = 3;

    // The digits at the end of the last group of an e-Factura number, when the number has more than one group (separated by anything that is not a letter or a digit); else empty.
    public static string LastGroupDigits(string? efactura)
    {
        var groups = (efactura ?? "").Split([.. (efactura ?? "").Where(letter => !char.IsLetterOrDigit(letter)).Distinct()], StringSplitOptions.RemoveEmptyEntries);
        if (groups.Length < 2) return "";
        return new string([.. groups[^1].Reverse().TakeWhile(char.IsAsciiDigit).Reverse()]);
    }

    // Leading zeros are padding (118184 is TSS.00118184.FC), so the digits are compared without them; a number made only of zeros matches nothing.
    private static string Significant(string digits) => digits.TrimStart('0');

    public static bool Matches(string? stored, string? efactura)
    {
        var digits = Significant(Digits(stored));
        if (digits.Length == 0) return false;
        var letters = Letters(stored);
        bool LettersFit() => letters.Length == 0 || Letters(efactura).Contains(letters, StringComparison.Ordinal);
        if (digits == Significant(Digits(efactura))) return LettersFit();
        return Significant(LastGroupDigits(efactura)) is { Length: >= MinGroupDigits } group && digits == group && LettersFit();
    }

    /// <summary>The invoices of the supplier the number matches (any of them, newest first as given).</summary>
    public static IReadOnlyList<SupplierInvoice> Candidates(IEnumerable<SupplierInvoice> invoices, int supplierId, string? efacturaNumber) =>
        [.. invoices.Where(item => item.SupplierId == supplierId && Matches(item.Number, efacturaNumber))];
}

public static class SupplierInvoiceSearch
{
    // Text matches the number or the supplier (letters and digits only, any case); supplierId and the issue-date interval are optional.
    // "Without entries" keeps only the invoices nothing was taken from.
    public static IEnumerable<SupplierInvoice> Filter(IEnumerable<SupplierInvoice> invoices, string? text, int? supplierId = null,
        DateOnly? from = null, DateOnly? to = null, bool withoutEntries = false)
    {
        var key = SupplierRules.CompactKey(text);
        return invoices.Where(invoice =>
            (key.Length == 0 || SupplierRules.CompactKey(invoice.Number).Contains(key, StringComparison.Ordinal)
                || SupplierRules.CompactKey(invoice.SupplierName).Contains(key, StringComparison.Ordinal))
            && (supplierId is null || invoice.SupplierId == supplierId)
            && (from is null || invoice.Date >= from) && (to is null || invoice.Date <= to)
            && (!withoutEntries || invoice.MovementCount == 0));
    }
}

public static class SupplierInvoiceRules
{
    public const int MaxNumberLength = 50;
    public const string SupplierRequiredMessage = "Alege furnizorul facturii.";
    public const string NumberRequiredMessage = "Completează numărul facturii.";
    public const string DateRequiredMessage = "Alege data emiterii facturii.";
    public const string SupplierMissingMessage = "Furnizorul ales nu mai există. Actualizează lista și reia operația.";

    // Two writings of a number that differ only in spaces or letter case are the same invoice ("FT 1", "ft1").
    public static string NumberKey(string? number) => SupplierRules.CompactKey(number);

    // OCR confuses look-alike characters: O/0, I/L/|/1, S/5, B/8, Z/2, G/6 are folded to one before numbers are compared.
    public static string OcrKey(string? number) =>
        new(NumberKey(number).Select(letter => letter switch { 'O' or 'Q' => '0', 'I' or 'L' => '1', 'S' => '5', 'B' => '8', 'Z' => '2', 'G' => '6', _ => letter }).ToArray());

    // The number read may be a misreading of the number of an invoice already taken: the same after folding look-alikes, or one character
    // different (inserted, missing or changed) in a number long enough for that to mean something. Never for identical numbers (those are the
    // same invoice, not a look-alike).
    public static bool LooksLike(string? read, string? stored)
    {
        var a = NumberKey(read); var b = NumberKey(stored);
        if (a.Length == 0 || b.Length == 0 || a == b) return false;
        var x = OcrKey(read); var y = OcrKey(stored);
        if (x == y) return true;
        if (Math.Min(x.Length, y.Length) < 4 || Math.Abs(x.Length - y.Length) > 1) return false;
        return EditDistanceAtMostOne(x, y);
    }

    private static bool EditDistanceAtMostOne(string x, string y)
    {
        if (x.Length < y.Length) (x, y) = (y, x);   // x is the longer
        var i = 0;
        while (i < y.Length && x[i] == y[i]) i++;
        if (i == y.Length) return true;               // y is a prefix of x (one character longer)
        return x.Length == y.Length ? x[(i + 1)..] == y[(i + 1)..] : x[(i + 1)..] == y[i..];
    }

    public static string DuplicateMessage(string supplier, string number, DateOnly date) =>
        $"Factura {number} a furnizorului «{supplier}» a fost deja preluată (emisă la {StockMovementRules.DisplayDate(date)}). O factură nu se preia de două ori.";

    /// <summary>Everything wrong with the header of the invoice, all at once (empty = complete): the list the forms show in the validation popup.</summary>
    public static IReadOnlyList<string> Problems(SupplierInvoiceInput input, DateOnly? today = null)
    {
        var errors = new List<string>();
        var number = TextNormalization.ForObjectNameOrCode(input.Number);
        if (input.SupplierId is null or <= 0) errors.Add(SupplierRequiredMessage);
        if (number.Length == 0) errors.Add(NumberRequiredMessage);
        else if (number.Length > MaxNumberLength) errors.Add($"Numărul facturii poate avea cel mult {MaxNumberLength} de caractere.");
        else if (NumberKey(number).Length == 0) errors.Add("Numărul facturii trebuie să conțină litere sau cifre.");
        if (input.Date is not { } date || date < StockMovementRules.EarliestDate) errors.Add(DateRequiredMessage);
        else if (date > (today ?? StockMovementRules.Today)) errors.Add("Data emiterii facturii nu poate fi în viitor.");
        return errors;
    }

    public static SupplierInvoiceInput Validated(SupplierInvoiceInput input, DateOnly? today = null)
    {
        var errors = Problems(input, today);
        if (errors.Count > 0) throw new SupplierInvoiceOperationException(string.Join(" ", errors));
        var number = TextNormalization.ForObjectNameOrCode(input.Number);
        return new SupplierInvoiceInput { SupplierId = input.SupplierId, Number = number, Date = input.Date, Source = SupplierInvoiceSources.Normalize(input.Source), EFacturaId = input.EFacturaId.All(char.IsAsciiDigit) && input.EFacturaId.Length <= 24 ? input.EFacturaId : "", PickupType = SupplierInvoicePickupTypes.Normalize(input.PickupType), CurrencyId = input.CurrencyId is > 0 ? input.CurrencyId : null };
    }

    public const string StaleMessage = "Factura a fost modificată sau ștearsă între timp. Actualizează lista și reia operația.";
    public static string DeleteBlockedMessage(int movementCount) =>
        $"Factura are {movementCount} {(movementCount == 1 ? "intrare" : "intrări")} în stoc și nu poate fi ștearsă.";

    // The same invoice as the one the user opened (the row has no version: number, date and supplier are compared).
    public static bool SameAs(SupplierInvoice a, SupplierInvoice b) =>
        a.Id == b.Id && a.SupplierId == b.SupplierId && a.Number == b.Number && a.Date == b.Date;

    public static IReadOnlyList<AuditChange> Changes(SupplierInvoice before, SupplierInvoice after) =>
    [
        new("Furnizor", before.SupplierName, after.SupplierName), new("Număr factură", before.Number, after.Number),
        new("Data emiterii", StockMovementRules.DisplayDate(before.Date), StockMovementRules.DisplayDate(after.Date))
    ];

    public static string Target(string supplierName, string number) => $"Factura {number} · {supplierName}";

    public static string Identification(SupplierInvoice invoice) => AuditDetails.Identification(
        ("Furnizor", invoice.SupplierName), ("Număr factură", invoice.Number), ("Data emiterii", StockMovementRules.DisplayDate(invoice.Date)), ("Tip preluare", SupplierInvoicePickupTypes.Name(invoice.PickupType)), ("Moneda", invoice.Currency.Length > 0 ? invoice.Currency : "—"));

    /// <summary>Who took the invoice and when, for the window of the invoice: "Preluată de utilizator la dd.MM.yyyy HH:mm".</summary>
    public static string TakenBy(SupplierInvoice invoice) => $"Preluată de {(string.IsNullOrWhiteSpace(invoice.CreatedBy) ? "—" : invoice.CreatedBy)} la {DateTime.SpecifyKind(invoice.CreatedUtc, DateTimeKind.Utc).ToLocalTime().ToString("dd.MM.yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture)}";
    public static string StorageDate(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
