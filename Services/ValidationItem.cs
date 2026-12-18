namespace BlazorStoc.Services;

/// <summary>One thing a form lacks, shown in the ValidationPopup: Group is the section of the form ("Factura", "Produsele facturii"; empty = no heading), Text what to do ("Alege furnizorul facturii.").</summary>
public sealed record ValidationItem(string Group, string Text);
