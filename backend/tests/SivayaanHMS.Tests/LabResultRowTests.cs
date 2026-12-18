using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Tests;

/// <summary>
/// The result-entry screen gets its reference ranges before anything is typed,
/// matched to the patient's gender and age. They used to arrive only on a
/// saved result, so a technician worked down a long panel with nothing to
/// check each value against.
/// </summary>
[Trait("Category", TestCategory.QA)]
public sealed class LabResultRowTests : IAsyncLifetime
{
    private readonly TestDb _db = new();
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly PackageClock _clock = new(DateTime.Today.AddHours(10));
    private readonly Guid _man = Guid.NewGuid();
    private readonly Guid _child = Guid.NewGuid();
    private readonly Guid _cbc = Guid.NewGuid();
    private readonly Guid _haemoglobin = Guid.NewGuid();
    private readonly Guid _esr = Guid.NewGuid();
    private readonly Guid _hbsag = Guid.NewGuid();
    private PathologyLabService _lab = null!;

    public async Task InitializeAsync()
    {
        await _db.MigrateAsync();
        _lab = new PathologyLabService(_db.CreateFactory(_tenant), _clock);

        await using var db = _db.CreateContext(_tenant);
        db.Patients.Add(new Patient { Id = _man, PatientNo = "L00001", Name = "Ravi Kumar", Phone = "9876543210", Age = 44, Gender = Gender.Male });
        db.Patients.Add(new Patient { Id = _child, PatientNo = "L00002", Name = "Asha Kumar", Phone = "9876543211", Age = 7, Gender = Gender.Female });

        db.LabAnalytes.Add(new LabAnalyte { Id = _haemoglobin, Name = "Hemoglobin", Category = "Hematology", Units = "g/dL", ResultType = LabResultType.Numeric, Active = true });
        db.LabAnalytes.Add(new LabAnalyte { Id = _esr, Name = "ESR", Category = "Hematology", Units = "mm/hr", ResultType = LabResultType.Numeric, Active = true });
        db.LabAnalytes.Add(new LabAnalyte { Id = _hbsag, Name = "HBsAg", Category = "Serology", Units = "-", ResultType = LabResultType.Text, Active = true });

        // Hemoglobin differs by gender and by age - the whole reason the range
        // has to be matched to the patient rather than shown as one figure.
        db.LabAnalyteReferenceRanges.Add(new LabAnalyteReferenceRange { AnalyteId = _haemoglobin, Gender = Gender.Male, MinAgeYears = 13, LowValue = 13m, HighValue = 17m, Label = "Adult Male" });
        db.LabAnalyteReferenceRanges.Add(new LabAnalyteReferenceRange { AnalyteId = _haemoglobin, MaxAgeYears = 12, LowValue = 11m, HighValue = 14m, Label = "Child" });
        // One-sided, and qualitative.
        db.LabAnalyteReferenceRanges.Add(new LabAnalyteReferenceRange { AnalyteId = _esr, HighValue = 20m, Label = "All" });
        db.LabAnalyteReferenceRanges.Add(new LabAnalyteReferenceRange { AnalyteId = _hbsag, TextRange = "Non-reactive", Label = "All" });

        db.LabReports.Add(new LabReport { Id = _cbc, Name = "Complete Blood Count", Category = "Hematology", Price = 400m });
        db.LabReportAnalytes.Add(new LabReportAnalyte { ReportId = _cbc, AnalyteId = _haemoglobin, SequenceOrder = 1 });
        db.LabReportAnalytes.Add(new LabReportAnalyte { ReportId = _cbc, AnalyteId = _esr, SequenceOrder = 2 });
        db.LabReportAnalytes.Add(new LabReportAnalyte { ReportId = _cbc, AnalyteId = _hbsag, SequenceOrder = 3 });
        await db.SaveChangesAsync();
    }

    public Task DisposeAsync()
    {
        _db.Dispose();
        return Task.CompletedTask;
    }

    private Task<LabOrder> OrderAsync(Guid patientId, string name, string no) =>
        _lab.SaveOrderAsync(
            new LabOrder { PatientId = patientId, PatientName = name, PatientNo = no, OrderDate = _clock.Now },
            [new LabOrderLine { ReportId = _cbc, ReportName = "Complete Blood Count", Price = 400m }]);

    [Fact]
    public async Task Ranges_are_on_the_rows_before_a_single_result_is_entered()
    {
        var order = await OrderAsync(_man, "Ravi Kumar", "L00001");

        var rows = await _lab.GetResultRowsAsync(order.Id);

        Assert.Equal(3, rows.Count);
        Assert.All(rows, r => Assert.Equal("", r.Value));
        Assert.All(rows, r => Assert.Null(r.Flag));

        // Nothing saved, and every range is already there.
        Assert.Equal("13 - 17", rows.Single(r => r.AnalyteName == "Hemoglobin").ReferenceRange);
        Assert.Equal("< 20", rows.Single(r => r.AnalyteName == "ESR").ReferenceRange);
        Assert.Equal("Non-reactive", rows.Single(r => r.AnalyteName == "HBsAg").ReferenceRange);
    }

    [Fact]
    public async Task The_range_shown_is_the_one_that_matches_this_patient()
    {
        var adult = await OrderAsync(_man, "Ravi Kumar", "L00001");
        var child = await OrderAsync(_child, "Asha Kumar", "L00002");

        var adultRows = await _lab.GetResultRowsAsync(adult.Id);
        var childRows = await _lab.GetResultRowsAsync(child.Id);

        Assert.Equal("13 - 17", adultRows.Single(r => r.AnalyteName == "Hemoglobin").ReferenceRange);
        Assert.Equal("11 - 14", childRows.Single(r => r.AnalyteName == "Hemoglobin").ReferenceRange);
    }

    [Fact]
    public async Task Rows_come_back_in_the_panel_order_with_the_analyte_details_the_screen_needs()
    {
        var order = await OrderAsync(_man, "Ravi Kumar", "L00001");

        var rows = await _lab.GetResultRowsAsync(order.Id);

        Assert.Equal(["Hemoglobin", "ESR", "HBsAg"], rows.Select(r => r.AnalyteName));
        Assert.All(rows, r => Assert.Equal("Complete Blood Count", r.ReportName));
        Assert.Equal("g/dL", rows[0].Units);
        Assert.Equal(LabResultType.Numeric, rows[0].ResultType);
        Assert.Equal(LabResultType.Text, rows[2].ResultType);
    }

    [Fact]
    public async Task A_saved_result_brings_its_own_value_flag_and_the_range_it_was_filed_against()
    {
        var order = await OrderAsync(_man, "Ravi Kumar", "L00001");
        var line = order.Reports.First().Id;
        await _lab.SaveResultAsync(line, _haemoglobin, "Hemoglobin", "g/dL", "11.2", LabResultType.Numeric, "tech@clinic");

        var rows = await _lab.GetResultRowsAsync(order.Id);
        var saved = rows.Single(r => r.AnalyteName == "Hemoglobin");

        Assert.Equal("11.2", saved.Value);
        Assert.Equal(LabResultFlag.Low, saved.Flag);
        Assert.Equal("13 - 17", saved.ReferenceRange);

        // The rest of the panel still shows its ranges, unsaved.
        Assert.Equal("< 20", rows.Single(r => r.AnalyteName == "ESR").ReferenceRange);
        Assert.Equal("", rows.Single(r => r.AnalyteName == "ESR").Value);
    }

    [Fact]
    public async Task A_saved_result_keeps_the_range_it_was_filed_against_when_the_master_changes_later()
    {
        var order = await OrderAsync(_man, "Ravi Kumar", "L00001");
        var line = order.Reports.First().Id;
        await _lab.SaveResultAsync(line, _haemoglobin, "Hemoglobin", "g/dL", "15", LabResultType.Numeric, "tech@clinic");

        await using (var db = _db.CreateContext(_tenant))
        {
            var range = db.LabAnalyteReferenceRanges.First(r => r.AnalyteId == _haemoglobin && r.Gender == Gender.Male);
            range.LowValue = 14m;
            range.HighValue = 18m;
            await db.SaveChangesAsync();
        }

        var rows = await _lab.GetResultRowsAsync(order.Id);

        // The filed result keeps what it was reported against - editing the
        // master must not rewrite a report that has already gone out.
        Assert.Equal("13 - 17", rows.Single(r => r.AnalyteName == "Hemoglobin").ReferenceRange);
        // An unsaved row asks the master what it says today.
        Assert.Equal("< 20", rows.Single(r => r.AnalyteName == "ESR").ReferenceRange);
    }

    [Fact]
    public async Task A_cancelled_test_says_so_on_its_rows()
    {
        var order = await OrderAsync(_man, "Ravi Kumar", "L00001");
        await _lab.CancelOrderReportAsync(order.Reports.First().Id, "Sample haemolysed", "counter@clinic");

        var rows = await _lab.GetResultRowsAsync(order.Id);

        Assert.NotEmpty(rows);
        Assert.All(rows, r => Assert.True(r.Cancelled));
    }

    [Fact]
    public async Task An_order_that_does_not_exist_gives_no_rows_rather_than_throwing()
        => Assert.Empty(await _lab.GetResultRowsAsync(Guid.NewGuid()));

    [Fact]
    public async Task A_range_for_an_analyte_that_is_not_there_is_refused_in_words()
    {
        // Was a server error from the foreign key (found by the API sweep, ApiNegativeTests).
        var range = new LabAnalyteReferenceRange { AnalyteId = Guid.NewGuid(), LowValue = 1m, HighValue = 2m, Label = "All" };
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => _lab.SaveReferenceRangeAsync(range));
        Assert.Equal("That analyte no longer exists.", refused.Message);

        await using var db = _db.CreateContext(_tenant);
        Assert.Equal(4, db.LabAnalyteReferenceRanges.Count());
    }
}
