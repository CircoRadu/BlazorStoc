using System.Globalization;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace BlazorStoc.Services;

// The invoice of e-Factura as a PDF (print / save from the viewer), laid out like the PDF of ANAF ("RO eFactura"): seller, header, buyer, totals, the VAT breakdown, the lines and the notes.
// Same embedded font (Romanian diacritics) and PdfSharp drawing as the other PDFs of the application. Nothing is stored: the PDF is made from the XML kept on the server at each request.
public static class EFacturaPdfWriter
{
    private const double Margin = 36, Line = 13;
    private static readonly bool FontResolverReady = PdfFonts.EnsureResolver();
    private static readonly XFont Normal = new(PdfFonts.FamilyName, 9, XFontStyleEx.Regular);
    private static readonly XFont Bold = new(PdfFonts.FamilyName, 9, XFontStyleEx.Bold);
    private static readonly XFont Small = new(PdfFonts.FamilyName, 8, XFontStyleEx.Regular);
    private static readonly XFont SmallBold = new(PdfFonts.FamilyName, 8, XFontStyleEx.Bold);
    private static readonly XFont Title = new(PdfFonts.FamilyName, 16, XFontStyleEx.Bold);
    private static readonly XSolidBrush Black = new(XColors.Black);
    private static readonly XPen Rule = new(XColors.Black, 0.75);

    private static string SafeName(string text) => new string(text.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_').ToArray()).Trim('_');

    // The legal form (SRL, S.R.L., SA, S.A.) is left out of the seller's name used in file names.
    private static string SellerName(EFacturaDocument document) => SafeName(System.Text.RegularExpressions.Regex.Replace(document.Seller.Name, @"(?<![\p{L}\p{N}])(S\.?\s?R\.?\s?L\.?(-D)?|S\.?\s?A\.?)(?![\p{L}\p{N}])", " ", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim());

    // "factura-<furnizor>-<numar>.pdf": the seller's name comes before the invoice number (letters and digits, the rest as _).
    public static string FileName(EFacturaDocument document)
    {
        var seller = SellerName(document);
        return "factura-" + (seller.Length > 0 ? seller + "-" : "") + SafeName(document.Number.Length > 0 ? document.Number : "efactura") + ".pdf";
    }

    // "efactura-<numar>-<data>-<furnizor>.zip" (the date as dd.MM.yyyy): the name of the downloaded ZIP; the parts the invoice does not give are left out.
    public static string ZipFileName(EFacturaDocument document)
    {
        var date = new string(document.IssueDate.Where(c => char.IsDigit(c) || c is '.' or '-').ToArray()).Trim('.', '-');
        return string.Join("-", new[] { "efactura", SafeName(document.Number), date, SellerName(document) }.Where(part => part.Length > 0)) + ".zip";
    }

    public static byte[] Write(EFacturaDocument doc)
    {
        _ = FontResolverReady;
        using var pdf = new PdfDocument();
        PdfPage page = null!;
        XGraphics gfx = null!;
        double y = 0, width = 0, bottom = 0;
        var pageNumber = 0;

        void NewPage()
        {
            gfx?.Dispose();
            page = pdf.AddPage();
            page.Size = PdfSharp.PageSize.A4;
            gfx = XGraphics.FromPdfPage(page);
            width = page.Width.Point - 2 * Margin;
            bottom = page.Height.Point - Margin - 14;
            y = Margin;
            pageNumber++;
        }
        void Text(string text, double x, double top, double w, XFont font, XStringFormat? format = null) =>
            gfx.DrawString(text, font, Black, new XRect(x, top, w, Line), format ?? XStringFormats.TopLeft);
        List<string> Wrap(string text, XFont font, double maxWidth)
        {
            var lines = new List<string>();
            var current = "";
            foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var candidate = current.Length == 0 ? word : current + " " + word;
                if (current.Length > 0 && gfx.MeasureString(candidate, font).Width > maxWidth) { lines.Add(current); current = word; }
                else current = candidate;
            }
            if (current.Length > 0 || lines.Count == 0) lines.Add(current);
            return lines;
        }
        void EnsureRoom(double height) { if (y + height > bottom) NewPage(); }

        // Label: value pairs of a party or of the header; the empty ones are left out. Returns the height used.
        double Pairs(IEnumerable<(string Label, string Value)> pairs, double x, double top, double w)
        {
            var at = top;
            foreach (var (label, value) in pairs.Where(item => item.Value.Length > 0))
            {
                Text(label, x, at, 95, Bold);
                var lines = Wrap(value, Normal, w - 100);
                foreach (var line in lines) { Text(line, x + 100, at, w - 100, Normal); at += Line; }
            }
            return at - top;
        }

        NewPage();
        Text("RO eFactura", Margin, y, width, Title, XStringFormats.TopCenter);
        y += 26;
        var half = (width - 20) / 2;
        Text("VÂNZĂTOR", Margin, y, half, Bold);
        Text("CUMPĂRĂTOR", Margin + half + 20, y, half, Bold);
        y += Line + 2;
        var seller = doc.Seller; var buyer = doc.Buyer;
        var left = Pairs([("Denumire", seller.Name), ("Nr. înregistrare fiscală", seller.TaxId), ("Nume", seller.TradeName), ("Nr. înregistrare", seller.RegistrationNumber), ("Informații juridice", seller.LegalInfo), ("Strada", seller.Street), ("Oraș", seller.City), ("Cod", seller.PostalCode), ("Regiune", seller.Region), ("Țara", seller.Country), ("Adresa electronică", seller.ElectronicAddress), ("Persoana de contact", seller.ContactName), ("Telefon", seller.Phone), ("E-mail", seller.Email)], Margin, y, half);
        var right = Pairs([("Denumire", buyer.Name), ("Identificator", buyer.TaxId), ("Nume", buyer.TradeName), ("Nr. înregistrare", buyer.RegistrationNumber), ("Informații juridice", buyer.LegalInfo), ("Strada", buyer.Street), ("Oraș", buyer.City), ("Cod", buyer.PostalCode), ("Regiune", buyer.Region), ("Țara", buyer.Country), ("Adresa electronică", buyer.ElectronicAddress), ("Persoana de contact", buyer.ContactName), ("Telefon", buyer.Phone), ("E-mail", buyer.Email)], Margin + half + 20, y, half);
        y += Math.Max(left, right) + 8;
        var header = Pairs([("Nr. factură", doc.Number), ("Codul tipului", (doc.TypeCode + " " + doc.Kind).Trim()), ("Data emitere", doc.IssueDate), ("Data scadență", doc.DueDate), ("Moneda facturii", doc.Currency), ("Moneda contabilizare", doc.TaxCurrency)], Margin, y, half);
        y += header + 8;

        // Totals
        EnsureRoom(70);
        gfx.DrawLine(Rule, Margin, y, Margin + width, y); y += 3;
        var totals = new (string Label, string Value)[] { ("Total net", doc.LineTotal), ("Valoare totală fără TVA", doc.TaxExclusive), ("Valoare totală cu TVA", doc.TaxInclusive), ("Total deduceri", doc.Allowance), ("Total taxe suplimentare", doc.Charge), ("Suma plătită", doc.Prepaid), ("Valoare de rotunjire", doc.Rounding) }.Where(item => item.Value.Length > 0).ToList();
        foreach (var (label, value) in totals) { Text(label, Margin, y, width - 90, Normal); Text(value + " " + doc.Currency, Margin, y, width, Normal, XStringFormats.TopRight); y += Line; }
        gfx.DrawLine(Rule, Margin, y + 1, Margin + width, y + 1); y += 4;
        Text("TOTAL PLATĂ", Margin, y, width - 90, Bold); Text(doc.Payable + " " + doc.Currency, Margin, y, width, Bold, XStringFormats.TopRight); y += Line + 2;
        if (doc.TaxTotal.Length > 0) { Text("TOTAL TVA", Margin, y, width - 90, Bold); Text(doc.TaxTotal + " " + doc.Currency, Margin, y, width, Bold, XStringFormats.TopRight); y += Line + 6; }

        // VAT breakdown
        if (doc.Taxes.Count > 0)
        {
            EnsureRoom(40);
            Text("DETALIEREA TVA", Margin, y, width, Bold); y += Line + 2;
            double[] vx = [0, 70, 120, 220, 320];
            string[] vh = ["Cod categorie", "Cota TVA", "Baza de calcul", "Valoare TVA", "Motiv scutire"];
            for (var i = 0; i < vh.Length; i++) Text(vh[i], Margin + vx[i], y, 100, SmallBold);
            y += Line; gfx.DrawLine(Rule, Margin, y, Margin + width, y); y += 2;
            foreach (var tax in doc.Taxes)
            {
                EnsureRoom(Line * 2);
                Text(tax.Category, Margin + vx[0], y, 70, Small); Text(tax.Percent, Margin + vx[1], y, 50, Small); Text(tax.Taxable, Margin + vx[2], y, 100, Small); Text(tax.Tax, Margin + vx[3], y, 100, Small);
                var reason = (tax.ExemptionCode + " " + tax.ExemptionReason).Trim();
                var reasonLines = Wrap(reason, Small, width - vx[4]);
                foreach (var line in reasonLines) { Text(line, Margin + vx[4], y, width - vx[4], Small); y += Line; }
                if (reasonLines.Count == 0 || reason.Length == 0) y += Line;
            }
            y += 6;
        }

        // Lines
        EnsureRoom(50);
        double[] cx = [0, 22, 245, 275, 325, 385, 420];   // line, name, unit, quantity, net price, VAT %, amount (right aligned to the edge)
        void LineHeader()
        {
            string[] h = ["Linia", "Nume articol / descriere", "UM", "Cantitate", "Preț net", "TVA %", "Valoare netă"];
            for (var i = 0; i < h.Length; i++) Text(h[i], Margin + cx[i], y, i == 6 ? width - cx[6] : 90, SmallBold, i == 6 ? XStringFormats.TopRight : XStringFormats.TopLeft);
            y += Line; gfx.DrawLine(Rule, Margin, y, Margin + width, y); y += 2;
        }
        Text("LINII", Margin, y, width, Bold); y += Line + 2;
        LineHeader();
        foreach (var item in doc.Lines)
        {
            var nameText = (item.Code.Length > 0 ? item.Code + " · " : "") + item.Name + (item.Description.Length > 0 && item.Description != item.Name ? " — " + item.Description : "");
            var nameLines = Wrap(nameText, Small, cx[2] - cx[1] - 6);
            var extra = item.Note.Length > 0 ? Wrap("Notă: " + item.Note, Small, cx[2] - cx[1] - 6) : [];
            var height = (nameLines.Count + extra.Count) * Line + 4;
            if (y + height > bottom) { NewPage(); LineHeader(); }
            Text(item.Number, Margin + cx[0], y, 22, Small);
            var at = y;
            foreach (var line in nameLines.Concat(extra)) { Text(line, Margin + cx[1], at, cx[2] - cx[1] - 4, Small); at += Line; }
            Text(item.Unit, Margin + cx[2], y, 50, Small); Text(item.Quantity, Margin + cx[3], y, 50, Small); Text(item.NetPrice, Margin + cx[4], y, 58, Small); Text(item.TaxPercent, Margin + cx[5], y, 35, Small);
            Text(item.Amount, Margin + cx[6], y, width - cx[6], Small, XStringFormats.TopRight);
            y += height;
            gfx.DrawLine(new XPen(XColors.LightGray, 0.5), Margin, y - 2, Margin + width, y - 2);
        }
        y += 6;

        // Notes and payment account
        foreach (var note in doc.Notes.Select(item => "Notă: " + item).Concat(doc.PaymentAccounts.Count > 0 ? ["Cont pentru plată: " + string.Join(", ", doc.PaymentAccounts)] : []))
            foreach (var line in Wrap(note, Normal, width)) { EnsureRoom(Line); Text(line, Margin, y, width, Normal); y += Line; }

        gfx.Dispose();
        // Page numbers
        for (var i = 0; i < pdf.PageCount; i++)
        {
            using var g = XGraphics.FromPdfPage(pdf.Pages[i], XGraphicsPdfPageOptions.Append);
            g.DrawString($"Pagina {i + 1} din {pdf.PageCount}", Small, Black, new XRect(Margin, pdf.Pages[i].Height.Point - Margin - 6, width, Line), XStringFormats.TopCenter);
        }
        using var stream = new MemoryStream();
        pdf.Save(stream, false);
        return stream.ToArray();
    }
}
