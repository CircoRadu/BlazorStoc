namespace BlazorStoc.Services;

/// <summary>An invoice file handed over to "Preluare factura".</summary>
/// <param name="MessageId">The e-Factura message it comes from (digits), empty when it does not come from the list of e-Factura.</param>
/// <param name="ExistingInvoiceId">The invoice already in the system that this one continues (partial take), or null.</param>
/// <param name="ForceNew">The user decided these are different invoices: the invoice is taken whole, as a new one, even when a similar number exists.</param>
public sealed record InvoiceHandoffFile(byte[] Content, string Name, string MessageId = "", int? ExistingInvoiceId = null, bool ForceNew = false);

/// <summary>An invoice file (XML or the ZIP of e-Factura) handed from another page to "Preluare factura" inside the same circuit (Setari -> ANAF -> E-Factura: a click on a listed invoice).
/// Kept in memory for the circuit of the user only; the pickup page takes it once when it opens.</summary>
public sealed class InvoiceHandoff
{
    private InvoiceHandoffFile? pending;
    public void Set(InvoiceHandoffFile file) => pending = file;
    public InvoiceHandoffFile? Take() { var value = pending; pending = null; return value; }
}
