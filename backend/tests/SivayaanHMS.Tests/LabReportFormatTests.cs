using SivayaanHMS.Core;
using SivayaanHMS.Data;
using SivayaanHMS.Printing;

namespace SivayaanHMS.Tests;

/// <summary>
/// The seam: which layout a report prints in, and that picking one cannot
/// change what any other clinic already gets.
/// </summary>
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
}
