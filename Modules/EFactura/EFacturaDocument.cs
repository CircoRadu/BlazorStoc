using System.Globalization;
using System.Xml.Linq;

namespace BlazorStoc.Services;

// An e-Factura invoice (UBL 2.1, CIUS-RO) read for viewing, laid out like the PDF of ANAF ("RO eFactura"): seller, header, buyer, totals, the VAT breakdown, the lines and the notes.
// Read only from the XML already on the server: nothing is asked from ANAF. The names of the elements are the ones of the UBL standard; the file may or may not declare the namespaces,
// so elements are found by their local names.

public sealed record EFacturaParty(string Name, string TaxId, string TradeName, string RegistrationNumber, string LegalInfo, string Street, string City, string PostalCode, string Region, string Country,
    string ElectronicAddress, string ContactName, string Phone, string Email);

public sealed record EFacturaDocLine(string Number, string Name, string Description, string Code, string OriginCountry, string NetPrice, string Currency, string BaseQuantity, string Quantity, string Unit,
    string TaxPercent, string Amount, string Note);

public sealed record EFacturaTaxLine(string Category, string Percent, string Taxable, string Tax, string ExemptionCode, string ExemptionReason);

public sealed record EFacturaDocument(string Kind, string TypeCode, string Number, string IssueDate, string DueDate, string Currency, string TaxCurrency,
    EFacturaParty Seller, EFacturaParty Buyer, string LineTotal, string TaxExclusive, string TaxInclusive, string Allowance, string Charge, string Prepaid, string Rounding, string Payable, string TaxTotal,
    IReadOnlyList<EFacturaTaxLine> Taxes, IReadOnlyList<EFacturaDocLine> Lines, IReadOnlyList<string> Notes, IReadOnlyList<string> PaymentAccounts);

public static class EFacturaDocumentReader
{
    private static XElement? Child(XElement? element, string name) => element?.Elements().FirstOrDefault(item => item.Name.LocalName == name);

    private static XElement? Path(XElement? element, params string[] names)
    {
        foreach (var name in names) element = Child(element, name);
        return element;
    }

    private static string Text(XElement? element, params string[] names) => Path(element, names)?.Value.Trim() ?? "";

    private static string First(params string[] values) => values.FirstOrDefault(value => value.Length > 0) ?? "";

    /// <summary>The amounts are shown with two decimals, as ANAF's own PDF does; text that is not a number stays as it is.</summary>
    public static string Amount(string value) =>
        decimal.TryParse(value.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var number) ? number.ToString("0.00", CultureInfo.InvariantCulture) : value.Trim();

    public static string Date(string value) =>
        DateOnly.TryParseExact(value.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) : value.Trim();

    public static string KindOf(string rootName, string typeCode) => typeCode switch
    {
        "380" => "Factură",
        "381" => "Notă de credit",
        "384" => "Factură corectată",
        "389" => "Autofactură",
        "751" => "Informații factură pentru contabilizare",
        _ => rootName == "CreditNote" ? "Notă de credit" : "Factură"
    };

    private static EFacturaParty ReadParty(XElement? partyHolder)
    {
        var party = Child(partyHolder, "Party");
        var address = Child(party, "PostalAddress");
        var legal = Child(party, "PartyLegalEntity");
        var contact = Child(party, "Contact");
        return new EFacturaParty(
            Name: First(Text(legal, "RegistrationName"), Text(party, "PartyName", "Name")),
            TaxId: Text(party, "PartyTaxScheme", "CompanyID"),
            TradeName: Text(party, "PartyName", "Name"),
            RegistrationNumber: Text(legal, "CompanyID"),
            LegalInfo: Text(legal, "CompanyLegalForm"),
            Street: string.Join(", ", new[] { Text(address, "StreetName"), Text(address, "AdditionalStreetName") }.Where(item => item.Length > 0)),
            City: Text(address, "CityName"),
            PostalCode: Text(address, "PostalZone"),
            Region: Text(address, "CountrySubentity"),
            Country: Text(address, "Country", "IdentificationCode"),
            ElectronicAddress: Text(party, "EndpointID"),
            ContactName: Text(contact, "Name"),
            Phone: Text(contact, "Telephone"),
            Email: Text(contact, "ElectronicMail"));
    }

    public static EFacturaDocument Read(XDocument document)
    {
        var root = document.Root ?? throw new InvalidDataException("Fișierul nu este o factură.");
        var rootName = root.Name.LocalName;
        if (rootName is not ("Invoice" or "CreditNote")) throw new InvalidDataException("Fișierul nu este o factură UBL.");
        var typeCode = First(Text(root, "InvoiceTypeCode"), Text(root, "CreditNoteTypeCode"));
        var currency = Text(root, "DocumentCurrencyCode");
        var monetary = Child(root, "LegalMonetaryTotal");
        string Money(string name) => Text(monetary, name) is { Length: > 0 } value ? Amount(value) : "";

        var taxes = new List<EFacturaTaxLine>();
        foreach (var total in root.Elements().Where(item => item.Name.LocalName == "TaxTotal"))
            foreach (var subtotal in total.Elements().Where(item => item.Name.LocalName == "TaxSubtotal"))
                taxes.Add(new EFacturaTaxLine(Text(subtotal, "TaxCategory", "ID"), Text(subtotal, "TaxCategory", "Percent"), Amount(Text(subtotal, "TaxableAmount")), Amount(Text(subtotal, "TaxAmount")),
                    Text(subtotal, "TaxCategory", "TaxExemptionReasonCode"), Text(subtotal, "TaxCategory", "TaxExemptionReason")));
        var taxAmount = root.Elements().Where(item => item.Name.LocalName == "TaxTotal").Select(item => Text(item, "TaxAmount")).FirstOrDefault(value => value.Length > 0) ?? "";

        var lines = new List<EFacturaDocLine>();
        foreach (var line in root.Elements().Where(item => item.Name.LocalName is "InvoiceLine" or "CreditNoteLine"))
        {
            var quantity = Path(line, "InvoicedQuantity") ?? Path(line, "CreditedQuantity");
            var price = Child(line, "Price");
            var priceAmount = Child(price, "PriceAmount");
            var baseQuantity = Child(price, "BaseQuantity");
            var item = Child(line, "Item");
            lines.Add(new EFacturaDocLine(
                Number: Text(line, "ID"),
                Name: Text(item, "Name"),
                Description: Text(item, "Description"),
                Code: First(Text(item, "SellersItemIdentification", "ID"), Text(item, "StandardItemIdentification", "ID")),
                OriginCountry: Text(item, "OriginCountry", "IdentificationCode"),
                NetPrice: priceAmount?.Value.Trim() ?? "",
                Currency: (string?)priceAmount?.Attribute("currencyID") ?? currency,
                BaseQuantity: baseQuantity?.Value.Trim() ?? "",
                Quantity: quantity?.Value.Trim() ?? "",
                Unit: InvoiceUnitCodes.Display((string?)quantity?.Attribute("unitCode") ?? ""),
                TaxPercent: Text(item, "ClassifiedTaxCategory", "Percent"),
                Amount: Amount(Text(line, "LineExtensionAmount")),
                Note: Text(line, "Note")));
        }

        var accounts = root.Elements().Where(item => item.Name.LocalName == "PaymentMeans")
            .Select(item => Text(item, "PayeeFinancialAccount", "ID")).Where(value => value.Length > 0).Distinct().ToList();

        return new EFacturaDocument(KindOf(rootName, typeCode), typeCode, Text(root, "ID"), Date(Text(root, "IssueDate")), Date(Text(root, "DueDate")), currency, Text(root, "TaxCurrencyCode"),
            ReadParty(Child(root, "AccountingSupplierParty")), ReadParty(Child(root, "AccountingCustomerParty")),
            Money("LineExtensionAmount"), Money("TaxExclusiveAmount"), Money("TaxInclusiveAmount"), Money("AllowanceTotalAmount"), Money("ChargeTotalAmount"), Money("PrepaidAmount"), Money("PayableRoundingAmount"), Money("PayableAmount"),
            taxAmount.Length > 0 ? Amount(taxAmount) : "", taxes, lines, [.. root.Elements().Where(item => item.Name.LocalName == "Note").Select(item => item.Value.Trim()).Where(value => value.Length > 0)], accounts);
    }

    /// <summary>Reads the invoice from the bytes of the XML or of the ZIP of e-Factura (the invoice is the entry whose root is an invoice).</summary>
    public static EFacturaDocument Read(byte[] content)
    {
        var (xml, _) = InvoiceXmlReader.Unpack(content, "factura.xml");
        return Read(InvoiceXmlReader.Parse(xml));
    }
}
