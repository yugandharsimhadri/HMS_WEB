using SivayaanHMS.Core;
using SivayaanHMS.Data;
using static SivayaanHMS.Printing.Wpf;

namespace SivayaanHMS.Printing;

/// <summary>
/// OPD prescription slip, ported from the desktop's PrescriptionPrinter.cs —
/// boxed clinic header, identity grid, Rx table, follow-up. Body text runs two
/// points larger than the pharmacy bill and the diagnostic bill print at, by
/// request; every size below is the document's original size plus that same +2.
///
/// Where this deliberately differs from the desktop, each at the clinic's
/// request or because this system holds data the desktop does not:
/// <list type="bullet">
/// <item><b>No Visit No, Patient No or Token</b> in the identity grid. The
/// desktop still prints all three; the clinic asked for them off this slip, and
/// for the doctor's registration number to take their place. The registration
/// therefore has its own cell and is no longer repeated in the credentials line.</item>
/// <item><b>Height, heart rate and SpO₂</b> after the vitals the desktop prints
/// (weight, blood pressure, temperature). The desktop has nowhere to record
/// them; here a clinician may have, and dropping them from the paper would lose
/// what they entered.</item>
/// </list>
/// </summary>
public static class PrescriptionDocument
{
    private const double SizeDelta = 2;

    /// <summary>Lines in each area of the before-consultation slip. Together
    /// with the fields they must fill A4 down to the signature, no more - the
    /// tests fail if the slip spills onto a second sheet.</summary>
    private const int ComplaintLines = 3;
    private const int RxLines = 13;

    /// <summary>Lines left when the consultation was recorded but prescribed
    /// nothing - room to add a drug by hand, on a page already part full.</summary>
    private const int LinesAfterConsultation = 5;

    public static byte[] Generate(Visit visit, ClinicProfile clinic, DocumentTheme theme)
    {
        var doc = new FlowDoc();

        AddClinicHeader(doc, clinic, theme, null);

        doc.Add(Text(visit.Doctor.Name, 10 + SizeDelta, Weight.SemiBold, align: Align.Center));

        if (!string.IsNullOrWhiteSpace(visit.Doctor.Speciality))
            doc.Add(Text(visit.Doctor.Speciality!, 8 + SizeDelta, brush: Muted, align: Align.Center, role: SizeRole.Contact));

        // Date and time side by side; the patient in row 2; the doctor, their
        // speciality and registration in row 3.
        var grid = NewTable(1, 1, 1);
        grid.Rows.Add(IdentityRow(SizeDelta,
            ("Date", $"{visit.ScheduledOn:dd/MM/yyyy}"),
            ("Time", $"{visit.ScheduledOn:hh\\:mm tt}")));
        grid.Rows.Add(IdentityRow(SizeDelta,
            ("Patient", visit.Patient.Name),
            ("Age / Sex", $"{visit.Patient.AgeText} / {visit.Patient.Gender}")));
        grid.Rows.Add(IdentityRow(SizeDelta,
            ("Doctor", visit.Doctor.Name),
            ("Speciality", visit.Doctor.Speciality ?? ""),
            ("Reg. No", visit.Doctor.RegistrationNo ?? "—")));
        doc.Add(grid);
        doc.Add(Rule());

        // Everything above this line is the letterhead and the identity grid and
        // is the same on every slip. Everything below depends on whether the
        // consultation has happened yet.
        if (IsBlankSlip(visit))
        {
            AddBlankBody(doc, visit);
            AddFooter(doc, visit, clinic, theme);
            return doc.ToPdf(theme);
        }

        var vitals = new List<string>();
        if (visit.WeightKg is { } w) vitals.Add($"Wt {w:0.#} kg");
        if (!string.IsNullOrWhiteSpace(visit.BloodPressure)) vitals.Add($"BP {visit.BloodPressure}");
        if (visit.TemperatureF is { } t) vitals.Add($"Temp {t:0.#} °F");
        if (visit.HeightCm is { } h) vitals.Add($"Ht {h:0.#} cm");
        if (visit.HeartRateBpm is { } hr) vitals.Add($"HR {hr}/min");
        if (visit.Spo2Percent is { } spo2) vitals.Add($"SpO₂ {spo2}%");
        if (vitals.Count > 0)
            doc.Add(Text(string.Join("   ·   ", vitals), 8 + SizeDelta, brush: Muted, role: SizeRole.Contact));

        if (!string.IsNullOrWhiteSpace(visit.Complaint))
            doc.Add(LabelValueText("Complaint", visit.Complaint, 8.5 + SizeDelta, topMargin: 3, role: SizeRole.Body));

        if (!string.IsNullOrWhiteSpace(visit.Diagnosis))
            doc.Add(LabelValueText("Diagnosis", visit.Diagnosis, 8.5 + SizeDelta, role: SizeRole.Body));

        // The doctor's case notes, under the diagnosis: examination and impressions.
        if (!string.IsNullOrWhiteSpace(visit.CaseNotes))
            doc.Add(LabelValueText("Case notes", visit.CaseNotes.Trim(), 8.5 + SizeDelta, topMargin: 2, role: SizeRole.Body));

        doc.Add(Text("Rx", 15 + SizeDelta, Weight.Bold, topMargin: 6, bottomMargin: 1));

        if (visit.Prescription.Count > 0)
        {
            var table = NewTable(3.4, 1.4, 1.2, 0.8, 0.8);
            table.Rows.Add(Row(true, SizeDelta, "MEDICINE", "DOSE", "FREQUENCY", "DAYS", "QTY"));

            foreach (var item in visit.Prescription)
            {
                table.Rows.Add(Row(false, SizeDelta,
                    item.MedicineName,
                    item.Dosage ?? "",
                    item.Frequency ?? "",
                    item.Days > 0 ? item.Days.ToString() : "",
                    item.Quantity > 0 ? item.Quantity.ToString() : ""));

                if (!string.IsNullOrWhiteSpace(item.Instructions))
                    table.Rows.Add(Row(false, SizeDelta, $"    {item.Instructions}", "", "", "", ""));
            }

            doc.Add(table);
        }
        else
        {
            // A consultation that was recorded and prescribed nothing says so.
            // When there are no investigations either it also gets a few lines,
            // so a drug can still be added by hand on a page already part full.
            doc.Add(Text("No medicines prescribed.", 8.5 + SizeDelta, brush: Muted, role: SizeRole.Body));
            if (visit.DiagnosticRequests.Count == 0)
                doc.Add(WritingLines(LinesAfterConsultation));
        }

        if (visit.DiagnosticRequests.Count > 0)
        {
            doc.Add(Text("Investigations advised", 12 + SizeDelta, Weight.Bold, topMargin: 8, bottomMargin: 1));

            var tests = NewTable(1);
            tests.Rows.Add(Row(true, SizeDelta, "TEST"));

            foreach (var request in visit.DiagnosticRequests)
                tests.Rows.Add(Row(false, SizeDelta, request.TestName));

            doc.Add(tests);
        }

        if (!string.IsNullOrWhiteSpace(visit.Notes))
            doc.Add(Text($"Advice: {visit.Notes}", 8.5 + SizeDelta, topMargin: 4, role: SizeRole.Body));

        if (visit.FollowUpOn is { } follow)
            doc.Add(Text($"Review on {follow:dd MMM yyyy}", 9 + SizeDelta, Weight.SemiBold, topMargin: 4, role: SizeRole.Body));

        AddFooter(doc, visit, clinic, theme);

        return doc.ToPdf(theme);
    }

    /// <summary>
    /// The clinic's own footer, set on the Clinic settings tab, takes over from
    /// the shared Reports footer once it is typed; then the doctor's signature.
    /// Both slips end the same way.
    /// </summary>
    private static void AddFooter(FlowDoc doc, Visit visit, ClinicProfile clinic, DocumentTheme theme)
    {
        var footer = string.IsNullOrWhiteSpace(clinic.FooterText) ? theme.Footer : clinic.FooterText;
        if (!string.IsNullOrWhiteSpace(footer))
            doc.Add(Text(footer, 7.6 + SizeDelta, brush: Muted, align: Align.Center, topMargin: 6, role: SizeRole.Footer));

        doc.Add(Text(visit.Doctor.Name, 8.5 + SizeDelta, Weight.SemiBold, align: Align.Right, topMargin: 20));
        doc.Add(Text("Signature", 7.4 + SizeDelta, brush: Muted, align: Align.Right, role: SizeRole.Footer));
    }

    /// <summary>
    /// Has a clinician written anything of their own on this visit? The
    /// complaint does not count - the desk records that when the token is
    /// booked, so it is on the paper before the doctor sees the patient.
    /// </summary>
    private static bool Recorded(Visit visit)
        => !string.IsNullOrWhiteSpace(visit.Diagnosis)
           || !string.IsNullOrWhiteSpace(visit.CaseNotes)
           || !string.IsNullOrWhiteSpace(visit.Notes)
           || visit.FollowUpOn is not null;

    /// <summary>
    /// Is this the slip being printed before the consultation, to be written on
    /// during it? Nothing a clinician enters is on the visit yet - no medicines,
    /// no investigations, no diagnosis, notes or follow-up.
    /// </summary>
    private static bool IsBlankSlip(Visit visit)
        => visit.Prescription.Count == 0 && visit.DiagnosticRequests.Count == 0 && !Recorded(visit);

    /// <summary>
    /// The body of the slip a doctor carries into the room and writes on, laid
    /// out after the OPD assessment forms two hospitals gave us as the shape
    /// they want: the examination fields down the left, the prescription down
    /// the right, and investigations across the foot.
    ///
    /// The letterhead and identity grid above this are untouched - they are the
    /// same on a written slip and a printed one, which is the point: the clinic
    /// files both together.
    ///
    /// Anything the desk already recorded is printed in its field rather than
    /// left blank, so a nurse's blood pressure is not written out twice.
    /// </summary>
    private static void AddBlankBody(FlowDoc doc, Visit visit)
    {
        doc.Add(FieldLabel("Chief Complaints & Present Illness", 4));

        // The desk records the complaint when the token is booked, so it is
        // usually on the paper before the doctor sees the patient.
        if (!string.IsNullOrWhiteSpace(visit.Complaint))
            doc.Add(Text(visit.Complaint!.Trim(), 8.5 + SizeDelta, role: SizeRole.Body, topMargin: 2));

        doc.Add(WritingLines(ComplaintLines));

        var split = NewTable(1, 1.5);
        var row = new TblRow();

        var left = new TblCell();
        left.Blocks.Add(FieldLabel("Physical Examination", 4));
        left.Blocks.Add(VitalFields(visit));
        left.Blocks.Add(FieldLabel("Past History", 7));
        left.Blocks.Add(WritingLines(2));
        left.Blocks.Add(FieldLabel("Local Examination", 7));
        left.Blocks.Add(WritingLines(2));
        left.Blocks.Add(FieldLabel("Provisional Diagnosis", 7));
        left.Blocks.Add(WritingLines(2));

        var right = new TblCell();
        right.Blocks.Add(Text("Rx", 15 + SizeDelta, Weight.Bold, topMargin: 4, bottomMargin: 1));
        right.Blocks.Add(WritingLines(RxLines));

        row.Cells.Add(left);
        row.Cells.Add(right);
        split.Rows.Add(row);
        doc.Add(split);

        doc.Add(FieldLabel("Investigations", 2));
        doc.Add(WritingLines(2));
    }

    /// <summary>A form field's caption, as the reference forms print them: "Pulse :".</summary>
    private static Para FieldLabel(string text, double topMargin = 0)
        => Text($"{text} :", 8 + SizeDelta, Weight.Bold, topMargin: topMargin, bottomMargin: 1, role: SizeRole.Header);

    /// <summary>
    /// The vitals column of the reference forms - caption, colon, and a ruled
    /// slot to write in, carrying whatever the desk already took.
    /// </summary>
    private static Tbl VitalFields(Visit visit)
    {
        var table = NewTable(0.85, 1);

        foreach (var (label, value) in new[]
        {
            ("BP", visit.BloodPressure?.Trim() ?? ""),
            ("Pulse", visit.HeartRateBpm is { } hr ? $"{hr}/min" : ""),
            ("Temp", visit.TemperatureF is { } t ? $"{t:0.#} °F" : ""),
            ("SpO₂", visit.Spo2Percent is { } spo2 ? $"{spo2}%" : ""),
            ("Weight", visit.WeightKg is { } w ? $"{w:0.#} kg" : ""),
            ("Height", visit.HeightCm is { } h ? $"{h:0.#} cm" : ""),
        })
        {
            var caption = new TblCell();
            caption.Blocks.Add(Text($"{label} :", 7.8 + SizeDelta, Weight.Bold, role: SizeRole.Header,
                                    topMargin: 5, bottomMargin: 1));

            var slot = new TblCell { BorderBottom = 0.5 };
            slot.Blocks.Add(Text(value, 8 + SizeDelta, role: SizeRole.Row, topMargin: 5, bottomMargin: 1));

            var row = new TblRow();
            row.Cells.Add(caption);
            row.Cells.Add(slot);
            table.Rows.Add(row);
        }

        return table;
    }

    /// <summary>
    /// Ruled lines to write the prescription on by hand.
    ///
    /// A clinic asked to print this slip before the consultation and write on it
    /// during - the doctor carries paper into the room, not a screen. So an
    /// empty Rx area is not an error and not the sentence "No medicines
    /// prescribed.": it is the space to write in. Each line is about 8 mm, the
    /// room a hand needs.
    /// </summary>
    private static Tbl WritingLines(int count)
    {
        var lines = NewTable(1);

        for (var line = 0; line < count; line++)
        {
            var cell = new TblCell { BorderBottom = 0.5 };
            // An empty paragraph whose margins carry the line's height. A space,
            // not an empty string, so the line box is the font's full height
            // whatever the renderer does with nothing at all.
            cell.Blocks.Add(new Para
            {
                Runs = [new Run(" ")],
                Size = 9 + SizeDelta, Color = Ink, Role = SizeRole.Row,
                MarginTop = 9, MarginBottom = 9,
            });

            var row = new TblRow();
            row.Cells.Add(cell);
            lines.Rows.Add(row);
        }

        return lines;
    }
}
