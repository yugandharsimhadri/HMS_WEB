using QRCoder;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Printing;

/// <summary>
/// One line of a Format B table: an analyte's result, or a heading that
/// groups the analytes under it.
/// </summary>
public sealed record FormatBRow(
    string Name, string? Method, string Value, string Units, string Reference, bool Abnormal, bool IsHeading)
{
    public static FormatBRow Heading(string name) => new(name, null, "", "", "", false, true);
}

/// <summary>One ordered test as Format B prints it: a department, a title, its rows.</summary>
public sealed record FormatBBlock(string Department, string TestName, IReadOnlyList<FormatBRow> Rows, string? Notes);

/// <summary>
/// Format B: the layout used by reference laboratories around here, and the
/// one a clinic's own doctors are most likely already reading.
///
/// It differs from <see cref="LabReportDocument"/> (Format A) in what it says
/// as much as how it looks. There is no abnormal summary and no H/L mark: an
/// out-of-range value is simply bold, which is the whole marking language.
/// Each test prints under its department as its own block, the reference
/// range sits in the last column, and the analyte's method prints under its
/// name where the clinic has recorded one.
///
/// The top of every page is left clear for pre-printed letterhead, because
/// that is what these reports are printed on. That is the same
/// <see cref="DocumentTheme.PrintLetterhead"/> switch every other document
/// obeys, so a clinic on plain paper gets its identity printed there instead.
/// </summary>
public static class LabReportFormatB
{
    private const string Ink = "#1A1A1A";
    private const string Muted = "#555555";
    private const string Rule = "#444444";

    /// <summary>
    /// The band kept clear at the top of every page for the clinic's
    /// pre-printed heading - about 4.4cm, measured off the sample this format
    /// reproduces. Reserved rather than closed up, so one sheet prints the
    /// same whether the identity comes from the printer or the stationery,
    /// and a run of reports lines up however it was printed.
    /// </summary>
    private const float LetterheadHeight = 125;

    /// <summary>Height given to the barcode's bars, the digits underneath excluded.</summary>
    private const float BarcodeHeight = 26;

    /// <summary>The square the QR code is drawn into, under the table.</summary>
    private const float QrSize = 46;

    /// <summary>
    /// Every ordered test as a block, in the order the report prints them,
    /// with blank results left out exactly as Format A leaves them out.
    ///
    /// All of Format B's decisions are made here rather than inside the
    /// layout, so they can be tested by reading the returned blocks instead
    /// of parsing a PDF back.
    /// </summary>
    public static IReadOnlyList<FormatBBlock> Blocks(LabReportData data) =>
        LabReportDocument.Sections(data)
            .Select(section => new FormatBBlock(
                Department(section.Department),
                section.Title,
                RowsOf(section, data.Analytes),
                section.Notes))
            .ToList();

    /// <summary>
    /// "Hematology" becomes "DEPARTMENT OF HEMATOLOGY". The department has
    /// already been resolved by <see cref="LabReportDocument.Sections"/> -
    /// the report's own, else the one its category implies, else the
    /// category. A report with none of those prints the generic heading
    /// rather than the word DEPARTMENT followed by nothing.
    /// </summary>
    public static string Department(string? department) =>
        string.IsNullOrWhiteSpace(department)
            ? "DEPARTMENT OF PATHOLOGY"
            : $"DEPARTMENT OF {department.Trim().ToUpperInvariant()}";

    /// <summary>
    /// A section's rows, with a heading inserted before each run of analytes
    /// that share a category.
    ///
    /// The headings appear only where they carry information - when a panel's
    /// analytes span more than one category. A complete blood count, whose
    /// analytes are all Haematology, prints as the flat list it should be;
    /// a urine examination gets its PHYSICAL and CHEMICAL headings. Without
    /// that condition every single-category panel would gain a heading that
    /// repeated the department immediately above it.
    /// </summary>
    private static IReadOnlyList<FormatBRow> RowsOf(
        LabReportSection section, IReadOnlyDictionary<Guid, LabAnalyteInfo> analytes)
    {
        var rows = new List<FormatBRow>();
        var grouped = section.Lines.Count > 0 && DistinctCategories(section, analytes) > 1;
        string? current = null;

        foreach (var line in section.Lines)
        {
            var info = Info(line, analytes);

            if (grouped)
            {
                var category = string.IsNullOrWhiteSpace(info?.Category) ? "OTHER" : info.Category.Trim().ToUpperInvariant();
                if (category != current)
                {
                    rows.Add(FormatBRow.Heading(category));
                    current = category;
                }
            }

            rows.Add(new FormatBRow(line.Test, Method(info), line.Value, line.Units, line.Reference, line.Abnormal, false));
        }

        return rows;
    }

    private static int DistinctCategories(LabReportSection section, IReadOnlyDictionary<Guid, LabAnalyteInfo> analytes) =>
        section.Lines
            .Select(l => Info(l, analytes)?.Category)
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c!.Trim().ToUpperInvariant())
            .Distinct()
            .Count();

    private static LabAnalyteInfo? Info(LabReportLine line, IReadOnlyDictionary<Guid, LabAnalyteInfo> analytes) =>
        line.AnalyteId is { } id && analytes.TryGetValue(id, out var info) ? info : null;

    private static string? Method(LabAnalyteInfo? info) =>
        string.IsNullOrWhiteSpace(info?.Method) ? null : info.Method.Trim();

    /// <inheritdoc cref="LabReportDocument.Generate"/>
    public static byte[] Generate(LabReportData data, ClinicProfile clinic, DocumentTheme theme, DateTime printedAt,
                                  bool? letterhead = null)
    {
        QuestPDF.Settings.License = LicenseType.Community;

        var order = data.Order;
        var blocks = Blocks(data);
        var notReported = LabReportDocument.NotReported(data);
        var family = string.IsNullOrWhiteSpace(theme.PrintFontFamily) ? "Segoe UI" : theme.PrintFontFamily!;
        var delta = (float)theme.PrintFontSizeDelta;
        float Size(float s) => Math.Max(5, s + delta);
        var showLetterhead = letterhead ?? theme.PrintLetterhead;
        var logo = Wpf.DecodeLogo(theme);

        var results = order.Reports.SelectMany(r => r.Results).Where(r => !r.IsDeleted).ToList();
        var reportedOn = results.Select(r => r.VerifiedOn).Where(v => v is not null).Max() ?? printedAt;
        var qr = QrPng(order.OrderNo);

        return Document.Create(container => container.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(30);
            page.DefaultTextStyle(t => t.FontFamily(family).FontSize(Size((float)theme.BodyTextSize)).FontColor(Ink));

            page.Header().Column(head =>
            {
                // The band the pre-printed heading sits in. It keeps its height
                // whether or not anything is printed into it, so a sheet from a
                // letterhead tray and a sheet from a plain one line up exactly.
                head.Item().Height(LetterheadHeight).Row(row =>
                {
                    if (showLetterhead && logo is not null)
                        row.ConstantItem(96).MaxHeight(52).AlignTop().Image(logo).FitArea();

                    // Top of the band, not the middle of it: printed on a
                    // plain sheet the identity should read as a letterhead,
                    // which means sitting where a letterhead sits.
                    row.RelativeItem().AlignTop()
                       .PaddingLeft(showLetterhead && logo is not null ? 8 : 0).Column(c =>
                    {
                        if (!showLetterhead) return;

                        c.Item().Text(clinic.Name).FontSize(Size((float)theme.LetterheadNameSize)).Bold();
                        var address = string.Join(", ", new[] { clinic.AddressLine, clinic.AddressLine2 }
                            .Where(a => !string.IsNullOrWhiteSpace(a)));
                        if (address.Length > 0)
                            c.Item().Text(address).FontSize(Size((float)theme.ContactLineSize)).FontColor(Muted);
                        if (!string.IsNullOrWhiteSpace(clinic.Phone))
                            c.Item().Text($"Phone: {clinic.Phone}").FontSize(Size((float)theme.ContactLineSize)).FontColor(Muted);
                    });

                    // The barcode rides at the top right of every page, where a
                    // scanner is pointed without hunting for it.
                    // The barcode sits at the foot of the band, just above
                    // the patient block, clear of whatever the stationery
                    // prints higher up.
                    row.ConstantItem(150).AlignRight().AlignBottom().Column(c =>
                        c.Item().AlignRight().Element(e => Barcode(e, order.OrderNo, Size)));
                });

                // Page one identifies the patient in full. Later pages carry the
                // short strip instead - see ContinuationStrip.
                head.Item().ShowOnce().Element(e => PatientBlock(e, data, order, reportedOn, Size));
                head.Item().SkipOnce().Element(e => ContinuationStrip(e, order, Size));
            });

            page.Content().Column(col =>
            {
                if (!string.IsNullOrWhiteSpace(order.Remarks))
                    col.Item().PaddingBottom(6).Text(t =>
                    {
                        t.Span("Notes: ").Bold();
                        t.Span(order.Remarks!.Trim());
                    });

                foreach (var block in blocks)
                    col.Item().Element(e => Block(e, block, Size));

                // A billed test the lab could not report has to be accounted
                // for somewhere, or its absence reads as a lost page. Format A
                // prints a block for this; Format B says the same thing in its
                // own voice rather than staying silent.
                if (notReported.Count > 0)
                {
                    col.Item().PaddingTop(10).Text("NOT REPORTED").FontSize(Size((float)theme.TableHeaderSize)).Bold();
                    col.Item().PaddingTop(2).LineHorizontal(0.75f).LineColor(Rule);
                    foreach (var omission in notReported)
                        col.Item().PaddingTop(3).Text(t =>
                        {
                            t.Span($"{omission.Test}  ").FontSize(Size((float)theme.TableRowSize));
                            t.Span(omission.Reason).FontSize(Size((float)theme.TableRowSize)).FontColor(Muted);
                        });
                }

                if (qr is not null)
                    col.Item().PaddingTop(14).AlignCenter().Width(QrSize).Height(QrSize).Image(qr).FitArea();
            });

            page.Footer().PaddingTop(4).AlignCenter().Text(t =>
            {
                t.DefaultTextStyle(s => s.FontSize(Size((float)theme.ContactLineSize)).FontColor(Muted));
                t.Span("Page ");
                t.CurrentPageNumber();
                t.Span(" of ");
                t.TotalPages();
            });
        })).GeneratePdf();
    }

    /// <summary>Name, age/sex and referrer on the left, case number in the middle, the four times on the right.</summary>
    private static void PatientBlock(IContainer container, LabReportData data, LabOrder order, DateTime reportedOn,
                                     Func<float, float> size)
    {
        var patient = data.Patient;
        var ageSex = patient is not null ? $"{patient.AgeText} / {patient.Gender}" : "";

        container.Column(col =>
        {
            col.Item().Row(row =>
            {
                row.RelativeItem(2.0f).Column(c =>
                {
                    Field(c, "Name:", order.PatientName, size, 42);
                    if (ageSex.Length > 0) Field(c, "Age/Sex:", ageSex, size, 42);
                    Field(c, "Referrer:", string.IsNullOrWhiteSpace(order.ReferredBy) ? "Self" : order.ReferredBy!, size, 42);
                });

                row.RelativeItem(1.1f).Column(c => Field(c, "Case No:", order.OrderNo, size, 48));

                row.RelativeItem(1.5f).Column(c =>
                {
                    Field(c, "Registered On:", $"{order.OrderDate:dd/MM/yyyy h:mm tt}", size, 72);
                    Field(c, "Collected On:", $"{order.CollectedOn ?? order.OrderDate:dd/MM/yyyy h:mm tt}", size, 72);
                    if (order.ReceivedOn is { } received)
                        Field(c, "Received On:", $"{received:dd/MM/yyyy h:mm tt}", size, 72);
                    Field(c, "Reported On:", $"{reportedOn:dd/MM/yyyy h:mm tt}", size, 72);
                });
            });

            col.Item().PaddingTop(4).LineHorizontal(1).LineColor(Rule);
        });
    }

    /// <summary>
    /// What a continuation page says about whose results it carries.
    ///
    /// The sample this format copies prints nothing here: its second page is
    /// a column heading, two values and a QR code, with no name and no case
    /// number anywhere on it. A sheet that comes apart from the first then
    /// cannot be matched back to a patient, which is not a risk worth
    /// reproducing faithfully. One line is enough and costs a report nothing.
    /// </summary>
    private static void ContinuationStrip(IContainer container, LabOrder order, Func<float, float> size) =>
        container.Column(col =>
        {
            col.Item().Row(row =>
            {
                row.RelativeItem().Text(order.PatientName).FontSize(size(8)).Bold();
                row.ConstantItem(150).AlignRight().Text($"Case No: {order.OrderNo}").FontSize(size(8));
            });
            col.Item().PaddingTop(4).LineHorizontal(1).LineColor(Rule);
        });

    /// <summary>The department heading, the test name, and the four-column table.</summary>
    private static void Block(IContainer container, FormatBBlock block, Func<float, float> size) =>
        container.PaddingBottom(12).Column(col =>
        {
            col.Item().PaddingTop(6).AlignCenter().Text(block.Department).FontSize(size(10)).Bold();
            col.Item().AlignCenter().Text(block.TestName).FontSize(size(8.4f));

            col.Item().PaddingTop(4).Table(table =>
            {
                table.ColumnsDefinition(c =>
                {
                    c.RelativeColumn(3.4f);
                    c.RelativeColumn(1.6f);
                    c.RelativeColumn(1.8f);
                    c.RelativeColumn(2.4f);
                });

                // Repeated at the top of each page the table runs onto, so a
                // continuation page's columns are still labelled.
                table.Header(header =>
                {
                    header.Cell().Element(HeaderCell).Text("TEST");
                    header.Cell().Element(HeaderCell).Text("RESULT");
                    header.Cell().Element(HeaderCell).Text("UNIT");
                    header.Cell().Element(HeaderCell).Text("REFERENCE\nRANGE");

                    IContainer HeaderCell(IContainer c) =>
                        c.PaddingVertical(3).BorderTop(0.75f).BorderBottom(0.75f).BorderColor(Rule)
                         .DefaultTextStyle(t => t.FontSize(size(8)).Bold());
                });

                foreach (var row in block.Rows)
                {
                    if (row.IsHeading)
                    {
                        table.Cell().ColumnSpan(4).PaddingTop(5).PaddingBottom(1)
                             .Text(row.Name).FontSize(size(8.2f));
                        continue;
                    }

                    // Bold is the whole marking language here: no letter beside
                    // the value, no colour. Both the name and the value take it,
                    // which is what makes an abnormal row findable at a glance
                    // down a page of twenty.
                    table.Cell().PaddingVertical(2).PaddingLeft(6).Column(c =>
                    {
                        Mark(c.Item().Text(row.Name).FontSize(size(8.2f)), row.Abnormal);
                        if (row.Method is { } method)
                            c.Item().PaddingLeft(6).Text(t =>
                            {
                                t.Span("Method : ").FontSize(size(6.6f)).Bold();
                                t.Span(method).FontSize(size(6.6f)).FontColor(Muted);
                            });
                    });

                    Mark(table.Cell().PaddingVertical(2).Text(row.Value).FontSize(size(8.2f)), row.Abnormal);
                    table.Cell().PaddingVertical(2).Text(row.Units).FontSize(size(8.2f));
                    table.Cell().PaddingVertical(2).Text(row.Reference).FontSize(size(8.2f));
                }
            });

            if (block.Notes is { } notes)
                col.Item().PaddingTop(4).PaddingLeft(6).Text(t =>
                {
                    t.Span("Note: ").FontSize(size(7.6f)).Bold();
                    t.Span(notes).FontSize(size(7.6f));
                });

            col.Item().PaddingTop(2).LineHorizontal(0.75f).LineColor(Rule);
        });

    /// <summary>
    /// How an abnormal row is marked, and the only way it is marked: bold.
    /// No letter beside the value, no colour - colour costs nothing on screen
    /// and disappears entirely on the mono laser these reports are printed on.
    /// </summary>
    private static TextBlockDescriptor Mark(TextBlockDescriptor text, bool abnormal) =>
        abnormal ? text.Bold() : text;

    private static void Field(ColumnDescriptor col, string label, string value, Func<float, float> size, float labelWidth) =>
        col.Item().Row(row =>
        {
            row.ConstantItem(labelWidth).Text(label).FontSize(size(7.6f)).Bold();
            row.RelativeItem().Text(value).FontSize(size(7.6f)).Bold();
        });

    /// <summary>The bars themselves, with the order number spelled out underneath.</summary>
    private static void Barcode(IContainer container, string text, Func<float, float> size)
    {
        var widths = Code128.Widths(text);
        var modules = widths.Sum();
        if (modules == 0) return;

        container.Column(col =>
        {
            col.Item().Height(BarcodeHeight).Row(row =>
            {
                var bar = true;
                foreach (var width in widths)
                {
                    // One item per run, sized in proportion to the whole symbol,
                    // so the bars stay in step however wide the column ends up.
                    var item = row.RelativeItem(width / (float)modules);
                    if (bar) item.Background(Ink);
                    bar = !bar;
                }
            });

            col.Item().AlignCenter().Text(text).FontSize(size(6.4f)).FontColor(Muted);
        });
    }

    /// <summary>
    /// The order number as a QR code, or null if it cannot be produced. It
    /// carries the order number and nothing else: there is no public page for
    /// a patient to open, and a QR that resolves to nothing is worse than a
    /// number somebody can read.
    /// </summary>
    private static byte[]? QrPng(string orderNo)
    {
        if (string.IsNullOrWhiteSpace(orderNo)) return null;

        try
        {
            using var generator = new QRCodeGenerator();
            using var qrData = generator.CreateQrCode(orderNo, QRCodeGenerator.ECCLevel.M);
            return new PngByteQRCode(qrData).GetGraphic(8);
        }
        catch
        {
            // A report missing its QR code still reports the results. Losing
            // the whole document over the decoration would be the worse trade.
            return null;
        }
    }
}
