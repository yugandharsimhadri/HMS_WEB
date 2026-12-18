using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Tests;

/// <summary>
/// Standard phrases for a descriptive result, and the guide that marks one as
/// the likely one for a patient.
/// </summary>
[Trait("Category", TestCategory.QA)]
public sealed class LabResultPhraseTests : IAsyncLifetime
{
    private readonly TestDb _db = new();
    private readonly PackageClock _clock = new(new DateTime(2026, 12, 14, 9, 0, 0));
    private readonly Guid _tenant = Guid.NewGuid();

    public Task InitializeAsync() => _db.MigrateAsync();

    public Task DisposeAsync()
    {
        _db.Dispose();
        return Task.CompletedTask;
    }

    private PathologyLabService Lab() => new(_db.CreateFactory(_tenant), _clock);

    // ── The rule, with no database in the way ─────────────────────────────

    [Fact]
    public void A_phrase_with_no_guide_is_never_marked()
    {
        // Every white-cell and platelet phrase is like this. Suggesting all of
        // them is the same as suggesting none, and a mark that means nothing
        // teaches the counter to ignore the marks that do.
        var phrase = new LabResultPhrase { Text = "ADEQUATE." };

        Assert.False(PathologyLabService.PhraseSuggested(phrase, null));
        Assert.False(PathologyLabService.PhraseSuggested(phrase, 12.0m));
    }

    [Fact]
    public void A_phrase_whose_guide_has_not_been_entered_is_not_marked()
    {
        var phrase = Guided(8.0m, 10.5m);

        Assert.False(PathologyLabService.PhraseSuggested(phrase, null));
    }

    [Fact]
    public void A_guide_value_inside_the_band_marks_the_phrase()
    {
        var phrase = Guided(8.0m, 10.5m);

        Assert.True(PathologyLabService.PhraseSuggested(phrase, 9.2m));
    }

    [Fact]
    public void The_bounds_are_inclusive()
    {
        // A haemoglobin of exactly 8 is in the 8-to-10.5 band. Excluding the
        // ends would leave values that match no phrase at all.
        var phrase = Guided(8.0m, 10.5m);

        Assert.True(PathologyLabService.PhraseSuggested(phrase, 8.0m));
        Assert.True(PathologyLabService.PhraseSuggested(phrase, 10.5m));
        Assert.False(PathologyLabService.PhraseSuggested(phrase, 7.9m));
        Assert.False(PathologyLabService.PhraseSuggested(phrase, 10.6m));
    }

    [Fact]
    public void A_band_can_be_open_at_either_end()
    {
        // "below 8" and "12 and above" are real bands on a laboratory's sheet.
        var below = Guided(null, 8.0m);
        var above = Guided(12.0m, null);

        Assert.True(PathologyLabService.PhraseSuggested(below, 3.0m));
        Assert.False(PathologyLabService.PhraseSuggested(below, 9.0m));
        Assert.True(PathologyLabService.PhraseSuggested(above, 15.0m));
        Assert.False(PathologyLabService.PhraseSuggested(above, 11.0m));
    }

    [Fact]
    public void A_guide_with_no_bounds_at_all_marks_nothing()
    {
        // Otherwise naming an analyte and leaving both boxes empty would mark
        // the phrase for every patient who had that test.
        var phrase = new LabResultPhrase { Text = "x", GuideAnalyteId = Guid.NewGuid() };

        Assert.False(PathologyLabService.PhraseSuggested(phrase, 9.0m));
    }

    [Theory]
    [InlineData("9.2", 9.2)]
    [InlineData(" 9.2 ", 9.2)]
    [InlineData("< 4", 4.0)]
    [InlineData("> 1000", 1000.0)]
    [InlineData("", null)]
    [InlineData("Non reactive", null)]
    public void A_result_reads_as_a_number_where_it_is_one(string value, double? expected)
    {
        // An analyser reports "< 4" below its detection limit. Taking the bound
        // as the value is near enough to pick a phrase by - a haemoglobin under
        // 4 is in the same band as one of 4.
        var parsed = PathologyLabService.ParseResult(value);

        Assert.Equal(expected is null ? null : (decimal)expected.Value, parsed);
    }

    // ── End to end, against a real order ──────────────────────────────────

    [Fact]
    public async Task The_seeded_smear_phrases_are_offered_on_their_analytes()
    {
        await SeedAsync();
        await using var db = _db.CreateContext(_tenant);

        var rbc = await AnalyteIdAsync(db, "RBC Morphology");
        var platelets = await AnalyteIdAsync(db, "Platelets on Smear");

        var rbcPhrases = await Lab().GetPhrasesAsync(rbc);
        var plateletPhrases = await Lab().GetPhrasesAsync(platelets);

        Assert.Equal(4, rbcPhrases.Count);
        Assert.Contains(rbcPhrases, p => p.Phrase.Text == "NORMOCYTIC NORMOCHROMIC RBCS.");
        Assert.Equal(["ADEQUATE.", "INCREASED.", "REDUCED."], plateletPhrases.Select(p => p.Phrase.Text));
    }

    [Fact]
    public async Task Every_seeded_red_cell_phrase_is_guided_by_haemoglobin()
    {
        await SeedAsync();
        await using var db = _db.CreateContext(_tenant);

        var haemoglobin = await AnalyteIdAsync(db, "Hemoglobin");
        var phrases = await Lab().GetPhrasesAsync(await AnalyteIdAsync(db, "RBC Morphology"));

        Assert.All(phrases, p =>
        {
            Assert.Equal(haemoglobin, p.Phrase.GuideAnalyteId);
            Assert.NotNull(p.Phrase.GuideLow);
            Assert.NotNull(p.Phrase.GuideHigh);
        });
    }

    [Fact]
    public async Task No_red_cell_phrase_is_marked_before_the_haemoglobin_is_entered()
    {
        await SeedAsync();
        var order = await OrderAsync(haemoglobin: null);

        await using var db = _db.CreateContext(_tenant);
        var phrases = await Lab().GetPhrasesAsync(await AnalyteIdAsync(db, "RBC Morphology"), order);

        Assert.DoesNotContain(phrases, p => p.Suggested);
    }

    [Fact]
    public async Task The_haemoglobin_on_the_order_marks_the_phrase_that_goes_with_it()
    {
        await SeedAsync();

        // 15.9 is a normal haemoglobin, so the normal red cells are the likely
        // finding; 5.0 is a severe anaemia, so the anisopoikilocytosis one is.
        var healthy = await OrderAsync(haemoglobin: "15.9");
        var anaemic = await OrderAsync(haemoglobin: "5.0");

        await using var db = _db.CreateContext(_tenant);
        var rbc = await AnalyteIdAsync(db, "RBC Morphology");

        var forHealthy = await Lab().GetPhrasesAsync(rbc, healthy);
        var forAnaemic = await Lab().GetPhrasesAsync(rbc, anaemic);

        Assert.Equal(["NORMOCYTIC NORMOCHROMIC RBCS."],
                     forHealthy.Where(p => p.Suggested).Select(p => p.Phrase.Text));
        Assert.All(forAnaemic.Where(p => p.Suggested), p => Assert.StartsWith("ANISOPOIKILOCYTOSIS", p.Phrase.Text));
    }

    [Fact]
    public async Task A_platelet_phrase_is_never_marked_however_the_order_reads()
    {
        await SeedAsync();
        var order = await OrderAsync(haemoglobin: "5.0");

        await using var db = _db.CreateContext(_tenant);
        var phrases = await Lab().GetPhrasesAsync(await AnalyteIdAsync(db, "Platelets on Smear"), order);

        Assert.DoesNotContain(phrases, p => p.Suggested);
    }

    [Fact]
    public async Task One_patients_numbers_never_mark_anothers_phrases()
    {
        // The guide is read from the order being typed into, not from whatever
        // result happens to be in the clinic.
        await SeedAsync();
        await OrderAsync(haemoglobin: "5.0");
        var healthy = await OrderAsync(haemoglobin: "15.9");

        await using var db = _db.CreateContext(_tenant);
        var phrases = await Lab().GetPhrasesAsync(await AnalyteIdAsync(db, "RBC Morphology"), healthy);

        Assert.Equal(["NORMOCYTIC NORMOCHROMIC RBCS."],
                     phrases.Where(p => p.Suggested).Select(p => p.Phrase.Text));
    }

    [Fact]
    public async Task Asked_without_an_order_nothing_is_marked()
    {
        // The masters screen asks this way: it is editing the phrases, not
        // reporting a patient.
        await SeedAsync();
        await OrderAsync(haemoglobin: "15.9");

        await using var db = _db.CreateContext(_tenant);
        var phrases = await Lab().GetPhrasesAsync(await AnalyteIdAsync(db, "RBC Morphology"));

        Assert.DoesNotContain(phrases, p => p.Suggested);
    }

    [Fact]
    public async Task A_result_row_says_whether_its_analyte_has_phrases()
    {
        // The entry screen shows the button only where it leads somewhere.
        await SeedAsync();
        var order = await OrderAsync(haemoglobin: "15.9", withSmear: true);

        var rows = await Lab().GetResultRowsAsync(order);

        Assert.True(rows.Single(r => r.AnalyteName == "RBC Morphology").HasPhrases);
        Assert.False(rows.Single(r => r.AnalyteName == "Hemoglobin").HasPhrases);
    }

    [Fact]
    public async Task An_inactive_phrase_is_not_offered()
    {
        await SeedAsync();
        await using var db = _db.CreateContext(_tenant);
        var rbc = await AnalyteIdAsync(db, "RBC Morphology");

        var phrase = await db.LabResultPhrases.FirstAsync(p => p.AnalyteId == rbc);
        phrase.Active = false;
        await db.SaveChangesAsync();

        var phrases = await Lab().GetPhrasesAsync(rbc);

        Assert.Equal(3, phrases.Count);
        Assert.DoesNotContain(phrases, p => p.Phrase.Id == phrase.Id);
    }

    [Fact]
    public async Task A_phrase_needs_some_text()
    {
        await SeedAsync();
        await using var db = _db.CreateContext(_tenant);
        var rbc = await AnalyteIdAsync(db, "RBC Morphology");

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Lab().SavePhraseAsync(new LabResultPhrase { AnalyteId = rbc, Text = "   " }));

        Assert.Equal("A phrase needs some text.", error.Message);
    }

    [Fact]
    public async Task A_guide_range_cannot_start_above_where_it_ends()
    {
        await SeedAsync();
        await using var db = _db.CreateContext(_tenant);
        var rbc = await AnalyteIdAsync(db, "RBC Morphology");

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Lab().SavePhraseAsync(new LabResultPhrase
            {
                AnalyteId = rbc, Text = "x", GuideAnalyteId = rbc, GuideLow = 12, GuideHigh = 8
            }));

        Assert.Equal("The guide range starts above where it ends.", error.Message);
    }

    [Fact]
    public async Task Seeding_twice_does_not_add_the_phrases_twice()
    {
        await using (var db = _db.CreateContext(_tenant))
        {
            await PathologyLabSeeder.SeedAsync(db);
            await PathologyLabSeeder.SeedAsync(db);
        }

        await using var check = _db.CreateContext(_tenant);
        Assert.Equal(PathologyLabSeeder.Phrases.Length, await check.LabResultPhrases.CountAsync());
    }

    [Fact]
    public async Task A_clinic_that_reworded_a_phrase_keeps_its_wording()
    {
        // Phrases are matched on their text, so re-running the seed does not
        // undo a clinic's edits - it only adds what is not there.
        await SeedAsync();

        await using (var db = _db.CreateContext(_tenant))
        {
            var rbc = await AnalyteIdAsync(db, "RBC Morphology");
            var phrase = await db.LabResultPhrases.FirstAsync(p => p.AnalyteId == rbc);
            phrase.Text = "Our own wording.";
            await db.SaveChangesAsync();
        }

        await SeedAsync();

        await using var check = _db.CreateContext(_tenant);
        Assert.Contains(check.LabResultPhrases, p => p.Text == "Our own wording.");
    }

    // ── Fixtures ──────────────────────────────────────────────────────────

    private static LabResultPhrase Guided(decimal? low, decimal? high) => new()
    {
        Text = "NORMOCYTIC MILDLY HYPOCHROMIC RBCS.",
        GuideAnalyteId = Guid.NewGuid(),
        GuideLow = low,
        GuideHigh = high
    };

    private async Task SeedAsync()
    {
        await using var db = _db.CreateContext(_tenant);
        await PathologyLabSeeder.SeedAsync(db);
    }

    private static async Task<Guid> AnalyteIdAsync(AppDbContext db, string name) =>
        (await db.LabAnalytes.FirstAsync(a => a.Name == name)).Id;

    /// <summary>
    /// An order carrying the smear panel, with a haemoglobin already entered
    /// when one is given.
    /// </summary>
    private async Task<Guid> OrderAsync(string? haemoglobin, bool withSmear = true)
    {
        await using var db = _db.CreateContext(_tenant);

        var suffix = Guid.NewGuid().ToString()[..6];
        var patient = new Patient
        {
            PatientNo = $"P{suffix}", Name = $"Patient {suffix}", Gender = Gender.Male, Age = 40
        };
        db.Patients.Add(patient);

        var cbc = await db.LabReports.FirstAsync(r => r.Name == "Complete Blood Picture (CBC)");
        var smear = await db.LabReports.FirstAsync(r => r.Name == "Peripheral Smear Examination");
        var haemoglobinId = await AnalyteIdAsync(db, "Hemoglobin");

        var order = new LabOrder
        {
            OrderNo = $"LAB{suffix}",
            PatientId = patient.Id,
            PatientName = patient.Name,
            PatientNo = patient.PatientNo,
            OrderDate = _clock.Now
        };

        var cbcLine = new LabOrderReport { ReportId = cbc.Id, ReportName = cbc.Name, Price = cbc.Price };
        if (haemoglobin is not null)
            cbcLine.Results.Add(new LabResult
            {
                AnalyteId = haemoglobinId,
                AnalyteName = "Hemoglobin",
                ResultValue = haemoglobin,
                Units = "g/dL"
            });

        order.Reports.Add(cbcLine);
        if (withSmear)
            order.Reports.Add(new LabOrderReport { ReportId = smear.Id, ReportName = smear.Name, Price = smear.Price });

        db.LabOrders.Add(order);
        await db.SaveChangesAsync();
        return order.Id;
    }
}
