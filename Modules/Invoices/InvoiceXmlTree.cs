using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace BlazorStoc.Services;

// One element (or attribute) of the example XML as the visual linking shows it. Path is written from the root element; LinePath is relative to the first
// invoice line (null outside the lines): the value paths of a line are relative to a line element.
public sealed record InvoiceXmlTreeNode(XObject Source, string Name, string Value, bool IsAttribute, string Path, string? LinePath, bool InLine,
    IReadOnlyList<InvoiceXmlTreeNode> Children, int SimilarSiblings);

// The template elements an XML file can be linked to, in the order shown to the user.
public sealed record InvoiceXmlTarget(string Id, string Label, bool Required, bool IsLine, bool IsContainer, string Help);

public static class InvoiceXmlTree
{
    public const int MaxNodes = 800;
    // With every repeated element shown (the whole file) the picture may be much larger.
    public const int MaxNodesAll = 12000;

    public static readonly IReadOnlyList<InvoiceXmlTarget> Targets =
    [
        new("number", "Numărul facturii", true, false, false, ""),
        new("date", "Data facturii", true, false, false, ""),
        new("supplierName", "Furnizorul (denumire)", false, false, false, ""),
        new("supplierCui", "CUI-ul furnizorului", false, false, false, ""),
        new("currency", "Moneda", false, false, false, ""),
        new("total", "Totalul facturii", false, false, false, ""),
        new("lines", "O linie de factură", true, true, true, "Alege elementul care se repetă pentru fiecare produs al facturii."),
        new("code", "Codul intern al furnizorului", false, true, false, "Codul pe care furnizorul îl dă produsului; poate fi diferit de codul de produs (de exemplu la GS), care poate fi scris în denumire."),
        new("name", "Denumirea produsului", false, true, false, ""),
        new("quantity", "Cantitatea", true, true, false, ""),
        new("unit", "Unitatea de măsură", false, true, false, ""),
        new("unitPrice", "Prețul unitar", false, true, false, ""),
        new("value", "Valoarea liniei", false, true, false, "")
    ];

    // The elements of the template followed by the fields of the user's own (their id is the id of the field).
    public static IReadOnlyList<InvoiceXmlTarget> TargetsOf(InvoiceXmlMapping mapping) =>
        mapping.CustomFields.Count == 0 ? Targets
            : [.. Targets, .. mapping.CustomFields.Select(field => new InvoiceXmlTarget(field.Id, field.Label.Trim().Length == 0 ? "Câmp propriu" : field.Label.Trim(), false, field.InLine, false,
                field.InLine ? "Câmp propriu din fiecare rând al tabelului de produse: se citește separat la fiecare produs (alege valoarea din interiorul unui produs)." : "Câmp propriu din partea de deasupra tabelului de produse: se citește o singură dată (alege o valoare din afara produselor)."))];

    // A new id for a field of the user's own (x1, x2 ...): the first one no field has.
    public static string NewCustomId(InvoiceXmlMapping mapping)
    {
        var number = 1;
        while (mapping.CustomFields.Any(field => field.Id == "x" + number)) number++;
        return "x" + number;
    }

    public static string PathOf(InvoiceXmlMapping mapping, string id) => mapping.CustomFields.FirstOrDefault(field => field.Id == id) is { } custom ? custom.Path : id switch
    {
        "number" => mapping.Number, "date" => mapping.Date, "supplierName" => mapping.SupplierName, "supplierCui" => mapping.SupplierCui, "currency" => mapping.Currency,
        "total" => mapping.Total, "lines" => mapping.Lines, "code" => mapping.Code, "name" => mapping.Name, "quantity" => mapping.Quantity, "unit" => mapping.Unit,
        "unitPrice" => mapping.UnitPrice, _ => mapping.Value
    };

    public static InvoiceXmlMapping With(InvoiceXmlMapping mapping, string id, string path) => mapping.CustomFields.Any(field => field.Id == id)
        ? mapping with { Custom = [.. mapping.CustomFields.Select(field => field.Id == id ? field with { Path = path } : field)] }
        : id switch
    {
        "number" => mapping with { Number = path }, "date" => mapping with { Date = path }, "supplierName" => mapping with { SupplierName = path },
        "supplierCui" => mapping with { SupplierCui = path }, "currency" => mapping with { Currency = path }, "total" => mapping with { Total = path },
        "lines" => mapping with { Lines = path }, "code" => mapping with { Code = path }, "name" => mapping with { Name = path },
        "quantity" => mapping with { Quantity = path }, "unit" => mapping with { Unit = path }, "unitPrice" => mapping with { UnitPrice = path },
        _ => mapping with { Value = path }
    };

    // The tree of the example file, with the first line element as the base of the line paths. Elements that repeat (the other lines, the other taxes) are shown once
    // and counted, so that the picture of one invoice stays small.
    // showAll: every repeated element is shown (every line of the invoice, every tax ...), not only the first of each; a value inside any line can be chosen for a line field.
    public static InvoiceXmlTreeNode? Build(XDocument document, InvoiceXmlMapping mapping, bool showAll = false)
    {
        var root = document.Root;
        if (root is null) return null;
        var all = InvoiceXmlReader.LineElements(document, mapping.Lines);
        var line = all.FirstOrDefault();
        var lines = showAll ? new HashSet<XElement>(all) : line is null ? [] : new HashSet<XElement> { line };
        var budget = showAll ? MaxNodesAll : MaxNodes;
        return Make(root, root, line, lines, showAll, null, false, ref budget, 1);
    }

    private static InvoiceXmlTreeNode Make(XElement element, XElement root, XElement? line, HashSet<XElement> lines, bool showAll, string? parentPath, bool parentInLine, ref int budget, int similar)
    {
        budget--;
        var isRoot = parentPath is null;
        var path = isRoot ? "" : (parentPath.Length == 0 ? "" : parentPath + "/") + element.Name.LocalName;
        var inLine = parentInLine || lines.Contains(element);
        var children = new List<InvoiceXmlTreeNode>();
        foreach (var attribute in element.Attributes().Where(item => !item.IsNamespaceDeclaration))
        {
            if (budget <= 0) break;
            budget--;
            children.Add(new InvoiceXmlTreeNode(attribute, "@" + attribute.Name.LocalName, attribute.Value.Trim(), true,
                (path.Length == 0 ? "" : path + "/") + "@" + attribute.Name.LocalName, LinePathOf(attribute, lines), inLine, [], 1));
        }
        foreach (var group in element.Elements().GroupBy(child => child.Name.LocalName))
        {
            var all = group.ToList();
            if (showAll)
            {
                foreach (var each in all)
                {
                    if (budget <= 0) break;
                    children.Add(Make(each, root, line, lines, showAll, path, inLine, ref budget, 1));
                }
                continue;
            }
            // Of repeated elements the first is shown; the line elements are the exception: the one that is the base of the paths comes first.
            var first = line is not null && all.Contains(line) ? line : all[0];
            if (budget <= 0) break;
            children.Add(Make(first, root, line, lines, showAll, path, inLine, ref budget, all.Count));
        }
        var text = element.HasElements ? "" : Regex.Replace(element.Value, @"\s+", " ").Trim();
        return new InvoiceXmlTreeNode(element, element.Name.LocalName, text, false, path, LinePathOf(element, lines), inLine, children, similar - 1);
    }

    // The path of a node relative to the line element it is inside (null when the node is not inside one).
    private static string? LinePathOf(XObject node, IReadOnlySet<XElement> lines)
    {
        if (lines.Count == 0) return null;
        var names = new List<string>();
        XObject? current = node;
        if (current is XAttribute attribute) { names.Add("@" + attribute.Name.LocalName); current = attribute.Parent; }
        while (current is XElement element && !lines.Contains(element))
        {
            names.Add(element.Name.LocalName);
            current = element.Parent;
        }
        if (current is not XElement found || !lines.Contains(found)) return null;
        names.Reverse();
        return names.Count == 0 ? "." : string.Join("/", names);
    }

    // A new link replaces the path; when the chosen path was already one of the alternatives it only goes first and the others stay.
    public static string Link(string? current, string chosen)
    {
        var alternatives = InvoiceXmlRules.Alternatives(current).ToList();
        if (!alternatives.Contains(chosen, StringComparer.Ordinal)) return chosen;
        alternatives.Remove(chosen);
        alternatives.Insert(0, chosen);
        return string.Join(" | ", alternatives);
    }

    // The node a target of the mapping reads from in the example file (null when its paths find nothing).
    public static IReadOnlyDictionary<string, XObject> Linked(XDocument document, InvoiceXmlMapping mapping)
    {
        var result = new Dictionary<string, XObject>();
        var root = document.Root;
        if (root is null) return result;
        var line = InvoiceXmlReader.LineElements(document, mapping.Lines).FirstOrDefault();
        foreach (var target in TargetsOf(mapping))
        {
            if (target.IsContainer) { if (line is not null) result[target.Id] = line; continue; }
            var context = target.IsLine ? line : root;
            if (context is null) continue;
            if (InvoiceXmlReader.ResolveNode(context, root, PathOf(mapping, target.Id)) is { } node) result[target.Id] = node;
        }
        return result;
    }
}
