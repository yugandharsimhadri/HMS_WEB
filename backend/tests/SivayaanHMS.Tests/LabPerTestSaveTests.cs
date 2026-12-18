using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Tests;

/// <summary>
/// The lab counter saves one test at a time. A blank clears a stored result,
/// which is what makes cancelling an already-entered test possible at all —
/// the bulk save dropped blanks before writing, so "clear the results before
/// cancelling this test" could never be carried out.
/// </summary>
[Trait("Category", TestCategory.QA)]
public sealed class LabPerTestSaveTests : IAsyncLifetime
{
    private readonly TestDb _db = new();
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly PackageClock _clock = new(DateTime.Today.AddHours(10));
    private readonly Guid _patient = Guid.NewGuid();
    private readonly Guid _cbc = Guid.NewGuid();
    private readonly Guid _lipids = Guid.NewGuid();
    private readonly Guid _haemoglobin = Guid.NewGuid();
    private readonly Guid _esr = Guid.NewGuid();
    private readonly Guid _cholesterol = Guid.NewGuid();
    private PathologyLabService _lab = null!;

    public async Task InitializeAsync()
    {
        await _db.MigrateAsync();
        _lab = new PathologyLabService(_db.CreateFactory(_tenant), _clock);

        await using var db = _db.CreateContext(_tenant);
        db.Patients.Add(new Patient { Id = _patient, PatientNo = "L00001", Name = "Ravi Kumar", Phone = "9876543210", Age = 44, Gender = Gender.Male });

        db.LabAnalytes.Add(new LabAnalyte { Id = _haemoglobin, Name = "Hemoglobin", Category = "Hematology", Units = "g/dL", ResultType = LabResultType.Numeric, Active = true });
        db.LabAnalytes.Add(new LabAnalyte { Id = _esr, Name = "ESR", Category = "Hematology", Units = "mm/hr", ResultType = LabResultType.Numeric, Active = true });
        db.LabAnalytes.Add(new LabAnalyte { Id = _cholesterol, Name = "Total Cholesterol", Category = "Biochemistry", Units = "mg/dL", ResultType = LabResultType.Numeric, Active = true });

        db.LabAnalyteReferenceRanges.Add(new LabAnalyteReferenceRange { AnalyteId = _haemoglobin, Gender = Gender.Male, LowValue = 13m, HighValue = 17m, Label = "Adult Male" });
        db.LabAnalyteReferenceRanges.Add(new LabAnalyteReferenceRange { AnalyteId = _esr, HighValue = 20m, Label = "All" });
        db.LabAnalyteReferenceRanges.Add(new LabAnalyteReferenceRange { AnalyteId = _cholesterol, HighValue = 200m, Label = "All" });

        db.LabReports.Add(new LabReport { Id = _cbc, Name = "Complete Blood Count", Category = "Hematology", Price = 400m });
        db.LabReports.Add(new LabReport { Id = _lipids, Name = "Lipid Profile", Category = "Biochemistry", Price = 600m });
        db.LabReportAnalytes.Add(new LabReportAnalyte { ReportId = _cbc, AnalyteId = _haemoglobin, SequenceOrder = 1 });
        db.LabReportAnalytes.Add(new LabReportAnalyte { ReportId = _cbc, AnalyteId = _esr, SequenceOrder = 2 });
        db.LabReportAnalytes.Add(new LabReportAnalyte { ReportId = _lipids, AnalyteId = _cholesterol, SequenceOrder = 1 });
        await db.SaveChangesAsync();
    }

    public Task DisposeAsync()
    {
        _db.Dispose();
        return Task.CompletedTask;
    }

    private Task<LabOrder> OrderAsync() =>
        _lab.SaveOrderAsync(
            new LabOrder { PatientId = _patient, PatientName = "Ravi Kumar", PatientNo = "L00001", OrderDate = _clock.Now },
            [
                new LabOrderLine { ReportId = _cbc, ReportName = "Complete Blood Count", Price = 400m },
                new LabOrderLine { ReportId = _lipids, ReportName = "Lipid Profile", Price = 600m },
            ]);

    private static Guid LineId(LabOrder order, string name) => order.Reports.First(r => r.ReportName == name).Id;

    private static PathologyLabService.LabResultEntry Hb(string value) =>
        new(null, "Hemoglobin", "g/dL", value, LabResultType.Numeric);

    private List<PathologyLabService.LabResultEntry> CbcRows(string hb, string esr) =>
    [
        new(_haemoglobin, "Hemoglobin", "g/dL", hb, LabResultType.Numeric),
        new(_esr, "ESR", "mm/hr", esr, LabResultType.Numeric),
    ];

    private async Task<List<LabResult>> ResultsOfAsync(Guid orderReportId)
    {
        await using var db = _db.CreateContext(_tenant);
        return await db.LabResults.AsNoTracking().Where(r => r.OrderReportId == orderReportId).ToListAsync();
    }

    [Fact]
    public async Task One_test_is_saved_on_its_own_and_leaves_the_others_alone()
    {
        var order = await OrderAsync();
        var cbc = LineId(order, "Complete Blood Count");
        var lipids = LineId(order, "Lipid Profile");

        var (saved, cleared) = await _lab.SaveReportResultsAsync(cbc, CbcRows("11.2", "30"), "tech@clinic");

        Assert.Equal(2, saved);
        Assert.Equal(0, cleared);

        var cbcRows = await ResultsOfAsync(cbc);
        Assert.Equal(2, cbcRows.Count);
        Assert.Equal(LabResultFlag.Low, cbcRows.Single(r => r.AnalyteName == "Hemoglobin").Flag);
        Assert.Equal(LabResultFlag.High, cbcRows.Single(r => r.AnalyteName == "ESR").Flag);

        // The other test on the same order was never touched.
        Assert.Empty(await ResultsOfAsync(lipids));
    }

    [Fact]
    public async Task A_blank_clears_a_stored_result_rather_than_being_skipped()
    {
        var order = await OrderAsync();
        var cbc = LineId(order, "Complete Blood Count");
        await _lab.SaveReportResultsAsync(cbc, CbcRows("11.2", "30"), "tech@clinic");

        var (saved, cleared) = await _lab.SaveReportResultsAsync(cbc, CbcRows("", "30"), "tech@clinic");

        // Only haemoglobin moved. ESR was sent again at the value it already
        // held, and counting what was *sent* rather than what changed is what
        // made the screen say "6 saved, 16 cleared" for a save that touched
        // one value.
        Assert.Equal(0, saved);
        Assert.Equal(1, cleared);

        var rows = await ResultsOfAsync(cbc);
        Assert.Equal("", rows.Single(r => r.AnalyteName == "Hemoglobin").ResultValue);
        Assert.Equal("30", rows.Single(r => r.AnalyteName == "ESR").ResultValue);
    }

    [Fact]
    public async Task A_test_whose_results_are_cleared_can_then_be_cancelled()
    {
        var order = await OrderAsync();
        var cbc = LineId(order, "Complete Blood Count");
        await _lab.SaveReportResultsAsync(cbc, CbcRows("11.2", "30"), "tech@clinic");

        // Entered, so the cancel is refused - exactly as the screen says.
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _lab.CancelOrderReportAsync(cbc, "Sample haemolysed", "counter@clinic"));
        Assert.Contains("Clear them before cancelling", refused.Message);

        // Clearing them is now possible, and the cancel then goes through.
        await _lab.SaveReportResultsAsync(cbc, CbcRows("", ""), "tech@clinic");
        var cameOff = await _lab.CancelOrderReportAsync(cbc, "Sample haemolysed", "counter@clinic");

        Assert.Equal(400m, cameOff);
    }

    [Fact]
    public async Task Clearing_everything_does_not_move_a_fresh_order_along()
    {
        var order = await OrderAsync();
        var cbc = LineId(order, "Complete Blood Count");

        var (saved, cleared) = await _lab.SaveReportResultsAsync(cbc, CbcRows("", ""), "tech@clinic");

        // The controller only advances the order when something was written;
        // these counts are what it decides on. Nothing was written and nothing
        // was taken back either - these analytes never held a value - so the
        // screen says so rather than claiming two were cleared.
        Assert.Equal(0, saved);
        Assert.Equal(0, cleared);
    }

    /// <summary>
    /// What the screen reports is what moved, not what it sent. The counter
    /// fills in one analyte of a twenty-two analyte panel and presses Save;
    /// the panel's other twenty-one go to the server blank, as they must, and
    /// reporting them as saved or cleared told the operator that twenty-two
    /// things happened when one did.
    /// </summary>
    [Fact]
    public async Task The_counts_report_what_changed_not_what_was_sent()
    {
        var order = await OrderAsync();
        var cbc = LineId(order, "Complete Blood Count");

        // One of the two analytes filled in, the other left blank as the
        // screen always sends it.
        var (saved, cleared) = await _lab.SaveReportResultsAsync(cbc, CbcRows("11.2", ""), "tech@clinic");
        Assert.Equal(1, saved);
        Assert.Equal(0, cleared);

        // Pressing Save again having typed nothing changes nothing.
        (saved, cleared) = await _lab.SaveReportResultsAsync(cbc, CbcRows("11.2", ""), "tech@clinic");
        Assert.Equal(0, saved);
        Assert.Equal(0, cleared);

        // Taking the one value back is one clearing, not two.
        (saved, cleared) = await _lab.SaveReportResultsAsync(cbc, CbcRows("", ""), "tech@clinic");
        Assert.Equal(0, saved);
        Assert.Equal(1, cleared);
    }

    [Fact]
    public async Task A_value_cannot_be_written_against_a_test_it_does_not_belong_to()
    {
        var order = await OrderAsync();
        var lipids = LineId(order, "Lipid Profile");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _lab.SaveReportResultsAsync(lipids,
                [new(_haemoglobin, "Hemoglobin", "g/dL", "14", LabResultType.Numeric)], "tech@clinic"));

        Assert.Contains("Hemoglobin is not part of Lipid Profile", ex.Message);
        Assert.Empty(await ResultsOfAsync(lipids));
    }

    [Fact]
    public async Task A_cancelled_test_takes_no_results()
    {
        var order = await OrderAsync();
        var cbc = LineId(order, "Complete Blood Count");
        await _lab.CancelOrderReportAsync(cbc, "Analyser down", "counter@clinic");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _lab.SaveReportResultsAsync(cbc, CbcRows("14", "10"), "tech@clinic"));

        Assert.Contains("was cancelled as not reported", ex.Message);
        Assert.Empty(await ResultsOfAsync(cbc));
    }

    [Fact]
    public async Task One_rejected_value_leaves_the_whole_test_unwritten()
    {
        var order = await OrderAsync();
        var cbc = LineId(order, "Complete Blood Count");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _lab.SaveReportResultsAsync(cbc, CbcRows("14", "not run"), "tech@clinic"));
        Assert.Contains("ESR takes a number", ex.Message);

        // The haemoglobin that came before the bad row is not half-saved.
        Assert.Empty(await ResultsOfAsync(cbc));
    }

    [Fact]
    public async Task The_per_test_save_computes_exactly_what_the_single_save_does()
    {
        var order = await OrderAsync();
        var cbc = LineId(order, "Complete Blood Count");

        var single = await _lab.SaveResultAsync(cbc, _haemoglobin, "Hemoglobin", "g/dL", "11.2", LabResultType.Numeric, "tech@clinic");
        var singleRange = single.ReferenceRangeDisplay;
        var singleFlag = single.Flag;

        await _lab.SaveReportResultsAsync(cbc, CbcRows("11.2", ""), "tech@clinic");
        var batched = (await ResultsOfAsync(cbc)).Single(r => r.AnalyteName == "Hemoglobin");

        Assert.Equal(singleRange, batched.ReferenceRangeDisplay);
        Assert.Equal(singleFlag, batched.Flag);
        Assert.Equal("13 - 17", batched.ReferenceRangeDisplay);
        Assert.Equal(LabResultFlag.Low, batched.Flag);
    }

    [Fact]
    public async Task A_result_with_no_analyte_behind_it_is_still_accepted()
    {
        var order = await OrderAsync();
        var cbc = LineId(order, "Complete Blood Count");

        // A dentist's free-text line carries no analyte, so the membership
        // check has nothing to check and must not reject it.
        var (saved, _) = await _lab.SaveReportResultsAsync(cbc, [Hb("13.2")], "lab");

        Assert.Equal(1, saved);
        Assert.Equal("13.2", (await ResultsOfAsync(cbc)).Single().ResultValue);
    }
}
