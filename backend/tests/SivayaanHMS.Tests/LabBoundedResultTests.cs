using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Tests;

/// <summary>
/// An analyser that cannot read past its limit reports "&lt; 148" or
/// "&gt; 1000", and a real report carries those. The result box takes them,
/// they flag against the reference range where the comparison is certain,
/// and free text in a numeric analyte is still refused.
/// </summary>
[Trait("Category", TestCategory.QA)]
public sealed class LabBoundedResultTests : IAsyncLifetime
{
    private readonly TestDb _db = new();
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly PackageClock _clock = new(DateTime.Today.AddHours(10));
    private readonly Guid _patient = Guid.NewGuid();
    private readonly Guid _panel = Guid.NewGuid();
    private readonly Guid _ldh = Guid.NewGuid();
    private PathologyLabService _lab = null!;

    public async Task InitializeAsync()
    {
        await _db.MigrateAsync();
        _lab = new PathologyLabService(_db.CreateFactory(_tenant), _clock);

        await using var db = _db.CreateContext(_tenant);
        db.Patients.Add(new Patient { Id = _patient, PatientNo = "L00001", Name = "Ravi Kumar", Phone = "9876543210", Age = 52, Gender = Gender.Male });
        db.LabAnalytes.Add(new LabAnalyte
        {
            Id = _ldh, Name = "LDH", Category = "Cardiac", Units = "U/L",
            ResultType = LabResultType.Numeric, Active = true,
        });
        // The range a real LDH assay carries, and the reason "< 148" matters:
        // the analyser's floor sits below the bottom of it.
        db.LabAnalyteReferenceRanges.Add(new LabAnalyteReferenceRange
        {
            AnalyteId = _ldh, LowValue = 211m, HighValue = 911m, Label = "Adult",
        });
        db.LabReports.Add(new LabReport { Id = _panel, Name = "LDH", Category = "Cardiac", Price = 400m });
        db.LabReportAnalytes.Add(new LabReportAnalyte { ReportId = _panel, AnalyteId = _ldh, SequenceOrder = 1 });
        await db.SaveChangesAsync();
    }

    public Task DisposeAsync()
    {
        _db.Dispose();
        return Task.CompletedTask;
    }

    private async Task<Guid> OrderedLineAsync()
    {
        var order = await _lab.SaveOrderAsync(
            new LabOrder { PatientId = _patient, PatientName = "Ravi Kumar", PatientNo = "L00001", OrderDate = _clock.Now },
            [new LabOrderLine { ReportId = _panel, ReportName = "LDH", Price = 400m }]);
        return order.Reports.First().Id;
    }

    private Task<LabResult> SaveAsync(Guid line, string value) =>
        _lab.SaveResultAsync(line, _ldh, "LDH", "U/L", value, LabResultType.Numeric, "tech@clinic");

    [Theory]
    // A plain number still reads as it always did.
    [InlineData("12.5", PathologyLabService.NumericBound.Exact, 12.5)]
    [InlineData("  88 ", PathologyLabService.NumericBound.Exact, 88)]
    // Bounded, in each of the forms a technician may type or paste.
    [InlineData("<148", PathologyLabService.NumericBound.Below, 148)]
    [InlineData("< 148", PathologyLabService.NumericBound.Below, 148)]
    [InlineData("<=148", PathologyLabService.NumericBound.Below, 148)]
    [InlineData("≤ 148", PathologyLabService.NumericBound.Below, 148)]
    [InlineData("> 1000", PathologyLabService.NumericBound.Above, 1000)]
    [InlineData(">=1000", PathologyLabService.NumericBound.Above, 1000)]
    [InlineData("≥ 1000", PathologyLabService.NumericBound.Above, 1000)]
    public void A_bounded_value_reads_as_its_bound_and_its_number(string text, PathologyLabService.NumericBound bound, double value)
    {
        var parsed = PathologyLabService.ParseNumeric(text);
        Assert.NotNull(parsed);
        Assert.Equal(bound, parsed!.Value.Bound);
        Assert.Equal((decimal)value, parsed.Value.Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("<")]
    [InlineData("< mg")]
    [InlineData("12 to 14")]
    public void Text_that_is_not_a_number_does_not_read_as_one(string text) =>
        Assert.Null(PathologyLabService.ParseNumeric(text));

    [Fact]
    public void A_bound_flags_only_where_the_comparison_is_certain()
    {
        static PathologyLabService.NumericResult R(string s) => PathologyLabService.ParseNumeric(s)!.Value;

        // Every value below 148 is below the range's floor of 211, so this is
        // Low whatever the analyser could not see.
        Assert.Equal(LabResultFlag.Low, PathologyLabService.FlagFor(R("< 148"), 211m, 911m));
        Assert.Equal(LabResultFlag.High, PathologyLabService.FlagFor(R("> 1000"), 211m, 911m));

        // A bound that straddles the range tells us nothing, so it is left
        // unflagged rather than guessed at - a flag has to be trustworthy.
        Assert.Equal(LabResultFlag.Normal, PathologyLabService.FlagFor(R("< 500"), 211m, 911m));
        Assert.Equal(LabResultFlag.Normal, PathologyLabService.FlagFor(R("> 300"), 211m, 911m));

        // One-sided ranges: "< 5" is comfortably inside "< 30".
        Assert.Equal(LabResultFlag.Normal, PathologyLabService.FlagFor(R("< 5"), null, 30m));
        Assert.Equal(LabResultFlag.High, PathologyLabService.FlagFor(R("> 30"), null, 30m));

        // Plain numbers flag as they always did.
        Assert.Equal(LabResultFlag.Low, PathologyLabService.FlagFor(R("180"), 211m, 911m));
        Assert.Equal(LabResultFlag.Normal, PathologyLabService.FlagFor(R("400"), 211m, 911m));
        Assert.Equal(LabResultFlag.High, PathologyLabService.FlagFor(R("950"), 211m, 911m));
    }

    [Fact]
    public async Task A_below_limit_result_is_stored_as_typed_and_flagged_low()
    {
        var line = await OrderedLineAsync();

        var saved = await SaveAsync(line, "< 148");

        // Stored verbatim: the report prints what the analyser said, not a
        // number we invented for it.
        Assert.Equal("< 148", saved.ResultValue);
        Assert.Equal(LabResultFlag.Low, saved.Flag);
        Assert.Equal("211 - 911", saved.ReferenceRangeDisplay);
    }

    [Fact]
    public async Task A_numeric_analyte_refuses_free_text()
    {
        var line = await OrderedLineAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => SaveAsync(line, "not run"));
        Assert.Contains("LDH takes a number", ex.Message);

        // Nothing was stored, so the order still counts as unreported and the
        // verify guard will still catch it.
        await using var db = _db.CreateContext(_tenant);
        Assert.Empty(await db.LabResults.Where(r => r.OrderReportId == line).ToListAsync());
    }

    [Fact]
    public async Task A_blank_still_clears_a_result_rather_than_being_refused()
    {
        var line = await OrderedLineAsync();
        await SaveAsync(line, "< 148");

        var cleared = await SaveAsync(line, "");

        Assert.Equal("", cleared.ResultValue);
    }
}
