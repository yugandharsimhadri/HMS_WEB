using SivayaanHMS.Core;
using SivayaanHMS.Data;
using static SivayaanHMS.Printing.Wpf;

namespace SivayaanHMS.Printing;

/// <summary>Diagnostic bill, ported line for line from the desktop's DiagnosticBillPrinter.cs.</summary>
public static class DiagnosticBillDocument
{
    public static byte[] Generate(
        DiagnosticBill bill, ClinicProfile clinic, DocumentTheme theme, bool isReprint = false)
    {
        var doc = new FlowDoc();

        AddClinicHeader(doc, clinic, theme, isReprint ? "DIAGNOSTIC BILL (DUPLICATE)" : "DIAGNOSTIC BILL");

        // Date and time sit side by side rather than one under the other.
        var head = NewTable(1, 1, 1);
        head.Rows.Add(IdentityRow(
            ("Bill No", bill.BillNo),
            ("Date", $"{bill.BillDate:dd/MM/yyyy}"),
            ("Time", $"{bill.BillDate:HH:mm}")));
        head.Rows.Add(IdentityRow(
            ("Patient", bill.PatientName),
            ("Patient No", bill.PatientNo),
            ("Status", bill.Status.ToString())));
        head.Rows.Add(IdentityRow(
            ("Payment", bill.AdmissionId is null ? bill.PaymentMode.ToString() : "IP bill")));
        doc.Add(head);
        doc.Add(Rule());

        var items = NewTable(3.6, 0.8, 1.0, 1.2);
        items.Rows.Add(Row(true, "TEST", "QTY", "PRICE", "AMOUNT"));

        // A package: one charged line, then what it includes, each marked so -
        // the tests at their list price for reference, and the consultation.
        if (bill.PackageId is not null)
        {
            items.Rows.Add(Row(false, $"Package: {bill.PackageName}", "1",
                bill.PackagePrice.ToString("0.00"), bill.PackagePrice.ToString("0.00")));
            foreach (var item in bill.Items.Where(i => i.InPackage))
                items.Rows.Add(Row(false, $"   {item.TestName}", "", "", "included"));
            if (bill.PackageIncludesConsultation)
                items.Rows.Add(Row(false,
                    "   Doctor consultation" + (bill.PackageValidUntil is { } until ? $" (use by {until:dd/MM/yyyy})" : ""),
                    "", "", "included"));
        }

        foreach (var item in bill.Items.Where(i => !i.InPackage))
            items.Rows.Add(Row(false, item.TestName, item.Quantity.ToString(),
                item.Price.ToString("0.00"), item.Amount.ToString("0.00")));

        doc.Add(items);
        doc.Add(Rule());

        var totals = NewTable(3, 0.2, 1.2);
        totals.Rows.Add(TotalRow("Total", bill.TotalAmount.ToString("0.00")));
        if (bill.Discount > 0)
            totals.Rows.Add(TotalRow(ConcessionLabel(bill.ConcessionReason), $"-{bill.Discount:0.00}"));
        doc.Add(totals);

        doc.Add(Text($"AMOUNT PAYABLE   ₹{bill.FinalAmount:0.00}", 13, Weight.Bold, align: Align.Right, topMargin: 1, role: SizeRole.Totals));
        doc.Add(Text(bill.AdmissionId is null ? $"Paid by {bill.PaymentMode}" : "Charged to the IP bill", 8, brush: Muted, align: Align.Right, role: SizeRole.Contact));
        doc.Add(Text(AmountInWords.Convert(bill.FinalAmount), 8, brush: Muted, align: Align.Right, topMargin: 3, role: SizeRole.Contact));

        if (!string.IsNullOrWhiteSpace(bill.Remarks))
            doc.Add(Text($"Remarks: {bill.Remarks}", 8, brush: Muted, topMargin: 3, role: SizeRole.Contact));

        doc.Add(Rule());

        // No test-specific footer field exists — the clinic's own, then the shared
        // Reports one, the same fallback the fee receipt uses.
        var footer = string.IsNullOrWhiteSpace(clinic.FooterText) ? theme.Footer : clinic.FooterText;
        if (!string.IsNullOrWhiteSpace(footer))
            doc.Add(Text(footer, 7.4, brush: Muted, align: Align.Center, topMargin: 6, role: SizeRole.Footer));

        if (isReprint)
            doc.Add(Text("DUPLICATE", 9, Weight.Bold, Muted, Align.Center, topMargin: 5));

        return doc.ToPdf(theme);
    }
}
