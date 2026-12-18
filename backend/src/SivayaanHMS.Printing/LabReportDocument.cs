using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Printing;

/// <summary>What an analyte adds to a printed row beyond the result itself.</summary>
/// <param name="Category">Groups analytes inside a panel - "PHYSICAL EXAMINATION".</param>
/// <param name="Method">How it is measured, printed under the name. Null prints nothing.</param>
public sealed record LabAnalyteInfo(string? Category, string? Method);

/// <summary>What the lab report is printed from, beyond the order itself.</summary>
/// <param name="AnalyteOrder">Each report's analytes in the order the report master lists them,
/// keyed by (report, analyte); results not in it print after, in the order they were entered.</param>
/// <param name="Categories">The report master's category per report, printed beside its name.</param>
/// <param name="Departments">
/// Each report's own department, where it names one. Blank or missing falls
/// back to what its category implies, which is resolved in <see cref="Sections"/>
/// so no format has to work it out for itself.
/// </param>
/// <param name="AnalyteInfo">
/// Each analyte's category and method, for the formats that print them.
/// Optional, so a caller that needs neither - and every test of Format A -
/// builds the data exactly as it did before.
/// </param>
public sealed record LabReportData(
    LabOrder Order,
    Patient? Patient,
    IReadOnlyDictionary<(Guid ReportId, Guid AnalyteId), int> AnalyteOrder,
    IReadOnlyDictionary<Guid, string> Categories,
    IReadOnlyDictionary<Guid, LabAnalyteInfo>? AnalyteInfo = null,
    IReadOnlyDictionary<Guid, string>? Departments = null)
{
    private static readonly Dictionary<Guid, LabAnalyteInfo> None = [];

    private static readonly Dictionary<Guid, string> NoDepartments = [];

    /// <summary>The analyte lookup, empty rather than null when none was supplied.</summary>
    public IReadOnlyDictionary<Guid, LabAnalyteInfo> Analytes => AnalyteInfo ?? None;

    /// <summary>The department lookup, empty rather than null when none was supplied.</summary>
    public IReadOnlyDictionary<Guid, string> Department => Departments ?? NoDepartments;

    /// <summary>
    /// The tests (<see cref="LabOrderReport"/> ids) this print is limited to, when the counter
    /// ticked some of them. Null prints every test on the order, as before.
    /// </summary>
    public IReadOnlySet<Guid>? Only { get; init; }

    /// <summary>
    /// Whether the tests the lab could not report are listed. Only on a print of the whole order:
    /// on a print of two tests out of five, a "not reported" list would read as part of what was
    /// asked for.
    /// </summary>
    public bool ListNotReported { get; init; } = true;

    /// <summary>The order's tests this print carries: not deleted, and within <see cref="Only"/>.</summary>
    public IEnumerable<LabOrderReport> Reports =>
        Order.Reports.Where(r => !r.IsDeleted && (Only is null || Only.Contains(r.Id)));
}

/// <summary>One printed result row.</summary>
/// <summary>
/// One line of a panel as a format should lay it out: either a sub-heading
/// that groups the results beneath it, or a result together with the analyte
/// information a format may want to print alongside it.
/// </summary>
/// <param name="Heading">The sub-heading, upper-cased, or null on a result line.</param>
/// <param name="Line">The result, or null on a heading line.</param>
/// <param name="Info">The analyte's category and method, where either is known.</param>
public sealed record LabGroupedLine(string? Heading, LabReportLine? Line, LabAnalyteInfo? Info)
{
    /// <summary>True when this line is a sub-heading rather than a result.</summary>
    public bool IsHeading => Heading is not null;
}

/// <summary>An ordered test with nothing to print: cancelled in the lab, or
/// left unreported. Shown on the report so every billed test is accounted for.</summary>
public sealed record LabReportOmission(string Test, string? Category, string Reason);

/// <param name="AnalyteId">
/// Null for a free-text result typed against no master analyte. Formats that
/// print a method or group by category look the analyte up by this.
/// </param>
public sealed record LabReportLine(string Test, string Value, string Units, string Reference, LabResultFlag Flag,
                                   Guid? AnalyteId = null)
{
    public bool Abnormal => Flag != LabResultFlag.Normal;

    /// <summary>"H", "L" or "A" beside an abnormal value; empty for a normal one.</summary>
    public string Mark => Flag switch
    {
        LabResultFlag.High => "H",
        LabResultFlag.Low => "L",
        LabResultFlag.Abnormal => "A",
        _ => ""
    };
}

/// <summary>One ordered report (panel) as printed: its band, its rows, its notes.</summary>
/// <param name="Department">
/// Where the test is reported from, already resolved: the report's own
/// department if it names one, else the one its category implies, else the
/// category. Null only when the report has neither.
/// </param>
public sealed record LabReportSection(string Title, string? Category, IReadOnlyList<LabReportLine> Lines, string? Notes,
                                      string? Department = null);

/// <summary>
/// The laboratory report: clinical only, laid out like a reference lab's.
/// Every page carries the letterhead, three boxed panels (patient, sample,
/// referred by) and a page count; each report prints as a band with Test,
/// Result, Abnormal, Reference and Units columns, abnormal values in red with
/// H or L, and its own summary under it; after the last one comes a summary of
/// every abnormal result. The bill is a separate document, <see cref="LabReceiptDocument"/>.
/// No previous results are printed.
/// </summary>
public static class LabReportDocument
{
    private const string Ink = "#1A1A1A";
    private const string Muted = "#555555";
    private const string Rule = "#9E9E9E";
    private const string Band = "#3F4A54";
    private const string Panel = "#F2F4F6";
    private const string Zebra = "#F7F7F7";
    private const string AbnormalRed = "#C62828";

    /// <summary>
    /// The height the letterhead row keeps whether or not the clinic's
    /// identity prints in it - the logo's own box. Reserved rather than
    /// closed up so a page printed on pre-printed stationery lines up with
    /// one printed on a plain sheet.
    /// </summary>
    private const float LetterheadHeight = 50;

    /// <summary>The sections in print order, rows in the report master's order, blank results left out.</summary>
    public static IReadOnlyList<LabReportSection> Sections(LabReportData data) =>
        data.Reports
            .OrderBy(r => r.CreatedAt).ThenBy(r => r.ReportName)
            .Select(r => new LabReportSection(
                r.ReportName,
                r.ReportId is { } id && data.Categories.TryGetValue(id, out var category) ? category : null,
                r.Results
                    .Where(x => !x.IsDeleted && !string.IsNullOrWhiteSpace(x.ResultValue))
                    .OrderBy(x => r.ReportId is { } rid && x.AnalyteId is { } aid && data.AnalyteOrder.TryGetValue((rid, aid), out var seq) ? seq : int.MaxValue)
                    .ThenBy(x => x.EnteredOn)
                    .Select(x => new LabReportLine(x.AnalyteName, x.ResultValue.Trim(), x.Units, x.ReferenceRangeDisplay, x.Flag, x.AnalyteId))
                    .ToList(),
                string.IsNullOrWhiteSpace(r.Notes) ? null : r.Notes.Trim(),
                LabDepartments.Resolve(
                    r.ReportId is { } did && data.Department.TryGetValue(did, out var dept) ? dept : null,
                    r.ReportId is { } cid && data.Categories.TryGetValue(cid, out var cat) ? cat : null)))
            .Where(s => s.Lines.Count > 0)
            .ToList();

    /// <summary>
    /// The label in front of a test's summary, shared by the three formats. A
    /// one-line summary sits beside its label; one of several lines (a smear's
    /// RBC / WBC / Platelets) starts under it, so its lines stay aligned.
    /// </summary>
    internal static string SummaryLabel(string label, string summary) =>
        summary.Contains('\n') ? label + "\n" : label + " ";

    /// <summary>
    /// The room to ask for before starting a summary, so it moves to the next
    /// page whole instead of leaving its label at the foot of this one. Each
    /// format prints the summary as the last row of the test's own table: the
    /// table's header repeats on a new page, so a summary that moves still has
    /// its test named above it. Capped, so that a very long one splits rather
    /// than failing to fit anywhere.
    /// </summary>
    internal static float SummarySpace(string summary)
    {
        var lines = summary.Split('\n').Sum(line => 1 + line.Length / 90) + (summary.Contains('\n') ? 1 : 0);
        return Math.Min(16 + 13 * lines, 240);
    }

    /// <summary>
    /// A panel's lines with sub-headings inserted where they earn their place.
    ///
    /// The rule, and the reason it lives here rather than in a format: a
    /// heading goes in only when the panel's analytes span more than one
    /// category. A urine examination then gets its PHYSICAL and CHEMICAL
    /// headings and a coagulation panel its PT and APTT ones, while a CBC -
    /// whose analytes all share one category - prints flat. Without that
    /// condition every single-category panel would gain a heading repeating
    /// the department immediately above it.
    ///
    /// Every format that groups does it this way, so two of them cannot drift
    /// into disagreeing about what the same panel looks like. What a format
    /// does with the lines afterwards is its own business.
    /// </summary>
    public static IReadOnlyList<LabGroupedLine> Grouped(
        LabReportSection section, IReadOnlyDictionary<Guid, LabAnalyteInfo> analytes)
    {
        var lines = new List<LabGroupedLine>();
        var grouped = section.Lines.Count > 0 && DistinctCategories(section, analytes) > 1;
        string? current = null;

        foreach (var line in section.Lines)
        {
            var info = AnalyteOf(line, analytes);

            if (grouped)
            {
                var category = string.IsNullOrWhiteSpace(info?.Category)
                    ? "OTHER" : info.Category.Trim().ToUpperInvariant();
                if (category != current)
                {
                    lines.Add(new LabGroupedLine(category, null, null));
                    current = category;
                }
            }

            lines.Add(new LabGroupedLine(null, line, info));
        }

        return lines;
    }

    /// <summary>How many distinct, non-blank analyte categories a panel spans.</summary>
    private static int DistinctCategories(
        LabReportSection section, IReadOnlyDictionary<Guid, LabAnalyteInfo> analytes) =>
        section.Lines
            .Select(l => AnalyteOf(l, analytes)?.Category)
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c!.Trim().ToUpperInvariant())
            .Distinct()
            .Count();

    /// <summary>The analyte a result came from, where the print knows it.</summary>
    public static LabAnalyteInfo? AnalyteOf(
        LabReportLine line, IReadOnlyDictionary<Guid, LabAnalyteInfo> analytes) =>
        line.AnalyteId is { } id && analytes.TryGetValue(id, out var info) ? info : null;

    /// <summary>
    /// Every ordered test that produced no printable result, with why. A test
    /// the patient was billed for and the lab could not report has to appear
    /// somewhere on the report: the receipt lists it, so silence here reads as
    /// a missing page. Cancelled tests carry the reason the lab gave; anything
    /// else is reported as simply not reported, which only a report verified
    /// before the guard in PathologyLabService existed can now produce.
    /// </summary>
    public static IReadOnlyList<LabReportOmission> NotReported(LabReportData data) =>
        data.Order.Reports
            .Where(r => data.ListNotReported && !r.IsDeleted)
            .Where(r => !r.Results.Any(x => !x.IsDeleted && !string.IsNullOrWhiteSpace(x.ResultValue)))
            .OrderBy(r => r.CreatedAt).ThenBy(r => r.ReportName)
            .Select(r => new LabReportOmission(
                r.ReportName,
                r.ReportId is { } id && data.Categories.TryGetValue(id, out var category) ? category : null,
                r.CancelReason is { Length: > 0 } why ? why.Trim()
                    : r.IsCancelled ? "Cancelled in the lab"
                    : "Not reported"))
            .ToList();

    /// <summary>
    /// What one line's Result and Flag columns carry.
    ///
    /// The value is in Result whether or not it is abnormal, and the Flag
    /// column carries only the mark. It used to be the other way round for an
    /// abnormal line - the value moved into the flag column and Result was
    /// left empty - so reading down Result, the column a clinician scans, gave
    /// a blank at exactly the rows that mattered. The value is still bold and
    /// red where it is abnormal; that is what marks it, not its position.
    /// </summary>
    public static (string Result, string Flag) Columns(LabReportLine line) =>
        (line.Value, line.Abnormal ? line.Mark : "");

    /// <summary>Every abnormal result, in the order the report prints them.</summary>
    public static IReadOnlyList<LabReportLine> AbnormalSummary(IReadOnlyList<LabReportSection> sections) =>
        sections.SelectMany(s => s.Lines).Where(l => l.Abnormal).ToList();

    /// <param name="letterhead">
    /// Whether the clinic's identity prints at the top. Null follows the
    /// clinic's own setting; true or false is the counter overriding it for
    /// this one print, which is how a clinic with letterhead paper in the
    /// tray prints one copy on a plain sheet (or the other way round) without
    /// going to Settings and back.
    /// </param>
    public static byte[] Generate(LabReportData data, ClinicProfile clinic, DocumentTheme theme, DateTime printedAt,
                                  bool? letterhead = null) =>
        Compose(data, clinic, theme, printedAt, letterhead).GeneratePdf();

    /// <summary>The report as a document not yet rendered, so <see cref="LabReportPrinter"/> can put
    /// one test after another, each starting its own page.</summary>
    public static IDocument Compose(LabReportData data, ClinicProfile clinic, DocumentTheme theme, DateTime printedAt,
                                    bool? letterhead = null)
    {
        QuestPDF.Settings.License = LicenseType.Community;

        var order = data.Order;
        var sections = Sections(data);
        var abnormal = AbnormalSummary(sections);
        var notReported = NotReported(data);
        var family = string.IsNullOrWhiteSpace(theme.PrintFontFamily) ? "Segoe UI" : theme.PrintFontFamily!;
        var delta = (float)theme.PrintFontSizeDelta;
        float Size(float s) => Math.Max(5, s + delta);
        var showLetterhead = letterhead ?? theme.PrintLetterhead;
        var logo = Wpf.DecodeLogo(theme);

        var results = data.Reports.SelectMany(r => r.Results).Where(r => !r.IsDeleted).ToList();
        var verifiedOn = results.Select(r => r.VerifiedOn).Where(v => v is not null).Max();
        var verifiedBy = results.Where(r => !string.IsNullOrWhiteSpace(r.VerifiedBy))
            .OrderByDescending(r => r.VerifiedOn).Select(r => r.VerifiedBy).FirstOrDefault();

        return Document.Create(container => container.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(26);
            if (!showLetterhead) page.MarginBottom(LabReportPrinter.StationeryFooter);
            page.DefaultTextStyle(t => t.FontFamily(family).FontSize(Size(8.5f)).FontColor(Ink));

            // ── Every page: letterhead and the three panels ───────────────────
            page.Header().Column(head =>
            {
                // The clinic's identity comes off when the clinic prints on its
                // own pre-printed letterhead, or it would print twice. The row
                // keeps its height either way (MinHeight, the logo's own box),
                // so the panels below land where they do on a plain sheet and
                // the pre-printed heading has room. Nothing else prints up here:
                // no title, and with the header off no rule either, since both
                // would land on the stationery's own heading.
                // The height is the row's own: kept on the text inside it, it was
                // lost with the header off, because an empty cell takes no room.
                head.Item().MinHeight(LetterheadHeight).Row(row =>
                {
                    if (showLetterhead && logo is not null)
                        row.ConstantItem(110).MaxHeight(50).AlignMiddle().Image(logo).FitArea();

                    row.RelativeItem()
                       .PaddingLeft(showLetterhead && logo is not null ? 8 : 0).Column(c =>
                    {
                        if (!showLetterhead) return;

                        c.Item().Text(clinic.Name).FontSize(Size(15)).Bold();
                        var address = string.Join(", ", new[] { clinic.AddressLine, clinic.AddressLine2 }.Where(a => !string.IsNullOrWhiteSpace(a)));
                        if (address.Length > 0) c.Item().Text(address).FontSize(Size(8)).FontColor(Muted);
                        if (!string.IsNullOrWhiteSpace(clinic.Phone)) c.Item().Text($"Phone: {clinic.Phone}").FontSize(Size(8)).FontColor(Muted);
                    });
                });

                head.Item().PaddingVertical(6).LineHorizontal(1).LineColor(showLetterhead ? Band : Colors.Transparent);
                head.Item().Height(LabReportPrinter.FirstBoxDrop);

                head.Item().Row(row =>
                {
                    PanelBox(row.RelativeItem(1.35f), "PATIENT", c =>
                    {
                        c.Item().Text(order.PatientName).Bold();
                        var patient = data.Patient;
                        if (patient is not null)
                            Field(c, "Age / Sex", $"{patient.AgeText} / {patient.Gender}");
                        Field(c, "Patient ID", order.PatientNo);
                        if (!string.IsNullOrWhiteSpace(patient?.Phone)) Field(c, "Phone", patient.Phone);
                        if (!string.IsNullOrWhiteSpace(patient?.Address)) Field(c, "Address", patient.Address);
                    });
                    row.ConstantItem(6);
                    PanelBox(row.RelativeItem(1.15f), "SAMPLE", c =>
                    {
                        Field(c, "Order No", order.OrderNo);
                        if (!string.IsNullOrWhiteSpace(order.SpecimenId)) Field(c, "Specimen ID", order.SpecimenId);
                        Field(c, "Collected", order.CollectedOn is { } col ? $"{col:dd/MM/yyyy HH:mm}" : $"{order.OrderDate:dd/MM/yyyy HH:mm}");
                        if (order.ReceivedOn is { } rec) Field(c, "Received", $"{rec:dd/MM/yyyy HH:mm}");
                        Field(c, "Reported", $"{verifiedOn ?? printedAt:dd/MM/yyyy HH:mm}");
                    });
                    row.ConstantItem(6);
                    PanelBox(row.RelativeItem(1f), "REFERRED BY", c =>
                    {
                        c.Item().Text(string.IsNullOrWhiteSpace(order.ReferredBy) ? "Self" : order.ReferredBy).Bold();
                        if (order.PackageName is { Length: > 0 } package) Field(c, "Package", package);
                    });
                });

                head.Item().Height(8);
            });

            // ── The report ────────────────────────────────────────────────────
            page.Content().Column(col =>
            {
                if (!string.IsNullOrWhiteSpace(order.Remarks))
                    col.Item().PaddingBottom(8).Border(0.75f).BorderColor(Rule).Padding(5).Text(t =>
                    {
                        t.Span("Notes: ").Bold();
                        t.Span(order.Remarks!.Trim());
                    });

                foreach (var section in sections)
                {
                    col.Item().PaddingTop(10).Table(table =>
                    {
                        // Flag holds a single character now that the value stays in
                        // Result, so its old width goes to Test and Reference Range.
                        // The total stays 9.1, which is what the NOT REPORTED table
                        // below is split to match.
                        table.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(3.4f);
                            c.RelativeColumn(1.4f);
                            c.RelativeColumn(0.7f);
                            c.RelativeColumn(2.3f);
                            c.RelativeColumn(1.3f);
                        });

                        table.Header(h =>
                        {
                            h.Cell().ColumnSpan(5).Background(Band).PaddingVertical(3).PaddingHorizontal(5).Text(t =>
                            {
                                t.Span(section.Title.ToUpperInvariant()).FontColor(Colors.White).Bold().FontSize(Size(9));
                                if (section.Category is { Length: > 0 } category)
                                    t.Span($"   {category}").FontColor(Colors.White).FontSize(Size(7.5f));
                            });
                            foreach (var heading in new[] { "Test", "Result", "Flag", "Reference Range", "Units" })
                                h.Cell().BorderBottom(0.75f).BorderColor(Band).Background(Panel)
                                    .PaddingVertical(2.5f).PaddingHorizontal(5).Text(heading).Bold().FontSize(Size(8));
                        });

                        var stripe = false;
                        foreach (var line in section.Lines)
                        {
                            var background = stripe ? Zebra : "#FFFFFF";
                            stripe = !stripe;

                            IContainer Cell() => table.Cell().Background(background).BorderBottom(0.25f).BorderColor("#E0E0E0")
                                .PaddingVertical(2.5f).PaddingHorizontal(5);

                            var name = Cell().Text(line.Test);
                            if (line.Abnormal) name.Bold().FontColor(AbnormalRed);

                            // The value always goes in Result, abnormal or not - see Columns().
                            var (resultText, flagText) = Columns(line);
                            var result = Cell().Text(resultText);
                            if (line.Abnormal) result.Bold().FontColor(AbnormalRed);
                            Cell().Text(flagText).Bold().FontColor(AbnormalRed);
                            Cell().Text(line.Reference);
                            Cell().Text(line.Units == "-" ? "" : line.Units).FontColor(Muted);
                        }

                        if (section.Notes is { } notes)
                            table.Cell().ColumnSpan(5).EnsureSpace(SummarySpace(notes)).Background(Panel).Padding(5).Text(t =>
                            {
                                t.Span(SummaryLabel("Summary:", notes)).Bold();
                                t.Span(notes);
                            });
                    });
                }

                // Below the readings, not above them (a clinic's request): the report
                // opens with the results, and this gathers the ones to look at.
                // EnsureSpace keeps its heading from being left alone at a page's foot.
                col.Item().PaddingTop(10).EnsureSpace(60).Border(0.75f).BorderColor(Band).Column(box =>
                {
                    box.Item().Background(Band).PaddingVertical(3).PaddingHorizontal(6).Text(t =>
                    {
                        t.Span("ABNORMAL RESULTS SUMMARY").FontColor(Colors.White).Bold().FontSize(Size(9));
                        if (abnormal.Count > 0)
                            t.Span($"   {abnormal.Count} result{(abnormal.Count == 1 ? "" : "s")} outside the reference range - please review the full report")
                                .FontColor(Colors.White).FontSize(Size(7));
                    });

                    if (abnormal.Count == 0)
                    {
                        box.Item().Padding(6).Text("All results are within the reference ranges.").Italic();
                        return;
                    }

                    box.Item().Padding(6).Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            for (var i = 0; i < 3; i++) { c.RelativeColumn(2.2f); c.RelativeColumn(0.9f); }
                        });
                        foreach (var line in abnormal)
                        {
                            table.Cell().PaddingVertical(1.5f).PaddingRight(6).Text(line.Test).Bold();
                            table.Cell().PaddingVertical(1.5f).Text($"{line.Value} {line.Mark}").Bold().FontColor(AbnormalRed);
                        }
                    });
                });

                if (notReported.Count > 0)
                    col.Item().PaddingTop(10).ShowEntire().Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(3.0f);
                            c.RelativeColumn(6.1f);
                        });

                        table.Header(h =>
                        {
                            h.Cell().ColumnSpan(2).Background(Band).PaddingVertical(3).PaddingHorizontal(5).Text(t =>
                            {
                                t.Span("NOT REPORTED").FontColor(Colors.White).Bold().FontSize(Size(9));
                                t.Span($"   {notReported.Count} of the {data.Order.Reports.Count(r => !r.IsDeleted)} tests on this order")
                                    .FontColor(Colors.White).FontSize(Size(7.5f));
                            });
                            foreach (var heading in new[] { "Test", "Why it was not reported" })
                                h.Cell().BorderBottom(0.75f).BorderColor(Band).Background(Panel)
                                    .PaddingVertical(2.5f).PaddingHorizontal(5).Text(heading).Bold().FontSize(Size(8));
                        });

                        var omitStripe = false;
                        foreach (var omission in notReported)
                        {
                            var background = omitStripe ? Zebra : "#FFFFFF";
                            omitStripe = !omitStripe;

                            IContainer Cell() => table.Cell().Background(background).BorderBottom(0.25f).BorderColor("#E0E0E0")
                                .PaddingVertical(2.5f).PaddingHorizontal(5);

                            Cell().Text(t =>
                            {
                                t.Span(omission.Test);
                                if (omission.Category is { Length: > 0 } category)
                                    t.Span($"   {category}").FontSize(Size(7)).FontColor(Muted);
                            });
                            Cell().Text(omission.Reason).FontColor(Muted);
                        }
                    });

                if (notReported.Count > 0)
                    col.Item().PaddingTop(3).Text("A test listed above was billed for but not reported. Ask the laboratory about a repeat sample or a refund.")
                        .FontSize(Size(7)).FontColor(Muted);

                col.Item().PaddingTop(10).AlignCenter().Text("-- End of report --").FontSize(Size(7.5f)).FontColor(Muted);
                col.Item().PaddingTop(2).AlignCenter().Text("H = High   L = Low   A = Abnormal. Results are to be interpreted by a registered medical practitioner.")
                    .FontSize(Size(7)).FontColor(Muted);

                // Signatures: who verified on the left, the clinic's signatory on the right.
                col.Item().PaddingTop(28).ShowEntire().Row(row =>
                {
                    row.RelativeItem().AlignBottom().Column(c =>
                    {
                        if (verifiedOn is not null)
                        {
                            c.Item().Text($"Verified by {verifiedBy ?? "-"}").FontSize(Size(8));
                            c.Item().Text($"on {verifiedOn:dd/MM/yyyy HH:mm}").FontSize(Size(7.5f)).FontColor(Muted);
                        }
                    });

                    if (!string.IsNullOrWhiteSpace(clinic.LabSignatoryName))
                        row.ConstantItem(200).AlignBottom().Column(c =>
                        {
                            c.Item().PaddingBottom(3).LineHorizontal(0.75f).LineColor(Ink);
                            c.Item().AlignCenter().Text(clinic.LabSignatoryName).Bold();
                            if (!string.IsNullOrWhiteSpace(clinic.LabSignatoryQualification))
                                c.Item().AlignCenter().Text(clinic.LabSignatoryQualification).FontSize(Size(7.5f));
                            if (!string.IsNullOrWhiteSpace(clinic.LabSignatoryDesignation))
                                c.Item().AlignCenter().Text(clinic.LabSignatoryDesignation).FontSize(Size(7.5f)).FontColor(Muted);
                        });
                });
            });

            // ── Every page: who, and which page ───────────────────────────────
            // Not with the header off: the stationery has its own footer there.
            if (showLetterhead) page.Footer().PaddingTop(6).Column(foot =>
            {
                foot.Item().LineHorizontal(0.5f).LineColor(Rule);
                foot.Item().PaddingTop(3).Row(row =>
                {
                    row.RelativeItem().Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(Size(7)).FontColor(Muted));
                        t.Span($"{clinic.Name}");
                        if (!string.IsNullOrWhiteSpace(clinic.AddressLine)) t.Span($" | {clinic.AddressLine}");
                        if (!string.IsNullOrWhiteSpace(clinic.Phone)) t.Span($" | {clinic.Phone}");
                    });
                    row.ConstantItem(150).AlignRight().Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(Size(7)).FontColor(Muted));
                        t.Span("Page ");
                        t.CurrentPageNumber();
                        t.Span(" of ");
                        t.TotalPages();
                        t.Span($"   Printed {printedAt:dd/MM/yyyy HH:mm}");
                    });
                });
            });

            void PanelBox(IContainer container, string title, Action<ColumnDescriptor> body) =>
                container.Border(0.75f).BorderColor(Rule).Column(c =>
                {
                    c.Item().Background(Panel).BorderBottom(0.5f).BorderColor(Rule).PaddingVertical(2).PaddingHorizontal(5)
                        .Text(title).FontSize(Size(7)).Bold().FontColor(Band).LetterSpacing(0.08f);
                    c.Item().Padding(5).Column(body);
                });

            void Field(ColumnDescriptor c, string label, string value) =>
                c.Item().PaddingTop(1).Text(t =>
                {
                    t.Span($"{label}: ").FontColor(Muted).FontSize(Size(7.5f));
                    t.Span(value).FontSize(Size(8));
                });
        }));
    }
}
