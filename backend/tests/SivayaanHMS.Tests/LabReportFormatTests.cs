using SivayaanHMS.Core;
using SivayaanHMS.Data;
using SivayaanHMS.Printing;

namespace SivayaanHMS.Tests;

/// <summary>
/// The seam: which layout a report prints in, and that picking one cannot
/// change what any other clinic already gets.
/// </summary>
[Trait("Category", TestCategory.Dev)]
public sealed class LabReportFormatTests
{
    private static readonly DateTime Printed = new(2026, 12, 11, 21, 21, 0);

    private static (LabReportData Data, ClinicProfile Clinic) Sample()
    {
        var reportId = Guid.NewGuid();
        var analyteId = Guid.NewGuid();

        var order = new LabOrder
        {
            OrderNo = "LAB00007", OrderDate = Printed.AddHours(-2), PatientName = "Ravi Kumar",
            PatientNo = "P00017", ReferredBy = "Dr. Priya Nair", CollectedOn = Printed.AddHours(-2),
            Status = LabOrderStatus.Verified,
        };

        var report = new LabOrderReport { ReportId = reportId, ReportName = "Random Blood Sugar (RBS)", Amount = 150, CreatedAt = Printed };
        report.Results.Add(new LabResult
        {
            AnalyteId = analyteId, AnalyteName = "Random Blood Sugar", ResultValue = "88", Units = "mg/dl",
            ReferenceRangeDisplay = "70 - 140", Flag = LabResultFlag.Normal, EnteredOn = Printed.AddMinutes(-30),
            VerifiedOn = Printed.AddMinutes(-10), VerifiedBy = "Lakshmi (Lab)",
        });
        order.Reports.Add(report);

        var data = new LabReportData(
            order,
            new Patient { Name = "Ravi Kumar", PatientNo = "P00017", Age = 65, Gender = Gender.Male },
            new Dictionary<(Guid, Guid), int> { [(reportId, analyteId)] = 0 },
            new Dictionary<Guid, string> { [reportId] = "Biochemistry" },
            new Dictionary<Guid, LabAnalyteInfo> { [analyteId] = new("Biochemistry", "Hexokinase") });

        return (data, new ClinicProfile { Name = "Sunrise Clinic & Diagnostics", AddressLine = "MG Road", Phone = "0866 2412345" });
    }

    /// <summary>
    /// What a document is, in terms that survive a second generation of it.
    /// The bytes do not: QuestPDF stamps a creation time into every PDF, so
    /// generating the same report twice gives two different byte arrays. The
    /// page count and the set of point sizes are the document's shape, and
    /// the two formats have thoroughly different ones.
    /// </summary>
    private static string Shape(byte[] pdf) =>
        $"{PdfContent.PageCount(pdf)}|{string.Join(",", PdfContent.FontSizes(pdf).Select(s => s.ToString("0.##")))}";

    [Fact]
    public void A_clinic_that_never_picks_a_format_gets_the_one_it_always_printed()
    {
        // The whole point of the default. A clinic that never opens Settings
        // must not find its reports redesigned by an upgrade.
        Assert.Equal(LabReportFormat.A, new DocumentTheme().LabReportFormat);

        var (data, clinic) = Sample();
        var theme = new DocumentTheme();

        Assert.Equal(
            Shape(LabReportDocument.Generate(data, clinic, theme, Printed)),
            Shape(LabReportPrinter.Generate(theme.LabReportFormat, data, clinic, theme, Printed)));
    }

    [Fact]
    public void Picking_format_B_prints_the_other_document()
    {
        var (data, clinic) = Sample();
        var theme = new DocumentTheme();

        var a = LabReportPrinter.Generate(LabReportFormat.A, data, clinic, theme, Printed);
        var b = LabReportPrinter.Generate(LabReportFormat.B, data, clinic, theme, Printed);

        Assert.Equal(Shape(LabReportFormatB.Generate(data, clinic, theme, Printed)), Shape(b));
        Assert.NotEqual(Shape(a), Shape(b));
    }

    [Fact]
    public void A_format_this_build_does_not_know_falls_back_rather_than_throwing()
    {
        // A clinic's settings row can outlive the build reading it - a
        // downgrade, or a database restored from a newer install. A report
        // that prints in the wrong layout is a complaint; one that throws is
        // a patient waiting at the counter.
        var (data, clinic) = Sample();
        var theme = new DocumentTheme();

        var unknown = LabReportPrinter.Generate((LabReportFormat)97, data, clinic, theme, Printed);

        Assert.Equal(Shape(LabReportDocument.Generate(data, clinic, theme, Printed)), Shape(unknown));
    }

    [Fact]
    public void Every_format_honours_the_header_switch()
    {
        var (data, clinic) = Sample();

        foreach (var format in new[] { LabReportFormat.A, LabReportFormat.B })
        {
            var on = LabReportPrinter.Generate(format, data, clinic, new DocumentTheme(), Printed, letterhead: true);
            var off = LabReportPrinter.Generate(format, data, clinic, new DocumentTheme(), Printed, letterhead: false);

            Assert.NotEqual(on.Length, off.Length);
        }
    }

    [Fact]
    public void The_format_follows_the_theme_when_the_print_does_not_override_it()
    {
        var (data, clinic) = Sample();
        var theme = new DocumentTheme { LabReportFormat = LabReportFormat.B };

        Assert.Equal(
            Shape(LabReportFormatB.Generate(data, clinic, theme, Printed)),
            Shape(LabReportPrinter.Generate(theme.LabReportFormat, data, clinic, theme, Printed)));
    }

    /// <summary>
    /// Letterhead paper has its own address at the foot, so with the header off the
    /// footer goes too. Its size is set to one nothing else on the page uses.
    /// </summary>
    [Theory]
    [InlineData(LabReportFormat.B)]
    [InlineData(LabReportFormat.C)]
    public void The_footer_goes_with_the_header(LabReportFormat format)
    {
        var (data, clinic) = Sample();
        clinic = new ClinicProfile { Name = "" };
        var theme = new DocumentTheme { ContactLineSize = 6.35 };

        bool HasFooter(bool header) => PdfContent.FontSizes(
            LabReportPrinter.Generate(format, data, clinic, theme, Printed, header)).Any(s => Math.Abs(s - 6.35) < 0.02);

        Assert.True(HasFooter(header: true));
        Assert.False(HasFooter(header: false));
    }

    /// <summary>
    /// The foot of the page is kept clear for the stationery's address, so a long
    /// report turns the page sooner with the header off than with it on.
    /// </summary>
    [Theory]
    [InlineData(LabReportFormat.A)]
    [InlineData(LabReportFormat.B)]
    [InlineData(LabReportFormat.C)]
    public void The_foot_of_the_page_is_left_clear_with_the_header_off(LabReportFormat format)
    {
        int FirstSplit(bool header)
        {
            for (var rows = 5; rows < 60; rows++)
            {
                var (data, clinic) = Sample();
                for (var n = 1; n < rows; n++)
                    data.Order.Reports.Single().Results.Add(new LabResult
                    {
                        AnalyteId = Guid.NewGuid(), AnalyteName = $"Analyte {n}", ResultValue = "88", Units = "mg/dl",
                        ReferenceRangeDisplay = "70 - 140", Flag = LabResultFlag.Normal, EnteredOn = Printed,
                    });
                if (PdfContent.PageCount(LabReportPrinter.Generate(format, data, clinic, new DocumentTheme(), Printed, header)) > 1)
                    return rows;
            }
            return 60;
        }

        Assert.True(FirstSplit(header: false) < FirstSplit(header: true));
    }

    /// <summary>
    /// Wherever a page happens to end, a test with a summary must still print:
    /// the summary asks for room before it starts, and a layout that asks for
    /// more than a page has throws instead of printing. Set
    /// SIVAYAANHMS_SAMPLE_PDF_DIR to keep the sheets and look at the breaks.
    /// </summary>
    [Theory]
    [InlineData(LabReportFormat.A)]
    [InlineData(LabReportFormat.B)]
    [InlineData(LabReportFormat.C)]
    public void A_summary_prints_wherever_the_page_ends(LabReportFormat format)
    {
        var dir = Environment.GetEnvironmentVariable("SIVAYAANHMS_SAMPLE_PDF_DIR");
        var several = "SUMLINE one\nSUMLINE two\nSUMLINE three\nSUMLINE four";
        var endless = string.Join("\n", Enumerable.Range(1, 120).Select(n => $"SUMLINE {n}"));

        foreach (var header in new[] { true, false })
        {
            for (var rows = 8; rows <= 45; rows++)
            {
                var pdf = Print(rows, several, header);
                Assert.True(PdfContent.PageCount(pdf) >= 1);
                if (!string.IsNullOrWhiteSpace(dir))
                    File.WriteAllBytes(Path.Combine(dir, $"summary-{format}-{(header ? "on" : "off")}-{rows:00}.pdf"), pdf);
            }

            // Longer than any page: it has to split, not fail.
            Assert.True(PdfContent.PageCount(Print(20, endless, header)) > 1);
        }

        byte[] Print(int rows, string summary, bool header)
        {
            var (data, clinic) = Sample();
            var report = data.Order.Reports.Single();
            report.Notes = summary;
            for (var n = 1; n < rows; n++)
                report.Results.Add(new LabResult
                {
                    AnalyteId = Guid.NewGuid(), AnalyteName = $"Analyte {n}", ResultValue = "88", Units = "mg/dl",
                    ReferenceRangeDisplay = "70 - 140", Flag = LabResultFlag.Normal, EnteredOn = Printed,
                });
            return LabReportPrinter.Generate(format, data, clinic, new DocumentTheme(), Printed, header);
        }
    }
}
