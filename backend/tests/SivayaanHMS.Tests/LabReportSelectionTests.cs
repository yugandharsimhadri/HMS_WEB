using SivayaanHMS.Core;
using SivayaanHMS.Data;
using SivayaanHMS.Printing;

namespace SivayaanHMS.Tests;

/// <summary>
/// Printing some of an order's tests, and each test on a page of its own. Printing every test,
/// running on, stays exactly what it was: nothing ticked is the old print.
/// </summary>
[Trait("Category", TestCategory.Dev)]
public sealed class LabReportSelectionTests
{
    private static readonly DateTime Printed = new(2026, 12, 17, 11, 0, 0);

    private sealed record Sample(LabReportData Data, ClinicProfile Clinic, LabOrderReport Sugar,
                                 LabOrderReport Thyroid, LabOrderReport Culture);

    /// <summary>Two tests with results and one the lab could not report.</summary>
    private static Sample Order()
    {
        var order = new LabOrder
        {
            OrderNo = "LAB00042", OrderDate = Printed.AddHours(-3), PatientName = "Anitha Rao", PatientNo = "P00088",
            ReferredBy = "Dr. Priya Nair", CollectedOn = Printed.AddHours(-3), Status = LabOrderStatus.Verified,
        };

        LabOrderReport Test(string name, int minute, params (string Analyte, string Value)[] results)
        {
            var report = new LabOrderReport
            {
                Id = Guid.NewGuid(), ReportId = Guid.NewGuid(), ReportName = name, Amount = 200,
                CreatedAt = Printed.AddMinutes(minute),
            };
            foreach (var (analyte, value) in results)
                report.Results.Add(new LabResult
                {
                    AnalyteId = Guid.NewGuid(), AnalyteName = analyte, ResultValue = value, Units = "",
                    ReferenceRangeDisplay = "", Flag = LabResultFlag.Normal, EnteredOn = Printed.AddMinutes(-30),
                    VerifiedOn = Printed.AddMinutes(-10), VerifiedBy = "Lakshmi (Lab)",
                });
            order.Reports.Add(report);
            return report;
        }

        var sugar = Test("Random Blood Sugar (RBS)", 1, ("Random Blood Sugar", "96"));
        var thyroid = Test("Thyroid Profile", 2, ("T3", "1.2"), ("T4", "8.1"), ("TSH", "2.4"));
        var culture = Test("Urine Culture", 3);
        culture.CancelledOn = Printed.AddHours(-1);
        culture.CancelReason = "Sample leaked in transit";

        var data = new LabReportData(order,
            new Patient { Name = "Anitha Rao", PatientNo = "P00088", Age = 41, Gender = Gender.Female },
            new Dictionary<(Guid, Guid), int>(), new Dictionary<Guid, string>());

        return new Sample(data, new ClinicProfile { Name = "Sunrise Clinic", AddressLine = "MG Road", Phone = "0866 2412345" },
                          sugar, thyroid, culture);
    }

    [Fact]
    public void Nothing_ticked_or_every_test_ticked_is_the_whole_order()
    {
        var s = Order();

        Assert.Null(LabReportPrinter.ChooseTests(s.Data.Order, null));
        Assert.Null(LabReportPrinter.ChooseTests(s.Data.Order, []));

        // The culture has nothing to print, so ticking both of the others is the whole order:
        // its "not reported" line still prints.
        Assert.Null(LabReportPrinter.ChooseTests(s.Data.Order, [s.Sugar.Id, s.Thyroid.Id]));
    }

    [Fact]
    public void Ticking_some_tests_prints_only_those_and_leaves_out_the_not_reported_list()
    {
        var s = Order();

        var only = LabReportPrinter.ChooseTests(s.Data.Order, [s.Thyroid.Id]);
        Assert.Equal([s.Thyroid.Id], only!);

        var data = s.Data with { Only = only, ListNotReported = false };
        Assert.Equal(["Thyroid Profile"], LabReportDocument.Sections(data).Select(x => x.Title));
        Assert.Empty(LabReportDocument.NotReported(data));

        // The whole order, for comparison: both tests and the culture accounted for.
        Assert.Equal(2, LabReportDocument.Sections(s.Data).Count);
        Assert.Equal("Sample leaked in transit", Assert.Single(LabReportDocument.NotReported(s.Data)).Reason);
    }

    [Fact]
    public void A_test_not_on_the_order_or_with_nothing_to_print_is_refused()
    {
        var s = Order();

        var stranger = Assert.Throws<InvalidOperationException>(() =>
            LabReportPrinter.ChooseTests(s.Data.Order, [s.Sugar.Id, Guid.NewGuid()]));
        Assert.Contains("not on order LAB00042", stranger.Message);

        var culture = Assert.Throws<InvalidOperationException>(() =>
            LabReportPrinter.ChooseTests(s.Data.Order, [s.Culture.Id]));
        Assert.Equal("Urine Culture has no results to print.", culture.Message);

        s.Sugar.IsDeleted = true;
        Assert.Throws<InvalidOperationException>(() => LabReportPrinter.ChooseTests(s.Data.Order, [s.Sugar.Id]));
    }

    [Theory]
    [InlineData(LabReportFormat.A)]
    [InlineData(LabReportFormat.B)]
    [InlineData(LabReportFormat.C)]
    public void Each_test_on_a_new_page_gives_every_test_its_own_page(LabReportFormat format)
    {
        var s = Order();
        var theme = new DocumentTheme();

        var runOn = LabReportPrinter.Generate(format, s.Data, s.Clinic, theme, Printed);
        var apart = LabReportPrinter.Generate(format, s.Data, s.Clinic, theme, Printed, newPagePerTest: true);

        // Two short tests share one page when they run on; apart, each has one of its own.
        Assert.Equal(1, PdfContent.PageCount(runOn));
        Assert.Equal(2, PdfContent.PageCount(apart));
    }

    [Theory]
    [InlineData(LabReportFormat.A)]
    [InlineData(LabReportFormat.B)]
    [InlineData(LabReportFormat.C)]
    public void One_test_prints_the_same_with_or_without_a_new_page(LabReportFormat format)
    {
        var s = Order();
        var theme = new DocumentTheme();
        var one = s.Data with { Only = new HashSet<Guid> { s.Sugar.Id }, ListNotReported = false };

        Assert.Equal(
            PdfContent.PageCount(LabReportPrinter.Generate(format, one, s.Clinic, theme, Printed)),
            PdfContent.PageCount(LabReportPrinter.Generate(format, one, s.Clinic, theme, Printed, newPagePerTest: true)));
    }
}
