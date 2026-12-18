using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Printing;

/// <summary>
/// Prints a lab report in whichever layout the clinic picked.
///
/// Every laboratory's report sheet looks different, and a clinic coming off
/// paper wants the one its own doctors already read rather than ours. So the
/// layout is a setting: one document per format, chosen here, and nothing
/// that prints a report needs to know which of them it got.
///
/// Adding the next clinic's format means a new document, a new member on
/// <see cref="LabReportFormat"/> and a line in the switch below - no edit to
/// the formats already here. What they all share - which results print, what
/// counts as abnormal, which tests went unreported - stays in
/// <see cref="LabReportDocument"/>'s projection helpers, so a change to any
/// of that cannot apply to one format and not another.
/// </summary>
public static class LabReportPrinter
{
    /// <summary>
    /// Five lines, in points: how much further down every format starts its first box than the
    /// heading alone needs. A pre-printed letterhead's own heading runs to about 4.9cm (138pt),
    /// and all three formats now start below that.
    /// </summary>
    internal const float FirstBoxDrop = 60;

    /// <summary>
    /// What stays clear at the foot of every page when the header is off, page margin included -
    /// about 3.5cm. Letterhead paper that prints its own heading prints its own address at the
    /// bottom too (3.2cm on the sheet this was measured from), and results must not run over it.
    /// </summary>
    internal const float StationeryFooter = 100;

    /// <summary>
    /// The tests a print is limited to, from the ids the counter ticked: null when it is the
    /// whole order (nothing ticked, or every test with results ticked), which also lists the
    /// tests the lab could not report. A test not on the order, or one with no results, is
    /// refused rather than quietly dropped, so a print never leaves out a test the counter
    /// believes it asked for.
    /// </summary>
    public static IReadOnlySet<Guid>? ChooseTests(LabOrder order, IReadOnlyCollection<Guid>? tests)
    {
        if (tests is null || tests.Count == 0) return null;

        var printable = order.Reports.Where(r => !r.IsDeleted && HasResults(r)).Select(r => r.Id).ToHashSet();
        foreach (var id in tests.Distinct())
        {
            var test = order.Reports.FirstOrDefault(r => r.Id == id && !r.IsDeleted)
                ?? throw new InvalidOperationException(
                    $"One of the tests chosen is not on order {order.OrderNo}. Open the order again and choose once more.");
            if (!printable.Contains(id))
                throw new InvalidOperationException($"{test.ReportName} has no results to print.");
        }

        return printable.IsSubsetOf(tests) ? null : tests.ToHashSet();
    }

    /// <summary>A test with at least one result typed: what makes it a section of the report.</summary>
    private static bool HasResults(LabOrderReport r) =>
        r.Results.Any(x => !x.IsDeleted && !string.IsNullOrWhiteSpace(x.ResultValue));

    /// <param name="format">The clinic's choice, from <see cref="DocumentTheme.LabReportFormat"/>.</param>
    /// <param name="letterhead">
    /// Null follows the clinic's own setting; true or false is one print
    /// overriding it. Every format honours it, for the footer as well as the
    /// heading: off, neither prints and the space for both is left clear.
    /// </param>
    /// <param name="newPagePerTest">
    /// Each test starts a page of its own, as a report complete in itself: its own patient
    /// boxes, signature and page count ("Page 1 of 2" counts that test's pages), so the
    /// pages can be handed out separately. The tests the lab could not report are listed
    /// after the last one. False runs the tests on, as the report always has.
    /// </param>
    public static byte[] Generate(LabReportFormat format, LabReportData data, ClinicProfile clinic,
                                  DocumentTheme theme, DateTime printedAt, bool? letterhead = null,
                                  bool newPagePerTest = false)
    {
        var tests = LabReportDocument.Sections(data).Count;
        if (!newPagePerTest || tests < 2)
            return Compose(format, data, clinic, theme, printedAt, letterhead).GeneratePdf();

        // One document per test, in the order the report prints them. Sections keeps only the
        // tests with something to print, so the ids are taken the same way.
        var printable = data.Reports
            .Where(HasResults)
            .OrderBy(r => r.CreatedAt).ThenBy(r => r.ReportName)
            .Select(r => r.Id)
            .ToList();

        var documents = printable.Select((id, i) => Compose(format,
            data with { Only = new HashSet<Guid> { id }, ListNotReported = data.ListNotReported && i == printable.Count - 1 },
            clinic, theme, printedAt, letterhead)).ToArray();

        return Document.Merge(documents).UseOriginalPageNumbers().GeneratePdf();
    }

    private static IDocument Compose(LabReportFormat format, LabReportData data, ClinicProfile clinic,
                                     DocumentTheme theme, DateTime printedAt, bool? letterhead) =>
        format switch
        {
            LabReportFormat.B => LabReportFormatB.Compose(data, clinic, theme, printedAt, letterhead),
            LabReportFormat.C => LabReportFormatC.Compose(data, clinic, theme, printedAt, letterhead),

            // Format A is the default in both senses: it is what the product
            // printed before the choice existed, and it is what a value this
            // build does not recognise falls back to. A report that prints in
            // the wrong layout is a complaint; one that throws is a patient
            // waiting at the counter.
            _ => LabReportDocument.Compose(data, clinic, theme, printedAt, letterhead)
        };
}
