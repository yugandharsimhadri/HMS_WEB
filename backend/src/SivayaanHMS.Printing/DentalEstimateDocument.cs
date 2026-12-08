using SivayaanHMS.Core;
using SivayaanHMS.Data;
using static SivayaanHMS.Printing.Wpf;

namespace SivayaanHMS.Printing;

/// <summary>
/// The treatment estimate handed to the patient: each procedure, the teeth, the price quoted,
/// and the total - what they take home to think over before saying yes.
/// </summary>
public static class DentalEstimateDocument
{
    public static byte[] Generate(DentalTreatmentPlan plan, Patient? patient, string? doctorName, ClinicProfile clinic, DocumentTheme theme)
    {
        var doc = new FlowDoc();
        AddClinicHeader(doc, clinic, theme, "TREATMENT ESTIMATE");

        var head = NewTable(1, 1, 1);
        head.Rows.Add(IdentityRow(
            ("Patient", plan.PatientName),
            ("Patient No", patient?.PatientNo ?? "-"),
            ("Age / Sex", patient is null ? "-" : $"{patient.AgeText} / {patient.Gender}")));
        head.Rows.Add(IdentityRow(
            ("Plan", plan.Title),
            ("Date", $"{plan.CreatedOn:dd/MM/yyyy}"),
            ("Doctor", doctorName ?? "-")));
        doc.Add(head);
        doc.Add(Rule());

        var items = plan.Items.Where(i => !i.IsDeleted).OrderBy(i => i.Sequence).ToList();
        var table = NewTable(0.4, 3.2, 1.2, 1.2);
        table.Rows.Add(Row(true, "#", "TREATMENT", "TEETH", "AMOUNT"));
        var n = 0;
        foreach (var i in items)
            table.Rows.Add(Row(false, (++n).ToString(),
                string.IsNullOrWhiteSpace(i.Notes) ? i.ProcedureName : $"{i.ProcedureName} - {i.Notes}",
                string.IsNullOrWhiteSpace(i.Teeth) ? "-" : i.Teeth,
                i.Price.ToString("0.00")));
        doc.Add(table);

        doc.Add(Rule());
        var totals = NewTable(3, 0.2, 1.2);
        totals.Rows.Add(TotalRow("Estimated total", plan.Total.ToString("0.00")));
        doc.Add(totals);

        if (!string.IsNullOrWhiteSpace(plan.Notes))
        {
            doc.Add(Text("NOTES", 7.6, Weight.SemiBold, Muted, topMargin: 6, role: SizeRole.Header));
            foreach (var line in plan.Notes.Split('\n'))
                doc.Add(Text(line.TrimEnd(), 9, topMargin: 1, role: SizeRole.Body));
        }

        doc.Add(Text("This is an estimate. The final amount may change if the treatment needed changes once work begins; " +
                     "anything extra is discussed with you first. Lab-made items (crowns, bridges, dentures) are charged as quoted.",
            8, brush: Muted, topMargin: 8, role: SizeRole.Body));

        doc.Add(Text(doctorName ?? "", 9, Weight.Bold, align: Align.Right, topMargin: 24, role: SizeRole.Body));

        var footer = string.IsNullOrWhiteSpace(clinic.FooterText) ? theme.Footer : clinic.FooterText;
        if (!string.IsNullOrWhiteSpace(footer))
            doc.Add(Text(footer, 7.4, brush: Muted, align: Align.Center, topMargin: 6, role: SizeRole.Footer));

        return doc.ToPdf(theme);
    }
}
