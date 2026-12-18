using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Tests;

/// <summary>
/// The summary at the end of each lab test: saved with the test's results,
/// amended under the same rule as a result once the report is out, drafted
/// from the results on request, and picked from the test's ready summaries.
/// </summary>
[Trait("Category", TestCategory.QA)]
public sealed class LabTestSummaryTests : IAsyncLifetime
{
    private readonly TestDb _db = new();
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly PackageClock _clock = new(new DateTime(2026, 12, 15, 10, 0, 0));
    private readonly Guid _patient = Guid.NewGuid();
    private readonly Guid _cbc = Guid.NewGuid();
    private readonly Guid _smear = Guid.NewGuid();
    private readonly Guid _haemoglobin = Guid.NewGuid();
    private readonly Guid _esr = Guid.NewGuid();
    private readonly Guid _rbc = Guid.NewGuid();
    private readonly Guid _platelets = Guid.NewGuid();
    private PathologyLabService _lab = null!;

    public async Task InitializeAsync()
    {
        await _db.MigrateAsync();
        _lab = new PathologyLabService(_db.CreateFactory(_tenant), _clock);

        await using var db = _db.CreateContext(_tenant);
        db.Patients.Add(new Patient { Id = _patient, PatientNo = "L00001", Name = "Ravi Kumar", Phone = "9876543210", Age = 44, Gender = Gender.Male });

        db.LabAnalytes.Add(new LabAnalyte { Id = _haemoglobin, Name = "Hemoglobin", Units = "g/dL", ResultType = LabResultType.Numeric, Active = true });
        db.LabAnalytes.Add(new LabAnalyte { Id = _esr, Name = "ESR", Units = "mm/hr", ResultType = LabResultType.Numeric, Active = true });
        db.LabAnalytes.Add(new LabAnalyte { Id = _rbc, Name = "RBC Morphology", Units = "", ResultType = LabResultType.Text, Active = true });
        db.LabAnalytes.Add(new LabAnalyte { Id = _platelets, Name = "Platelets on Smear", Units = "", ResultType = LabResultType.Text, Active = true });

        db.LabAnalyteReferenceRanges.Add(new LabAnalyteReferenceRange { AnalyteId = _haemoglobin, Gender = Gender.Male, LowValue = 13m, HighValue = 17m, Label = "Adult Male" });
        db.LabAnalyteReferenceRanges.Add(new LabAnalyteReferenceRange { AnalyteId = _haemoglobin, Gender = Gender.Female, LowValue = 12m, HighValue = 15m, Label = "Adult Female" });
        db.LabAnalyteReferenceRanges.Add(new LabAnalyteReferenceRange { AnalyteId = _esr, HighValue = 20m, Label = "All" });

        db.LabResultPhrases.Add(new LabResultPhrase { AnalyteId = _rbc, Text = "NORMOCYTIC NORMOCHROMIC RBCS." });
        db.LabResultPhrases.Add(new LabResultPhrase { AnalyteId = _platelets, Text = "ADEQUATE." });

        db.LabReports.Add(new LabReport { Id = _cbc, Name = "Complete Blood Count", Price = 400m });
        db.LabReports.Add(new LabReport { Id = _smear, Name = "Peripheral Smear", Price = 200m });
        db.LabReportAnalytes.Add(new LabReportAnalyte { ReportId = _cbc, AnalyteId = _haemoglobin, SequenceOrder = 1 });
        db.LabReportAnalytes.Add(new LabReportAnalyte { ReportId = _cbc, AnalyteId = _esr, SequenceOrder = 2 });
        db.LabReportAnalytes.Add(new LabReportAnalyte { ReportId = _smear, AnalyteId = _rbc, SequenceOrder = 1 });
        db.LabReportAnalytes.Add(new LabReportAnalyte { ReportId = _smear, AnalyteId = _platelets, SequenceOrder = 2 });
        await db.SaveChangesAsync();
    }

    public Task DisposeAsync()
    {
        _db.Dispose();
        return Task.CompletedTask;
    }

    private async Task<(LabOrder Order, Guid Line)> OrderAsync(Guid report, string name)
    {
        var order = await _lab.SaveOrderAsync(
            new LabOrder { PatientId = _patient, PatientName = "Ravi Kumar", PatientNo = "L00001", OrderDate = _clock.Now },
            [new LabOrderLine { ReportId = report, ReportName = name, Price = 400m }]);
        return (order, order.Reports.Single().Id);
    }

    private List<PathologyLabService.LabResultEntry> CbcRows(string hb, string esr) =>
    [
        new(_haemoglobin, "Hemoglobin", "g/dL", hb, LabResultType.Numeric),
        new(_esr, "ESR", "mm/hr", esr, LabResultType.Numeric),
    ];

    private async Task<string?> SummaryOfAsync(Guid line)
    {
        await using var db = _db.CreateContext(_tenant);
        return (await db.LabOrderReports.AsNoTracking().SingleAsync(r => r.Id == line)).Notes;
    }

    private async Task<List<AuditEntry>> AuditAsync()
    {
        await using var db = _db.CreateContext(_tenant);
        return await db.AuditLog.AsNoTracking().ToListAsync();
    }

    // ── Saving it with the test ───────────────────────────────────────────

    [Fact]
    public async Task The_summary_is_saved_with_the_test_trimmed()
    {
        var (_, line) = await OrderAsync(_cbc, "Complete Blood Count");

        var result = await _lab.SaveTestAsync(line, CbcRows("14.0", "12"), "  All normal.  ", "tech@clinic");

        Assert.True(result.SummaryChanged);
        Assert.Equal(2, result.Saved);
        Assert.Equal("All normal.", await SummaryOfAsync(line));
    }

    [Fact]
    public async Task A_save_that_sends_no_summary_leaves_it_alone_and_a_blank_one_clears_it()
    {
        var (_, line) = await OrderAsync(_cbc, "Complete Blood Count");
        await _lab.SaveTestAsync(line, CbcRows("14.0", "12"), "All normal.", "tech@clinic");

        // An older screen, or any caller that knows nothing of summaries.
        await _lab.SaveReportResultsAsync(line, CbcRows("14.1", "12"), "tech@clinic");
        Assert.Equal("All normal.", await SummaryOfAsync(line));

        var cleared = await _lab.SaveTestAsync(line, CbcRows("14.1", "12"), "   ", "tech@clinic");
        Assert.True(cleared.SummaryChanged);
        Assert.Null(await SummaryOfAsync(line));
    }

    // ── After the report is out ───────────────────────────────────────────

    [Fact]
    public async Task Changing_the_summary_of_a_verified_report_needs_a_reason_and_is_logged()
    {
        var (order, line) = await OrderAsync(_cbc, "Complete Blood Count");
        await _lab.SaveTestAsync(line, CbcRows("14.0", "12"), "All normal.", "tech@clinic");
        await _lab.VerifyOrderAsync(order.Id, "dr@clinic");

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _lab.SaveTestAsync(line, CbcRows("14.0", "12"), "Mild anisocytosis.", "tech@clinic"));
        Assert.Contains("Say why", refused.Message);
        Assert.Equal("All normal.", await SummaryOfAsync(line));

        await _lab.SaveTestAsync(line, CbcRows("14.0", "12"), "Mild anisocytosis.", "tech@clinic", "Smear reviewed again");

        Assert.Equal("Mild anisocytosis.", await SummaryOfAsync(line));
        var entry = Assert.Single(await AuditAsync());
        Assert.Contains("summary changed", entry.Action);
        Assert.Equal("Smear reviewed again", entry.Reason);
    }

    [Fact]
    public async Task Saving_a_verified_report_with_the_same_summary_needs_no_reason()
    {
        var (order, line) = await OrderAsync(_cbc, "Complete Blood Count");
        await _lab.SaveTestAsync(line, CbcRows("14.0", "12"), "All normal.", "tech@clinic");
        await _lab.VerifyOrderAsync(order.Id, "dr@clinic");

        var result = await _lab.SaveTestAsync(line, CbcRows("14.0", "12"), "All normal. ", "tech@clinic");

        Assert.False(result.SummaryChanged);
        Assert.Empty(await AuditAsync());
    }

    // ── The draft, with no database in the way ────────────────────────────

    private static LabAnalyteReferenceRange Between(decimal? low, decimal? high) => new() { LowValue = low, HighValue = high };
    private static LabAnalyteReferenceRange Expect(string text) => new() { TextRange = text };

    private static PathologyLabService.DraftLine Numeric(string name, string value, LabAnalyteReferenceRange? range, string units = "g/dL") =>
        new(name, value, units, LabResultType.Numeric, range, HasPhrases: false);

    private static PathologyLabService.DraftLine Text(string name, string value, LabAnalyteReferenceRange? range = null, bool phrases = false) =>
        new(name, value, "", LabResultType.Text, range, phrases);

    [Fact]
    public void Everything_inside_its_range_says_so_in_one_line()
    {
        Assert.Equal("All parameters are within the reference range.", PathologyLabService.DraftSummary(
        [
            Numeric("Hemoglobin", "14.0", Between(13m, 17m)),
            Numeric("ESR", "12", Between(null, 20m), "mm/hr"),
        ]));
    }

    [Fact]
    public void A_result_outside_its_range_is_named_with_its_value_and_range()
    {
        Assert.Equal(
            "Hemoglobin is low (9.2 g/dL; reference 13 - 17).\n"
            + "ESR is high (45 mm/hr; reference < 20).\n"
            + "All other parameters are within the reference range.",
            PathologyLabService.DraftSummary(
            [
                Numeric("Hemoglobin", "9.2", Between(13m, 17m)),
                Numeric("ESR", "45", Between(null, 20m), "mm/hr"),
                Numeric("MCV", "88", Between(80m, 100m), "fL"),
            ]));
    }

    [Fact]
    public void A_bounded_result_is_called_low_or_normal_only_when_it_is_certain()
    {
        // "< 148" against 10 - 100 could be either side. FlagFor leaves it
        // unflagged; the draft must not turn that into "normal".
        Assert.Equal("D-Dimer: < 148 ng/mL (reference 10 - 100).", PathologyLabService.DraftSummary(
            [Numeric("D-Dimer", "< 148", Between(10m, 100m), "ng/mL")]));
        Assert.Equal("All parameters are within the reference range.", PathologyLabService.DraftSummary(
            [Numeric("CRP", "< 5", Between(null, 6m), "mg/L")]));
        Assert.StartsWith("D-Dimer is low (< 148", PathologyLabService.DraftSummary(
            [Numeric("D-Dimer", "< 148", Between(200m, 500m), "ng/mL")]));
    }

    [Fact]
    public void A_test_not_fully_entered_claims_only_what_is_reported()
    {
        // Two of three entered: "all other parameters" would vouch for the MCV.
        Assert.Equal(
            "Hemoglobin is low (9.2 g/dL; reference 13 - 17).\n"
            + "The other results reported are within the reference range.",
            PathologyLabService.DraftSummary(
            [
                Numeric("Hemoglobin", "9.2", Between(13m, 17m)),
                Numeric("ESR", "12", Between(null, 20m), "mm/hr"),
                Numeric("MCV", "", Between(80m, 100m), "fL"),
            ]));
        // Nor for a number nobody set a range for.
        Assert.Equal("The results reported are within the reference range.", PathologyLabService.DraftSummary(
            [Numeric("ESR", "12", Between(null, 20m), "mm/hr"), Numeric("MPV", "9", null, "fL")]));
    }

    [Fact]
    public void A_worded_result_is_compared_with_its_expected_wording()
    {
        Assert.Equal("Dengue NS1 Antigen: Positive (reference Negative).", PathologyLabService.DraftSummary(
            [Text("Dengue NS1 Antigen", "Positive", Expect("Negative"))]));
        Assert.Equal("All parameters are within the reference range.", PathologyLabService.DraftSummary(
            [Text("Dengue NS1 Antigen", "negative.", Expect("Negative"))]));
    }

    [Fact]
    public void A_smear_is_summed_up_from_the_phrases_picked_on_its_lines()
    {
        Assert.Equal("RBC: NORMOCYTIC NORMOCHROMIC RBCS.\nWBC: WITHIN NORMAL LIMITS\nPlatelets: ADEQUATE.",
            PathologyLabService.DraftSummary(
            [
                Text("RBC Morphology", "NORMOCYTIC NORMOCHROMIC RBCS.", Expect("Normocytic normochromic"), phrases: true),
                Text("WBC Morphology", "WITHIN NORMAL LIMITS", phrases: true),
                Text("Platelets on Smear", "ADEQUATE.", Expect("Adequate"), phrases: true),
            ]));
    }

    [Fact]
    public void A_result_with_nothing_to_compare_it_with_is_listed_as_it_is()
    {
        // "Within the reference range" would be untrue of a blood group.
        Assert.Equal("ABO Blood Group: B.\nRh Factor: Positive.", PathologyLabService.DraftSummary(
            [Text("ABO Blood Group", "B"), Text("Rh Factor", "Positive")]));
    }

    [Fact]
    public async Task The_draft_uses_the_values_on_screen_and_this_patients_own_range()
    {
        var (_, line) = await OrderAsync(_cbc, "Complete Blood Count");

        // Nothing saved: 12.5 is low for a man of 44 (13 - 17) and would be
        // normal for a woman (12 - 15).
        var draft = await _lab.DraftSummaryAsync(line, CbcRows("12.5", ""));

        Assert.Equal("Hemoglobin is low (12.5 g/dL; reference 13 - 17).", draft);
        Assert.Null(await SummaryOfAsync(line));
    }

    [Fact]
    public async Task The_smear_draft_reads_its_phrases_from_the_master()
    {
        var (_, line) = await OrderAsync(_smear, "Peripheral Smear");

        var draft = await _lab.DraftSummaryAsync(line,
        [
            new(_rbc, "RBC Morphology", "", "NORMOCYTIC NORMOCHROMIC RBCS.", LabResultType.Text),
            new(_platelets, "Platelets on Smear", "", "ADEQUATE.", LabResultType.Text),
        ]);

        Assert.Equal("RBC: NORMOCYTIC NORMOCHROMIC RBCS.\nPlatelets: ADEQUATE.", draft);
    }

    [Fact]
    public async Task A_draft_with_no_results_yet_asks_for_them()
    {
        var (_, line) = await OrderAsync(_cbc, "Complete Blood Count");

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => _lab.DraftSummaryAsync(line, CbcRows("", " ")));

        Assert.Contains("Enter the results for Complete Blood Count first", refused.Message);
    }

    // ── Ready summaries ───────────────────────────────────────────────────

    [Fact]
    public async Task A_test_keeps_its_own_ready_summaries_in_order()
    {
        await _lab.SaveSummaryAsync(new LabReportSummary { ReportId = _cbc, Text = " Raised ESR. ", SequenceOrder = 2 });
        await _lab.SaveSummaryAsync(new LabReportSummary { ReportId = _cbc, Text = "Within normal limits.", SequenceOrder = 1 });
        var hidden = await _lab.SaveSummaryAsync(new LabReportSummary { ReportId = _cbc, Text = "Old wording.", SequenceOrder = 3, Active = false });
        await _lab.SaveSummaryAsync(new LabReportSummary { ReportId = _smear, Text = "Not for the CBC.", SequenceOrder = 1 });

        Assert.Equal(["Within normal limits.", "Raised ESR."],
            (await _lab.GetSummariesAsync(_cbc, activeOnly: true)).Select(s => s.Text));
        Assert.Equal(3, (await _lab.GetSummariesAsync(_cbc)).Count);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _lab.SaveSummaryAsync(new LabReportSummary { ReportId = _cbc, Text = "  " }));
        // An edit cannot move a summary to another test.
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _lab.SaveSummaryAsync(new LabReportSummary { Id = hidden.Id, ReportId = _smear, Text = "Moved." }));
    }

    // ── The starter set ───────────────────────────────────────────────────

    [Fact]
    public void Every_starter_summary_belongs_to_a_test_in_the_catalogue()
    {
        var reports = PathologyLabSeeder.Reports.Select(r => r.Name).ToHashSet();

        Assert.All(PathologyLabSeeder.Summaries, s => Assert.Contains(s.Report, reports));
        Assert.Equal(PathologyLabSeeder.Summaries.Length,
            PathologyLabSeeder.Summaries.Select(s => (s.Report, s.Text)).Distinct().Count());
    }

    [Fact]
    public async Task A_deleted_starter_summary_does_not_come_back_with_the_catalogue()
    {
        var clinic = Guid.NewGuid();
        await using (var db = _db.CreateContext(clinic)) await PathologyLabSeeder.SeedAsync(db);

        var lab = new PathologyLabService(_db.CreateFactory(clinic), _clock);
        Guid widal;
        await using (var db = _db.CreateContext(clinic))
            widal = (await db.LabReports.SingleAsync(r => r.Name == "Widal Test")).Id;

        var starters = await lab.GetSummariesAsync(widal);
        Assert.Equal(PathologyLabSeeder.Summaries.Where(s => s.Report == "Widal Test").Select(s => s.Text), starters.Select(s => s.Text));
        await lab.DeleteSummaryAsync(starters[0].Id);

        await using (var db = _db.CreateContext(clinic)) await PathologyLabSeeder.SeedAsync(db);

        Assert.Equal(starters.Skip(1).Select(s => s.Text), (await lab.GetSummariesAsync(widal)).Select(s => s.Text));
    }
}
