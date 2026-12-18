using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Tests;

/// <summary>
/// A verified report has gone to the patient. The counter can still correct
/// it — a result typed into the wrong row is usually noticed after the print,
/// not before — but not silently: the correction says why and is logged, the
/// same way every other irreversible act in this clinic is.
/// </summary>
[Trait("Category", TestCategory.QA)]
public sealed class LabVerifiedAmendmentTests : IAsyncLifetime
{
    private readonly TestDb _db = new();
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly PackageClock _clock = new(DateTime.Today.AddHours(10));
    private readonly Guid _patient = Guid.NewGuid();
    private readonly Guid _cbc = Guid.NewGuid();
    private readonly Guid _haemoglobin = Guid.NewGuid();
    private readonly Guid _esr = Guid.NewGuid();
    private PathologyLabService _lab = null!;

    public async Task InitializeAsync()
    {
        await _db.MigrateAsync();
        _lab = new PathologyLabService(_db.CreateFactory(_tenant), _clock);

        await using var db = _db.CreateContext(_tenant);
        db.Patients.Add(new Patient { Id = _patient, PatientNo = "L00001", Name = "Ravi Kumar", Phone = "9876543210", Age = 44, Gender = Gender.Male });
        db.LabAnalytes.Add(new LabAnalyte { Id = _haemoglobin, Name = "Hemoglobin", Category = "Hematology", Units = "g/dL", ResultType = LabResultType.Numeric, Active = true });
        db.LabAnalytes.Add(new LabAnalyte { Id = _esr, Name = "ESR", Category = "Hematology", Units = "mm/hr", ResultType = LabResultType.Numeric, Active = true });
        db.LabAnalyteReferenceRanges.Add(new LabAnalyteReferenceRange { AnalyteId = _haemoglobin, Gender = Gender.Male, LowValue = 13m, HighValue = 17m, Label = "Adult Male" });
        db.LabAnalyteReferenceRanges.Add(new LabAnalyteReferenceRange { AnalyteId = _esr, HighValue = 20m, Label = "All" });
        db.LabReports.Add(new LabReport { Id = _cbc, Name = "Complete Blood Count", Category = "Hematology", Price = 400m });
        db.LabReportAnalytes.Add(new LabReportAnalyte { ReportId = _cbc, AnalyteId = _haemoglobin, SequenceOrder = 1 });
        db.LabReportAnalytes.Add(new LabReportAnalyte { ReportId = _cbc, AnalyteId = _esr, SequenceOrder = 2 });
        await db.SaveChangesAsync();
    }

    public Task DisposeAsync()
    {
        _db.Dispose();
        return Task.CompletedTask;
    }

    private List<PathologyLabService.LabResultEntry> Rows(string hb, string esr) =>
    [
        new(_haemoglobin, "Hemoglobin", "g/dL", hb, LabResultType.Numeric),
        new(_esr, "ESR", "mm/hr", esr, LabResultType.Numeric),
    ];

    /// <summary>An order with results entered and the report verified.</summary>
    private async Task<(LabOrder Order, Guid Line)> VerifiedAsync()
    {
        var order = await _lab.SaveOrderAsync(
            new LabOrder { PatientId = _patient, PatientName = "Ravi Kumar", PatientNo = "L00001", OrderDate = _clock.Now },
            [new LabOrderLine { ReportId = _cbc, ReportName = "Complete Blood Count", Price = 400m }]);

        var line = order.Reports.Single().Id;
        await _lab.SaveReportResultsAsync(line, Rows("14.0", "12"), "tech@clinic");
        await _lab.VerifyOrderAsync(order.Id, "dr@clinic");
        return (order, line);
    }

    private async Task<List<LabResult>> ResultsAsync(Guid line)
    {
        await using var db = _db.CreateContext(_tenant);
        return await db.LabResults.AsNoTracking().Where(r => r.OrderReportId == line).ToListAsync();
    }

    private async Task<List<AuditEntry>> AuditAsync()
    {
        await using var db = _db.CreateContext(_tenant);
        return await db.AuditLog.AsNoTracking().ToListAsync();
    }

    [Fact]
    public async Task A_verified_report_can_still_be_corrected()
    {
        var (_, line) = await VerifiedAsync();

        await _lab.SaveReportResultsAsync(line, Rows("11.2", "12"), "tech@clinic", "Hemoglobin read off the wrong analyser tape");

        var rows = await ResultsAsync(line);
        Assert.Equal("11.2", rows.Single(r => r.AnalyteName == "Hemoglobin").ResultValue);
        // Re-flagged against the range, not left on the old value's flag.
        Assert.Equal(LabResultFlag.Low, rows.Single(r => r.AnalyteName == "Hemoglobin").Flag);
    }

    [Fact]
    public async Task Correcting_a_verified_report_without_a_reason_is_refused()
    {
        var (_, line) = await VerifiedAsync();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _lab.SaveReportResultsAsync(line, Rows("11.2", "12"), "tech@clinic"));

        Assert.Contains("Say why", error.Message);

        // Refused means unwritten: the released report still reads as it printed.
        var rows = await ResultsAsync(line);
        Assert.Equal("14.0", rows.Single(r => r.AnalyteName == "Hemoglobin").ResultValue);
        Assert.Empty(await AuditAsync());
    }

    [Fact]
    public async Task Correcting_a_verified_report_writes_an_audit_entry_naming_what_changed()
    {
        var (order, line) = await VerifiedAsync();

        await _lab.SaveReportResultsAsync(line, Rows("11.2", "12"), "tech@clinic", "Sample mixed up with the next patient");

        var entry = Assert.Single(await AuditAsync());
        Assert.Equal("Pathology Lab", entry.Module);
        Assert.Equal(order.OrderNo, entry.Reference);
        Assert.Equal("tech@clinic", entry.By);
        Assert.Equal(_patient, entry.PatientId);
        Assert.Equal(0m, entry.Amount);
        Assert.Equal("Sample mixed up with the next patient", entry.Reason);

        // The entry says what actually changed, and only what changed - ESR
        // was sent unchanged and has no business in the log.
        Assert.Contains("Hemoglobin = 11.2", entry.Action);
        Assert.DoesNotContain("ESR", entry.Action);
    }

    [Fact]
    public async Task Saving_a_verified_report_unchanged_needs_no_reason_and_logs_nothing()
    {
        var (_, line) = await VerifiedAsync();

        // The counter opened the test, typed nothing, and pressed Save.
        await _lab.SaveReportResultsAsync(line, Rows("14.0", "12"), "tech@clinic");

        Assert.Empty(await AuditAsync());
    }

    [Fact]
    public async Task Clearing_a_value_on_a_verified_report_is_logged_as_cleared()
    {
        var (_, line) = await VerifiedAsync();

        await _lab.SaveReportResultsAsync(line, Rows("", "12"), "tech@clinic", "Haemoglobin could not be confirmed on a repeat run");

        var entry = Assert.Single(await AuditAsync());
        Assert.Contains("Hemoglobin cleared", entry.Action);
        Assert.Equal("", (await ResultsAsync(line)).Single(r => r.AnalyteName == "Hemoglobin").ResultValue);
    }

    [Fact]
    public async Task Before_verification_a_change_needs_no_reason_and_logs_nothing()
    {
        var order = await _lab.SaveOrderAsync(
            new LabOrder { PatientId = _patient, PatientName = "Ravi Kumar", PatientNo = "L00001", OrderDate = _clock.Now },
            [new LabOrderLine { ReportId = _cbc, ReportName = "Complete Blood Count", Price = 400m }]);
        var line = order.Reports.Single().Id;

        await _lab.SaveReportResultsAsync(line, Rows("14.0", "12"), "tech@clinic");
        await _lab.SaveReportResultsAsync(line, Rows("11.2", "12"), "tech@clinic");

        Assert.Equal("11.2", (await ResultsAsync(line)).Single(r => r.AnalyteName == "Hemoglobin").ResultValue);
        Assert.Empty(await AuditAsync());
    }

    /// <summary>
    /// The screen sends every analyte on the panel, most of them blank. An
    /// analyte that never had a row gets one written as blank, and counting
    /// those as "cleared" buried the single value that actually moved under a
    /// list of sixteen that did not — which is what the audit entry is for.
    /// </summary>
    [Fact]
    public async Task Analytes_left_blank_throughout_are_not_logged_as_cleared()
    {
        var order = await _lab.SaveOrderAsync(
            new LabOrder { PatientId = _patient, PatientName = "Ravi Kumar", PatientNo = "L00001", OrderDate = _clock.Now },
            [new LabOrderLine { ReportId = _cbc, ReportName = "Complete Blood Count", Price = 400m }]);
        var line = order.Reports.Single().Id;

        // Only haemoglobin is ever filled in; ESR is sent blank every time and
        // has no stored row of its own until this save writes one.
        await _lab.SaveReportResultsAsync(line, [new(_haemoglobin, "Hemoglobin", "g/dL", "14.0", LabResultType.Numeric)], "tech@clinic");
        await _lab.VerifyOrderAsync(order.Id, "dr@clinic");

        await _lab.SaveReportResultsAsync(line, Rows("11.2", ""), "tech@clinic", "Repeat run on a fresh sample");

        var entry = Assert.Single(await AuditAsync());
        Assert.Contains("Hemoglobin = 11.2", entry.Action);
        Assert.DoesNotContain("cleared", entry.Action);
    }

    [Fact]
    public async Task A_corrected_verified_order_stays_verified()
    {
        var (order, line) = await VerifiedAsync();

        await _lab.SaveReportResultsAsync(line, Rows("11.2", "12"), "tech@clinic", "Transcription error");

        await using var db = _db.CreateContext(_tenant);
        var after = await db.LabOrders.AsNoTracking().FirstAsync(o => o.Id == order.Id);

        // The report was released and stays released: an amendment does not
        // quietly drop the order back into the lab's queue.
        Assert.Equal(LabOrderStatus.Verified, after.Status);
    }
}
