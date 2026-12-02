using System.Globalization;
using BlazorStoc.Services;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace BlazorStoc.Modules.Pontaj;

/// <summary>The properties of a print (and of a download) of generated sheets; every value is normalised, an unknown one falls back to the default.</summary>
public sealed record PontajPrintOptions(string Orientation, string Paper, string Margins, bool FitPage, string OffDays, int Copies, bool TallRows)
{
    public const string Portrait = "portret", Landscape = "peisaj";
    public const string A4 = "A4", A5 = "A5";
    public const string MarginsNormal = "normale", MarginsNarrow = "inguste", MarginsWide = "late";
    public const string OffYellow = "galben", OffGray = "gri", OffNone = "fara";
    public const int MaximumCopies = 10;

    public static PontajPrintOptions Default { get; } = new(Portrait, A4, MarginsNormal, true, OffYellow, 1, false);

    public static PontajPrintOptions From(string? orientation, string? paper, string? margins, bool? fitPage, string? offDays, int? copies, bool? tallRows) => new(
        orientation == Landscape ? Landscape : Portrait,
        paper == A5 ? A5 : A4,
        margins is MarginsNarrow or MarginsWide ? margins : MarginsNormal,
        fitPage ?? true,
        offDays is OffGray or OffNone ? offDays : OffYellow,
        Math.Clamp(copies ?? 1, 1, MaximumCopies),
        tallRows ?? false);

    /// <summary>One line for the journal: what the print was asked for.</summary>
    public string Describe() => $"{Orientation}, {Paper}, margini {Margins}, {(FitPage ? "potrivit pe pagină" : "scală 100%")}, zile libere: {OffDays}, {Copies} exemplar(e){(TallRows ? ", rânduri înalte" : "")}";
}

public interface IPontajSheetPdfWriter
{
    /// <summary>One PDF with the sheets in the given order, each repeated Copies times (every sheet keeps the firm it was generated with).</summary>
    byte[] Write(IReadOnlyList<PontajStoredSheet> sheets, PontajPrintOptions? options = null);
}

// One page per employee (more when the rows do not fit and the scale is 100%), in the form the firm signs (a model scanned on 02.12.2026): the firm, "<n>. Numele: <employee>", the month,
// and a table with the day, the arrival time and its signature, the departure time and its signature; the days off are coloured (yellow by default). Times and signatures are written by hand.
public sealed class PontajSheetPdfWriter : IPontajSheetPdfWriter
{
    private static readonly bool FontResolverReady = PdfFonts.EnsureResolver();
    private static readonly XSolidBrush Black = new(XColors.Black);
    private static readonly XSolidBrush YellowBrush = new(XColor.FromArgb(255, 255, 0));
    private static readonly XSolidBrush GrayBrush = new(XColor.FromArgb(225, 228, 227));
    private static readonly XPen Rule = new(XColors.Black, 0.6);

    public byte[] Write(IReadOnlyList<PontajStoredSheet> sheets, PontajPrintOptions? options = null)
    {
        _ = FontResolverReady;
        options ??= PontajPrintOptions.Default;
        using var document = new PdfDocument();
        foreach (var sheet in sheets)
            for (var copy = 0; copy < options.Copies; copy++) DrawSheet(document, sheet, options);
        if (document.PageCount == 0) document.AddPage();
        using var stream = new MemoryStream();
        document.Save(stream);
        return stream.ToArray();
    }

    private static void DrawSheet(PdfDocument document, PontajStoredSheet sheet, PontajPrintOptions options)
    {
        var ro = CultureInfo.GetCultureInfo("ro-RO");
        var k = options.Paper == PontajPrintOptions.A5 ? 0.72 : 1.0;                       // the type scales with the paper
        var margin = k * options.Margins switch { PontajPrintOptions.MarginsNarrow => 28.0, PontajPrintOptions.MarginsWide => 80.0, _ => 56.0 };
        var cellSize = 11 * k;
        var normal = new XFont(PdfFonts.FamilyName, cellSize, XFontStyleEx.Regular);
        var header = new XFont(PdfFonts.FamilyName, 11.5 * k, XFontStyleEx.Regular);
        var days = DateTime.DaysInMonth(sheet.Year, sheet.Month);
        var off = sheet.OffDays.ToHashSet();
        double[] share = [0.065, 0.18, 0.255, 0.2, 0.3];
        string[] heads = ["Ziua", "Ora sosire", "Semnatura", "Ora plecare", "Semnatura"];
        var preferred = (options.TallRows ? 25.0 : 19.0) * k;
        XGraphics? gfx = null;
        PdfPage? page = null;
        double width = 0, y = 0, rowHeight = preferred, bottom = 0;
        var columns = new double[5];

        void NewPage(bool first)
        {
            gfx?.Dispose();
            page = document.AddPage();
            page.Size = options.Paper == PontajPrintOptions.A5 ? PdfSharp.PageSize.A5 : PdfSharp.PageSize.A4;
            page.Orientation = options.Orientation == PontajPrintOptions.Landscape ? PdfSharp.PageOrientation.Landscape : PdfSharp.PageOrientation.Portrait;
            gfx = XGraphics.FromPdfPage(page);
            width = page.Width.Point - 2 * margin;
            bottom = page.Height.Point - margin;
            for (var index = 0; index < 5; index++) columns[index] = width * share[index];
            y = margin + 18 * k;
            if (first)
            {
                void Line(string text) { gfx.DrawString(text, header, Black, new XRect(margin, y, width, preferred), XStringFormats.TopLeft); y += preferred + 10 * k; }
                Line(sheet.CompanyName);
                Line($"{(sheet.Number > 0 ? sheet.Number + ". " : "")}Numele: {sheet.EmployeeName.ToUpper(ro)}");
                Line($"{PontajRules.MonthName(sheet.Month).ToUpper(ro)} {sheet.Year}");
                // At 100% the rows keep their height and the table continues on the next page; fitted, the rows shrink until the whole month is on this page.
                rowHeight = options.FitPage ? Math.Min(preferred, (bottom - y) / (days + 1)) : preferred;
                // A fitted (shrunk) row gets a smaller type, so the text keeps clear of the lines.
                if (rowHeight < cellSize * 1.7) { cellSize = Math.Max(6, rowHeight / 1.7); normal = new XFont(PdfFonts.FamilyName, cellSize, XFontStyleEx.Regular); }
            }
        }

        double tableTop = 0;
        void CloseTable()
        {
            var x = margin;
            foreach (var column in columns) { gfx!.DrawLine(Rule, x, tableTop, x, y); x += column; }
            gfx!.DrawLine(Rule, x, tableTop, x, y);
        }

        void Row(string[] cells, bool shade)
        {
            if (shade && options.OffDays != PontajPrintOptions.OffNone) gfx!.DrawRectangle(options.OffDays == PontajPrintOptions.OffGray ? GrayBrush : YellowBrush, margin, y, width, rowHeight);
            var x = margin;
            for (var index = 0; index < columns.Length; index++)
            {
                if (cells[index].Length > 0) gfx!.DrawString(cells[index], normal, Black, new XRect(x + 3 * k, y + Math.Max(0.5, (rowHeight - cellSize * 1.2) / 2), columns[index] - 6 * k, rowHeight), XStringFormats.TopLeft);
                x += columns[index];
            }
            gfx!.DrawLine(Rule, margin, y + rowHeight, margin + width, y + rowHeight);
            y += rowHeight;
        }

        void Head()
        {
            tableTop = y;
            gfx!.DrawLine(Rule, margin, y, margin + width, y);
            Row(heads, false);
        }

        NewPage(true);
        Head();
        for (var day = 1; day <= days; day++)
        {
            if (y + rowHeight > bottom + 0.5) { CloseTable(); NewPage(false); Head(); }
            Row([day.ToString("00", CultureInfo.InvariantCulture), "", "", "", ""], off.Contains(day));
        }
        CloseTable();
        gfx?.Dispose();
    }
}
