using SivayaanHMS.Core;
using SivayaanHMS.Data;
using static SivayaanHMS.Printing.Wpf;

namespace SivayaanHMS.Printing;

/// <summary>
/// The dental case sheet: what the case is, the doctor's case notes, every sitting's
/// work done in order, the replacements fitted, and where the money stands. The
/// receipt is per payment; this is the whole case, for the file or the patient.
/// </summary>
public static class DentalCaseSheetDocument
{
    /// <param name="labOrders">Pathology tests ordered on this case. Results print only once
    /// the lab has verified them; until then the test shows where it has got to.</param>
    public static byte[] Generate(DentalCase c, Patient? patient, string? doctorName, ClinicProfile clinic, DocumentTheme theme,
        IReadOnlyList<LabOrder>? labOrders = null)
    {
        var doc = new FlowDoc();
        AddClinicHeader(doc, clinic, theme, "DENTAL CASE SHEET");

        var head = NewTable(1, 1, 1);
        head.Rows.Add(IdentityRow(
            ("Patient", c.PatientName),
            ("Patient No", patient?.PatientNo ?? "-"),
            ("Age / Sex", patient is null ? "-" : $"{patient.AgeText} / {patient.Gender}")));
        head.Rows.Add(IdentityRow(
            ("Treatment", c.ProcedureName ?? c.PackageName ?? "-"),
            ("Tooth", string.IsNullOrWhiteSpace(c.ToothNumber) ? "-" : c.ToothNumber),
            ("Doctor", doctorName ?? "-")));
        head.Rows.Add(IdentityRow(
            ("Started", $"{c.StartedOn:dd/MM/yyyy}"),
            ("Completed", c.CompletedOn is { } done ? $"{done:dd/MM/yyyy}" : "-"),
            ("Status", c.Status == DentalCaseStatus.InProgress ? "In progress" : c.Status.ToString())));
        doc.Add(head);
        doc.Add(Rule());

        // A case combining several procedures lists each with its teeth and price.
        var procedures = c.Procedures.Where(p => !p.IsDeleted).OrderBy(p => p.Sequence).ToList();
        if (procedures.Count > 1)
        {
            doc.Add(Text("Procedures", 10, Weight.Bold, role: SizeRole.Body));
            var lines = NewTable(3.2, 1.2, 1.2);
            lines.Rows.Add(Row(true, "PROCEDURE", "TEETH", "AMOUNT"));
            foreach (var p in procedures)
                lines.Rows.Add(Row(false, p.ProcedureName, string.IsNullOrWhiteSpace(p.Teeth) ? "-" : p.Teeth, p.Price.ToString("0.00")));
            doc.Add(lines);
            doc.Add(Rule());
        }

        if (!string.IsNullOrWhiteSpace(c.Notes))
        {
            doc.Add(Text("CASE NOTES", 7.6, Weight.SemiBold, Muted, role: SizeRole.Header));
            foreach (var line in c.Notes.Split('\n'))
                doc.Add(Text(line.TrimEnd(), 9, topMargin: 1, role: SizeRole.Body));
            doc.Add(Rule());
        }

        var sittings = c.Sittings.Where(s => !s.IsDeleted).OrderBy(s => s.SittingNumber).ToList();
        doc.Add(Text("Sittings", 10, Weight.Bold, role: SizeRole.Body));
        if (sittings.Count == 0)
            doc.Add(Text("No sittings recorded yet.", 9, brush: Muted, topMargin: 2, role: SizeRole.Body));
        else
        {
            // Date and work done first: the table helper right-aligns everything after the
            // second column, and the work done is text to be read, not a figure.
            var table = NewTable(1, 3.6, 0.7, 1.3, 1);
            table.Rows.Add(Row(true, "DATE", "WORK DONE", "SITTING", "ANAESTHESIA", "NEXT"));
            foreach (var s in sittings)
                table.Rows.Add(Row(false, $"{s.SittingDate:dd/MM/yyyy}",
                    string.IsNullOrWhiteSpace(s.WorkDone) ? "-" : s.WorkDone,
                    s.SittingNumber.ToString(),
                    s.AnesthesiaTypeName ?? "-",
                    s.NextSittingOn is { } next ? $"{next:dd/MM/yyyy}" : "-"));
            doc.Add(table);
        }

        var replacements = c.Replacements.Where(r => !r.IsDeleted).ToList();
        if (replacements.Count > 0)
        {
            doc.Add(Text("Replacements", 10, Weight.Bold, topMargin: 6, role: SizeRole.Body));
            var table = NewTable(3.2, 1, 0.6, 1.2);
            table.Rows.Add(Row(true, "ITEM", "UNIT COST", "QTY", "AMOUNT"));
            foreach (var r in replacements)
                table.Rows.Add(Row(false, r.Name, r.UnitCost.ToString("0.00"), r.Quantity.ToString(), r.Amount.ToString("0.00")));
            doc.Add(table);
        }

        var tests = (labOrders ?? []).Where(o => !o.IsDeleted).OrderBy(o => o.OrderDate).ToList();
        if (tests.Count > 0)
        {
            doc.Add(Text("Lab tests", 10, Weight.Bold, topMargin: 6, role: SizeRole.Body));
            var table = NewTable(1, 2.2, 1.4, 1.6);
            table.Rows.Add(Row(true, "DATE", "TEST", "RESULT", "RANGE"));
            foreach (var o in tests)
            {
                var verified = o.Status is LabOrderStatus.Verified or LabOrderStatus.Completed;
                foreach (var r in o.Reports.Where(r => !r.IsDeleted))
                {
                    var results = verified ? r.Results.Where(x => !x.IsDeleted).ToList() : [];
                    if (results.Count == 0)
                    {
                        table.Rows.Add(Row(false, $"{o.OrderDate:dd/MM/yyyy}", r.ReportName,
                            verified ? "-" : StatusText(o.Status), ""));
                        continue;
                    }
                    foreach (var x in results)
                        table.Rows.Add(Row(false, $"{o.OrderDate:dd/MM/yyyy}",
                            results.Count == 1 && x.AnalyteName == r.ReportName ? r.ReportName : $"{r.ReportName}: {x.AnalyteName}",
                            $"{x.ResultValue} {x.Units}".Trim() + (x.Flag == LabResultFlag.Normal ? "" : $" ({x.Flag})"),
                            string.IsNullOrWhiteSpace(x.ReferenceRangeDisplay) ? "-" : x.ReferenceRangeDisplay));
                }
            }
            doc.Add(table);
        }

        doc.Add(Rule());
        var totals = NewTable(3, 0.2, 1.2);
        totals.Rows.Add(TotalRow("Case cost", c.GrossCost.ToString("0.00")));
        if (c.Concession > 0)
            totals.Rows.Add(TotalRow(ConcessionLabel(c.ConcessionReason), $"-{c.Concession:0.00}"));
        totals.Rows.Add(TotalRow("Case total", c.TotalCost.ToString("0.00")));
        totals.Rows.Add(TotalRow("Paid to date", c.AmountPaid.ToString("0.00")));
        totals.Rows.Add(TotalRow("Balance", c.Balance.ToString("0.00")));
        doc.Add(totals);

        doc.Add(Text(doctorName ?? "", 9, Weight.Bold, align: Align.Right, topMargin: 24, role: SizeRole.Body));

        var footer = string.IsNullOrWhiteSpace(clinic.FooterText) ? theme.Footer : clinic.FooterText;
        if (!string.IsNullOrWhiteSpace(footer))
            doc.Add(Text(footer, 7.4, brush: Muted, align: Align.Center, topMargin: 6, role: SizeRole.Footer));

        return doc.ToPdf(theme);
    }

    private static string StatusText(LabOrderStatus s) => s switch
    {
        LabOrderStatus.Ordered => "Awaiting sample",
        LabOrderStatus.SampleCollected => "Sample collected",
        LabOrderStatus.ResultEntered => "Being checked",
        _ => s.ToString(),
    };
}
