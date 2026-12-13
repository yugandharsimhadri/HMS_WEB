using SivayaanHMS.Core;
using SivayaanHMS.Data;
using static SivayaanHMS.Printing.Wpf;

namespace SivayaanHMS.Printing;

/// <summary>
/// The bill for a lab order: what was ordered, the package if one was applied,
/// the discount and what was paid. The money used to print on the lab report
/// itself; the report is now clinical only, so the desk prints this instead.
/// Laid out like the diagnostic bill, so the two read the same.
/// </summary>
public static class LabReceiptDocument
{
    public static byte[] Generate(LabOrder order, ClinicProfile clinic, DocumentTheme theme, bool isReprint = false)
    {
        var doc = new FlowDoc();

        AddClinicHeader(doc, clinic, theme, isReprint ? "LAB RECEIPT (DUPLICATE)" : "LAB RECEIPT");

        var head = NewTable(1, 1, 1);
        head.Rows.Add(IdentityRow(
            ("Order No", order.OrderNo),
            ("Date", $"{order.OrderDate:dd/MM/yyyy}"),
            ("Time", $"{order.OrderDate:HH:mm}")));
        head.Rows.Add(IdentityRow(
            ("Patient", order.PatientName),
            ("Patient No", order.PatientNo),
            ("Referred By", string.IsNullOrWhiteSpace(order.ReferredBy) ? "-" : order.ReferredBy)));
        head.Rows.Add(IdentityRow(
            ("Payment", order.DentalCaseId is not null ? "Dental case bill"
                : order.DiagnosticBillId is not null ? $"Diagnostics bill {order.DiagnosticBillNo}"
                : order.AdmissionId is null
                ? order.PaymentMode + (string.IsNullOrWhiteSpace(order.TransactionNo) ? "" : $" ({order.TransactionNo})")
                : "IP bill")));
        doc.Add(head);
        doc.Add(Rule());

        var items = NewTable(4.4, 0.2, 1.2);
        items.Rows.Add(Row(true, "TEST", "", "AMOUNT"));

        if (!string.IsNullOrWhiteSpace(order.PackageName))
        {
            items.Rows.Add(Row(false, $"Package: {order.PackageName}", "", ""));
            if (order.PackageIncludesConsultation)
                items.Rows.Add(Row(false,
                    "   Doctor consultation" + (order.PackageValidUntil is { } until ? $" (use by {until:dd/MM/yyyy})" : ""),
                    "", "included"));
        }

        foreach (var report in order.Reports.Where(r => !r.IsDeleted).OrderBy(r => r.CreatedAt).ThenBy(r => r.ReportName))
            items.Rows.Add(Row(false, report.ReportName, "", report.Amount.ToString("0.00")));

        doc.Add(items);
        doc.Add(Rule());

        var totals = NewTable(3, 0.2, 1.2);
        totals.Rows.Add(TotalRow("Total", order.TotalAmount.ToString("0.00")));
        if (order.Discount > 0)
            totals.Rows.Add(TotalRow(string.IsNullOrWhiteSpace(order.PackageName) ? "Discount" : "Package discount", $"-{order.Discount:0.00}"));
        if (order.Concession > 0)
            totals.Rows.Add(TotalRow(ConcessionLabel(order.ConcessionReason), $"-{order.Concession:0.00}"));
        doc.Add(totals);

        doc.Add(Text(order.DentalCaseId is not null ? $"CHARGED TO DENTAL CASE   ₹{order.FinalAmount:0.00}"
                : order.DiagnosticBillId is not null ? $"PAID ON DIAGNOSTICS BILL {order.DiagnosticBillNo}   ₹{order.FinalAmount:0.00}"
                : order.AdmissionId is null ? $"AMOUNT PAID   ₹{order.FinalAmount:0.00}" : $"CHARGED TO IP BILL   ₹{order.FinalAmount:0.00}",
            13, Weight.Bold, align: Align.Right, topMargin: 1, role: SizeRole.Totals));
        doc.Add(Text(AmountInWords.Convert(order.FinalAmount), 8, brush: Muted, align: Align.Right, topMargin: 3, role: SizeRole.Contact));

        if (!string.IsNullOrWhiteSpace(order.Remarks))
            doc.Add(Text($"Remarks: {order.Remarks}", 8, brush: Muted, topMargin: 3, role: SizeRole.Contact));

        doc.Add(Rule());

        var footer = string.IsNullOrWhiteSpace(clinic.FooterText) ? theme.Footer : clinic.FooterText;
        if (!string.IsNullOrWhiteSpace(footer))
            doc.Add(Text(footer, 7.4, brush: Muted, align: Align.Center, topMargin: 6, role: SizeRole.Footer));

        if (isReprint)
            doc.Add(Text("DUPLICATE", 9, Weight.Bold, Muted, Align.Center, topMargin: 5));

        return doc.ToPdf(theme);
    }
}
