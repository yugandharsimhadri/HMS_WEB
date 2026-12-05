using SivayaanHMS.Core;
using SivayaanHMS.Data;
using static SivayaanHMS.Printing.Wpf;

namespace SivayaanHMS.Printing;

/// <summary>
/// The antenatal card: due date, background, risk flags, the checklist and every
/// visit, for the patient to carry. Printed by anyone; the confidential details
/// are already left out of the chart when a non-doctor prints it, and the
/// abortion count is then left off the G / P / L line rather than shown blank.
/// Shows only what was recorded; there is no foetal-sex field to print.
/// </summary>
public static class AntenatalCardDocument
{
    public static byte[] Generate(GynecChart chart, PregnancyView pregnancy, ClinicProfile clinic, DocumentTheme theme)
    {
        var doc = new FlowDoc();
        AddClinicHeader(doc, clinic, theme, "ANTENATAL CARD");

        var p = chart.Profile;
        string D(DateTime? d) => d is { } x ? $"{x:dd/MM/yyyy}" : "-";
        string N(int? n) => n?.ToString() ?? "-";

        var head = NewTable(1, 1, 1);
        head.Rows.Add(IdentityRow(("Patient", chart.PatientName), ("Patient No", chart.PatientNo), ("Age", chart.AgeText)));
        head.Rows.Add(IdentityRow(
            ("LMP", D(pregnancy.Lmp)),
            ("Due date (EDD)", D(pregnancy.Edd) + (pregnancy.ScanEdd is null ? "" : " (scan)")),
            ("Weeks today", pregnancy.GestationalWeeks is { } w ? $"{w}w {pregnancy.GestationalDays}d" : "-")));
        head.Rows.Add(IdentityRow(
            chart.Restricted
                ? ("G / P / L", $"{N(p?.Gravida)} / {N(p?.Para)} / {N(p?.Living)}")
                : ("G / P / L / A", $"{N(p?.Gravida)} / {N(p?.Para)} / {N(p?.Living)} / {N(p?.Abortions)}"),
            ("Previous caesareans", N(p?.PreviousCaesareans)),
            ("Rh", p?.RhNegative switch { true => "Negative", false => "Positive", _ => "-" })));
        doc.Add(head);

        var risks = pregnancy.RiskFlags.ToList();
        if (!string.IsNullOrWhiteSpace(pregnancy.RiskNotes)) risks.Add(pregnancy.RiskNotes!);
        if (risks.Count > 0)
            doc.Add(Text("Watch: " + string.Join(" · ", risks), 9, Weight.SemiBold, topMargin: 4, role: SizeRole.Body));
        doc.Add(Rule());

        doc.Add(Text("Checklist", 10, Weight.Bold, role: SizeRole.Body));
        var list = NewTable(3.4, 1.4, 0.8);
        list.Rows.Add(Row(true, "ITEM", "DUE", "DONE"));
        foreach (var m in pregnancy.Milestones)
            list.Rows.Add(Row(false, m.Label,
                m.From is { } f ? $"{f:dd/MM} - {m.To:dd/MM/yyyy}" : $"weeks {m.FromWeek}-{m.ToWeek}",
                m.Done ? "Yes" : ""));
        doc.Add(list);
        doc.Add(Rule());

        doc.Add(Text("Visits", 10, Weight.Bold, role: SizeRole.Body));
        var visits = NewTable(1, 0.7, 0.7, 0.9, 0.7, 0.6, 0.6, 1.0);
        visits.Rows.Add(Row(true, "DATE", "WEEKS", "WT KG", "BP", "FH CM", "FHR", "HB", "NEXT"));
        foreach (var v in pregnancy.Visits.OrderBy(v => v.VisitedOn))
            visits.Rows.Add(Row(false, $"{v.VisitedOn:dd/MM/yyyy}", v.GestationalAge ?? "-",
                v.WeightKg?.ToString("0.#") ?? "-", v.BloodPressure ?? "-", v.FundalHeightCm?.ToString("0.#") ?? "-",
                v.FetalHeartRate?.ToString() ?? "-", v.HbGdl?.ToString("0.#") ?? "-", D(v.NextVisitOn)));
        doc.Add(visits);
        if (pregnancy.Visits.Count == 0)
            doc.Add(Text("No visits recorded yet.", 9, brush: Muted, topMargin: 4, role: SizeRole.Body));

        // The doctor's case notes: each visit's notes in date order, then the background
        // history and notes. A chart printed by a non-doctor carries none of these - they
        // are removed from it before it gets here - so nothing confidential prints for them.
        var visitNotes = pregnancy.Visits.Where(v => !string.IsNullOrWhiteSpace(v.Notes)).OrderBy(v => v.VisitedOn).ToList();
        if (visitNotes.Count > 0 || !string.IsNullOrWhiteSpace(p?.PastHistory) || !string.IsNullOrWhiteSpace(p?.Notes))
        {
            doc.Add(Rule());
            doc.Add(Text("Case notes", 10, Weight.Bold, role: SizeRole.Body));
            foreach (var v in visitNotes)
                doc.Add(LabelValueText($"{v.VisitedOn:dd/MM/yyyy}" + (v.GestationalAge is { } ga ? $" ({ga})" : ""),
                    v.Notes!.Trim(), 8.5, topMargin: 2, role: SizeRole.Body));
            if (!string.IsNullOrWhiteSpace(p?.PastHistory))
                doc.Add(LabelValueText("Past history", p.PastHistory.Trim(), 8.5, topMargin: 4, role: SizeRole.Body));
            if (!string.IsNullOrWhiteSpace(p?.Notes))
                doc.Add(LabelValueText("Notes", p.Notes.Trim(), 8.5, topMargin: 2, role: SizeRole.Body));
        }

        if (pregnancy.NextVisitOn is { } next)
            doc.Add(Text($"Next visit: {next:dd MMM yyyy}", 10, Weight.SemiBold, topMargin: 6, role: SizeRole.Body));

        doc.Add(Rule());
        var footer = string.IsNullOrWhiteSpace(clinic.FooterText) ? theme.Footer : clinic.FooterText;
        if (!string.IsNullOrWhiteSpace(footer))
            doc.Add(Text(footer, 7.4, brush: Muted, align: Align.Center, topMargin: 6, role: SizeRole.Footer));

        return doc.ToPdf(theme);
    }
}
