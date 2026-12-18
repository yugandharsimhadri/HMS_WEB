using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Printing;

/// <summary>One printed line: a result, or a sub-heading grouping the results under it.</summary>
/// <param name="IsHeading">True for a sub-heading, which fills the row across all four columns.</param>
public sealed record FormatCRow(string Name, string Value, string Units, string Reference, bool Abnormal, bool IsHeading)
{
    /// <summary>A sub-heading row - PT WITH INR, ACTIVATED PARTIAL THROMBOPLASTIN.</summary>
    public static FormatCRow Heading(string name) => new(name, "", "", "", false, true);
}

/// <summary>One test on the report: its department, its name, its lines and any note.</summary>
public sealed record FormatCBlock(string Department, string TestName, IReadOnlyList<FormatCRow> Rows, string? Notes);

/// <summary>
/// The second of the two outside layouts this product reproduces, and the
/// plainer of them.
///
/// Where Format B is a laboratory's own stationery - barcode, QR, four tight
/// columns - this one reads like a letter: a ruled box of patient and billing
/// details at the top, a single ruled column header, each test under a centred
/// department and name, and a signed-off footer that ends with
/// "****** END OF REPORT ******" so a reader knows no page is missing. It is
/// set in a serif face throughout, which is the sample's most obvious signature
/// and the one thing a lab would notice straight away if it were wrong.
///
/// Three things it deliberately does not copy from the sheets it was taken
/// from, all recorded in docs/PARITY_PATHOLOGY_LAB.md:
///
/// - The sample's own department names are inconsistent - one sheet reads
///   "DEPARTMENT OF BIO CHEMISTRY" where the rest read "BIOCHEMISTRY". Here the
///   heading comes from the test master's Department field, so every sheet from
///   one clinic agrees with every other.
/// - Its "Note :" line is the same sentence on every report, typed by hand.
///   Here it is the report's own note, printed only when there is one.
/// - A billed test the lab could not report is listed rather than passed over
///   in silence, as in Formats A and B.
/// </summary>
public static class LabReportFormatC
{
    private const string Ink = "#1A1A1A";
    private const string Muted = "#555555";
    private const string Rule = "#333333";

    /// <summary>
    /// The band at the top of every page that the pre-printed stationery's
    /// heading occupies. Shorter than Format B's, because this sample's own
    /// letterhead is shallower and the boxed patient block starts higher. Both
    /// carry the five lines every format adds.
    /// </summary>
    private const float LetterheadHeight = 108 + LabReportPrinter.FirstBoxDrop;

    /// <summary>
    /// A serif face throughout: the sample is set in one, and it is the
    /// difference a lab sees first. The clinic's configured print font drives
    /// every other document; here it would make the report a different one.
    /// </summary>
    private const string Serif = "Times New Roman";

    /// <summary>
    /// The four columns, as fractions of the width. The reference range is
    /// given room because this sample's ranges carry their units as well as
    /// their bounds ("0.6 - 1.3 mg/dl"), and a wrapped range is hard to read.
    /// </summary>
    private const float ColInvestigation = 2.6f;

    private const float ColResult = 1.6f;

    private const float ColUnits = 1.2f;

    private const float ColReference = 2.0f;

    /// <summary>
    /// The report as this format lays it out. Pure, so what the format decides
    /// can be tested without reading a PDF back.
    /// </summary>
    public static IReadOnlyList<FormatCBlock> Blocks(LabReportData data) =>
        LabReportDocument.Sections(data)
            .Select(section => new FormatCBlock(
                Department(section.Department), section.Title, RowsOf(section, data.Analytes), section.Notes))
            .ToList();

    /// <summary>
    /// "Biochemistry" becomes "DEPARTMENT OF BIOCHEMISTRY". The department has
    /// already been resolved by <see cref="LabReportDocument.Sections"/> - the
    /// test's own, else the one its category implies, else the category. A test
    /// with none of those prints the generic heading rather than the word
    /// DEPARTMENT followed by nothing.
    /// </summary>
    public static string Department(string? department) =>
        string.IsNullOrWhiteSpace(department)
            ? "DEPARTMENT OF PATHOLOGY"
            : $"DEPARTMENT OF {department.Trim().ToUpperInvariant()}";

    /// <summary>
    /// The sign-off line under the signature: name, then qualification and
    /// registration number on one line, as the sample runs them together
    /// ("MD Pathology,Reg.No:84423."). Empty when the clinic has named no
    /// signatory, in which case nothing is signed.
    /// </summary>
    public static string Credentials(ClinicProfile clinic) =>
        string.Join(", ", new[] { clinic.LabSignatoryQualification, clinic.LabSignatoryDesignation }
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p.Trim()));

    /// <summary>
    /// A panel's rows, with sub-headings where the shared rule puts them.
    /// Format C prints no method line, so the analyte's method is dropped here
    /// rather than carried and ignored.
    /// </summary>
    private static IReadOnlyList<FormatCRow> RowsOf(
        LabReportSection section, IReadOnlyDictionary<Guid, LabAnalyteInfo> analytes) =>
        LabReportDocument.Grouped(section, analytes)
            .Select(l => l.Heading is { } heading
                ? FormatCRow.Heading(heading)
                : new FormatCRow(l.Line!.Test, l.Line.Value, l.Line.Units, l.Line.Reference, l.Line.Abnormal, false))
            .ToList();

    /// <inheritdoc cref="LabReportDocument.Generate"/>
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
        var blocks = Blocks(data);
        var notReported = LabReportDocument.NotReported(data);
        var delta = (float)theme.PrintFontSizeDelta;
        float Size(float s) => Math.Max(5, s + delta);
        var showLetterhead = letterhead ?? theme.PrintLetterhead;
        var logo = Wpf.DecodeLogo(theme);

        var results = data.Reports.SelectMany(r => r.Results).Where(r => !r.IsDeleted).ToList();
        var reportedOn = results.Select(r => r.VerifiedOn).Where(v => v is not null).Max() ?? printedAt;

        return Document.Create(container => container.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(30);
            if (!showLetterhead) page.MarginBottom(LabReportPrinter.StationeryFooter);
            page.DefaultTextStyle(t => t.FontFamily(Serif).FontSize(Size((float)theme.BodyTextSize)).FontColor(Ink));

            page.Header().Column(head =>
            {
                // The band the pre-printed heading sits in. It keeps its height
                // whether or not anything is printed into it, so a sheet from a
                // letterhead tray and a sheet from a plain one line up exactly.
                head.Item().Height(LetterheadHeight).Row(row =>
                {
                    if (showLetterhead && logo is not null)
                        row.ConstantItem(90).MaxHeight(50).AlignTop().Image(logo).FitArea();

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
                });

                // The boxed block and the column header repeat on every page.
                // Unlike Format B's sample, this one's continuation pages are
                // not anonymous - the box carries the patient on each of them,
                // which is the behaviour to keep.
                head.Item().Element(e => PatientBox(e, data, order, reportedOn, printedAt, Size));
                head.Item().Element(e => ColumnHeader(e, Size, theme));
            });

            page.Content().PaddingTop(6).Column(col =>
            {
                foreach (var block in blocks)
                    col.Item().Element(e => Block(e, block, Size, theme));

                // A billed test the lab could not report has to be accounted
                // for somewhere, or its absence reads as a lost page.
                if (notReported.Count > 0)
                {
                    col.Item().PaddingTop(12).AlignCenter()
                       .Text("NOT REPORTED").FontSize(Size((float)theme.TableHeaderSize)).Bold();
                    foreach (var omission in notReported)
                        col.Item().PaddingTop(3).Text(t =>
                        {
                            t.Span($"{omission.Test}  ").FontSize(Size((float)theme.TableRowSize));
                            t.Span(omission.Reason).FontSize(Size((float)theme.TableRowSize)).FontColor(Muted);
                        });
                }

                // The sample's closing line. It exists so a reader can tell a
                // complete report from one that lost its last page, which is
                // worth keeping exactly as it is written.
                col.Item().PaddingTop(14).AlignCenter()
                   .Text("****** END OF REPORT ******").FontSize(Size((float)theme.TableRowSize)).Bold();

                col.Item().PaddingTop(26).Element(e => SignOff(e, clinic, Size));
            });

            // Not with the header off: the stationery has its own footer there.
            if (showLetterhead) page.Footer().PaddingTop(4).AlignRight().Text(t =>
            {
                t.DefaultTextStyle(s => s.FontSize(Size((float)theme.ContactLineSize)).FontColor(Muted));
                t.Span("Page ");
                t.CurrentPageNumber();
                t.Span(" of ");
                t.TotalPages();
            });
        }));
    }

    /// <summary>
    /// The ruled box: who the patient is on the left, what was billed and when
    /// on the right. Two columns of "LABEL : value", which is the sample's
    /// arrangement and the reason the colon is a column of its own - the values
    /// line up under each other however long the labels are.
    /// </summary>
    private static void PatientBox(IContainer container, LabReportData data, LabOrder order, DateTime reportedOn,
                                   DateTime printedAt, Func<float, float> size)
    {
        var patient = data.Patient;
        var genderAge = patient is not null ? $"{patient.Gender}/{patient.AgeText}" : "";

        container.Border(0.9f).BorderColor(Rule).Padding(4).Row(row =>
        {
            row.RelativeItem().Column(c =>
            {
                if (patient is not null) Field(c, "PATIENT ID", patient.PatientNo, size);
                Field(c, "NAME", order.PatientName, size);
                if (genderAge.Length > 0) Field(c, "GENDER / AGE", genderAge, size);
                if (patient is not null && !string.IsNullOrWhiteSpace(patient.Phone))
                    Field(c, "MOBILE NO", patient.Phone, size);
                Field(c, "REF DR.", string.IsNullOrWhiteSpace(order.ReferredBy) ? "Self" : order.ReferredBy!, size);
            });

            row.RelativeItem().Column(c =>
            {
                Field(c, "BILL NO", order.OrderNo, size);
                Field(c, "BILL DATE", $"{order.OrderDate:dd-MM-yyyy h:mm tt}", size);
                Field(c, "COLLECTED ON", $"{order.CollectedOn ?? order.OrderDate:dd-MM-yyyy h:mm tt}", size);
                Field(c, "REPORTED ON", $"{reportedOn:dd-MM-yyyy h:mm tt}", size);
                Field(c, "PRINTED ON", $"{printedAt:dd-MM-yyyy h:mm tt}", size);
            });
        });
    }

    /// <summary>The one ruled column header, repeated at the top of every page.</summary>
    private static void ColumnHeader(IContainer container, Func<float, float> size, DocumentTheme theme) =>
        container.PaddingTop(3).Column(col =>
        {
            col.Item().Row(row =>
            {
                Head(row, ColInvestigation, "Investigation", false);
                Head(row, ColResult, "Result", true);
                Head(row, ColUnits, "Units", true);
                Head(row, ColReference, "Biological Reference Range", true);
            });

            col.Item().PaddingTop(2).LineHorizontal(0.9f).LineColor(Rule);

            void Head(RowDescriptor row, float width, string text, bool centred)
            {
                var cell = row.RelativeItem(width);
                (centred ? cell.AlignCenter() : cell)
                    .Text(text).FontSize(size((float)theme.TableHeaderSize)).Bold();
            }
        });

    /// <summary>
    /// One test: its department and name, then its rows.
    ///
    /// A table rather than plain rows, so that the department and the test name
    /// are a repeating header. A panel of twenty-seven analytes runs past the
    /// foot of a page, and without this its continuation would be a column of
    /// results with no test named above them - the reader cannot tell what they
    /// are looking at, and the sample gives no guidance because none of its
    /// sheets is long enough to split.
    /// </summary>
    private static void Block(IContainer container, FormatCBlock block, Func<float, float> size, DocumentTheme theme) =>
        container.PaddingBottom(10).Column(col =>
        {
            col.Item().Table(table =>
            {
                table.ColumnsDefinition(c =>
                {
                    c.RelativeColumn(ColInvestigation);
                    c.RelativeColumn(ColResult);
                    c.RelativeColumn(ColUnits);
                    c.RelativeColumn(ColReference);
                });

                table.Header(header => header.Cell().ColumnSpan(4).Column(c =>
                {
                    c.Item().PaddingTop(6).AlignCenter()
                     .Text(block.Department).FontSize(size((float)theme.TableHeaderSize)).Bold();
                    c.Item().PaddingTop(4).PaddingBottom(2).AlignCenter()
                     .Text(block.TestName.ToUpperInvariant()).FontSize(size((float)theme.TableHeaderSize)).Bold();
                }));

                foreach (var r in block.Rows)
                {
                    if (r.IsHeading)
                    {
                        table.Cell().ColumnSpan(4).PaddingTop(7)
                             .Text(r.Name).FontSize(size((float)theme.TableRowSize)).Bold();
                        continue;
                    }

                    table.Cell().PaddingTop(5)
                         .Text(r.Name).FontSize(size((float)theme.TableRowSize)).Bold();

                    // The sample marks nothing: no letter, no colour, no rule.
                    // An out-of-range value is bold, exactly as in Format B, so
                    // the two formats agree about what stands out even though
                    // they agree about little else.
                    Mark(table.Cell().PaddingTop(5).AlignCenter()
                              .Text(r.Value).FontSize(size((float)theme.TableRowSize)), r.Abnormal);

                    table.Cell().PaddingTop(5).AlignCenter()
                         .Text(r.Units).FontSize(size((float)theme.TableRowSize));
                    table.Cell().PaddingTop(5).AlignCenter()
                         .Text(r.Reference).FontSize(size((float)theme.TableRowSize));
                }

                if (!string.IsNullOrWhiteSpace(block.Notes))
                {
                    var notes = block.Notes.Trim();
                    table.Cell().ColumnSpan(4).EnsureSpace(LabReportDocument.SummarySpace(notes))
                         .PaddingTop(5).PaddingLeft(10).Text(t =>
                         {
                             t.DefaultTextStyle(s => s.FontSize(size((float)theme.TableRowSize - 0.5f)).Italic());
                             t.Span(LabReportDocument.SummaryLabel("Summary :", notes)).Bold();
                             t.Span(notes);
                         });
                }
            });
        });

    /// <summary>
    /// Who ran the test and who stands behind it. The sample puts the
    /// technician on the left and the pathologist on the right; a clinic that
    /// has named no signatory signs nothing rather than printing an empty rule
    /// for someone to sign over.
    /// </summary>
    private static void SignOff(IContainer container, ClinicProfile clinic, Func<float, float> size) =>
        container.Row(row =>
        {
            row.RelativeItem().AlignBottom()
               .Text("Lab Technician").FontSize(size(8.5f)).Bold();

            if (string.IsNullOrWhiteSpace(clinic.LabSignatoryName)) return;

            row.ConstantItem(210).AlignRight().AlignBottom().Column(c =>
            {
                c.Item().AlignRight().Text(clinic.LabSignatoryName.Trim()).FontSize(size(8.5f)).Bold();

                var credentials = Credentials(clinic);
                if (credentials.Length > 0)
                    c.Item().AlignRight().Text(credentials).FontSize(size(7.5f));
            });
        });

    private static TextBlockDescriptor Mark(TextBlockDescriptor text, bool abnormal) =>
        abnormal ? text.Bold() : text;

    /// <summary>"LABEL : value", with the colon in a column of its own so values line up.</summary>
    private static void Field(ColumnDescriptor col, string label, string value, Func<float, float> size) =>
        col.Item().PaddingBottom(1.5f).Row(row =>
        {
            row.ConstantItem(78).Text(label).FontSize(size(7.5f)).Bold();
            row.ConstantItem(8).Text(":").FontSize(size(7.5f));
            row.RelativeItem().Text(value).FontSize(size(7.5f));
        });
}
