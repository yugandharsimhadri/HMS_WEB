using System.Text.Json;
using System.Text.Json.Serialization;
using SivayaanHMS.Core;
using SivayaanHMS.Data;
using SivayaanHMS.Data.Enterprise;

namespace SivayaanHMS.Tests;

/// <summary>
/// Festive themes: platform support schedules Christmas and Sankranthi, a clinic shows the one whose days
/// cover today and whose clinics include it, and the clinic's own switch can turn it off. A theme is
/// a decoration, so what is tested is who sees it and when - and that the waiting-room board gains a
/// kind and a greeting, nothing about anyone.
/// </summary>
[Trait("Category", TestCategory.QA)]
public sealed class FestiveThemeTests : IAsyncLifetime
{
    private readonly TestDb _db = new();
    private readonly PackageClock _clock = new(new DateTime(2026, 12, 24, 10, 0, 0));
    private readonly Guid _cityCare = Guid.NewGuid();
    private readonly Guid _sriLakshmi = Guid.NewGuid();

    private FestiveCalendar Calendar => new(_db.Options, _clock);
    private FestiveThemeService Themes => new(_db.Options, _clock, new EnterpriseHealthService(_db.Options, _clock));

    public async Task InitializeAsync()
    {
        await _db.MigrateAsync();
        await using var db = _db.CreateContext(Guid.Empty);
        db.Tenants.Add(new Tenant { Id = _cityCare, Slug = "citycare", ClinicName = "City Care" });
        db.Tenants.Add(new Tenant { Id = _sriLakshmi, Slug = "srilakshmi", ClinicName = "Sri Lakshmi" });
        await db.SaveChangesAsync();
    }

    public Task DisposeAsync()
    {
        _db.Dispose();
        return Task.CompletedTask;
    }

    private static FestiveThemeEdit Edit(
        DateTime from, DateTime to, bool on = true, string greeting = "Merry Christmas from {clinic}",
        bool every = true, params Guid[] clinics)
        => new(on, from, to, greeting, null, every, [.. clinics]);

    [Fact]
    public async Task Both_themes_start_off_dated_for_the_season()
    {
        var themes = await Themes.GetAsync();

        Assert.Equal([FestiveKind.Christmas, FestiveKind.Sankranthi], themes.Select(t => t.Kind));
        Assert.All(themes, t => Assert.False(t.IsOn));
        Assert.Equal("మకర సంక్రాంతి శుభాకాంక్షలు", themes.Single(t => t.Kind == FestiveKind.Sankranthi).GreetingLocal);
        Assert.Null((await Calendar.TodayAsync(_cityCare, clinicAllows: true)).Kind);
    }

    [Fact]
    public async Task A_theme_on_today_shows_to_every_clinic_and_on_the_sign_in_page()
    {
        await Themes.SaveAsync(FestiveKind.Christmas, Edit(new(2026, 12, 20), new(2027, 1, 1)), "enterpriseadmin");

        var today = await Calendar.TodayAsync(_cityCare, clinicAllows: true);
        Assert.Equal(FestiveKind.Christmas, today.Kind);
        Assert.Equal("Merry Christmas from {clinic}", today.Greeting);
        Assert.Equal(FestiveKind.Christmas, (await Calendar.TodayForEveryClinicAsync()).Kind);

        var saved = (await Themes.GetAsync()).Single(t => t.Kind == FestiveKind.Christmas);
        Assert.Equal("enterpriseadmin", saved.UpdatedBy);
    }

    [Fact]
    public async Task It_shows_only_between_its_first_and_last_day()
    {
        await Themes.SaveAsync(FestiveKind.Christmas, Edit(new(2026, 12, 20), new(2026, 12, 24)), null);
        Assert.Equal(FestiveKind.Christmas, (await Calendar.TodayAsync(_cityCare, true)).Kind);   // the last day still shows

        _clock.Now = new DateTime(2026, 12, 25, 0, 1, 0);
        Assert.Null((await Calendar.TodayAsync(_cityCare, true)).Kind);

        _clock.Now = new DateTime(2026, 12, 19, 23, 59, 0);
        Assert.Null((await Calendar.TodayAsync(_cityCare, true)).Kind);
    }

    [Fact]
    public async Task A_theme_switched_off_or_turned_off_by_the_clinic_shows_nothing()
    {
        await Themes.SaveAsync(FestiveKind.Christmas, Edit(new(2026, 12, 20), new(2027, 1, 1)), null);
        Assert.Null((await Calendar.TodayAsync(_cityCare, clinicAllows: false)).Kind);

        await Themes.SaveAsync(FestiveKind.Christmas, Edit(new(2026, 12, 20), new(2027, 1, 1), on: false), null);
        Assert.Null((await Calendar.TodayAsync(_cityCare, clinicAllows: true)).Kind);
        Assert.Null((await Calendar.TodayForEveryClinicAsync()).Kind);
    }

    [Fact]
    public async Task Chosen_clinics_see_it_and_the_rest_and_the_sign_in_page_do_not()
    {
        _clock.Now = new DateTime(2027, 1, 14, 9, 0, 0);
        await Themes.SaveAsync(FestiveKind.Sankranthi,
            Edit(new(2027, 1, 13), new(2027, 1, 17), greeting: "Happy Makara Sankranthi from {clinic}", every: false, clinics: _sriLakshmi), null);

        Assert.Equal(FestiveKind.Sankranthi, (await Calendar.TodayAsync(_sriLakshmi, true)).Kind);
        Assert.Null((await Calendar.TodayAsync(_cityCare, true)).Kind);
        Assert.Null((await Calendar.TodayForEveryClinicAsync()).Kind);
    }

    [Fact]
    public async Task The_clinics_own_switch_is_on_until_it_is_turned_off()
    {
        var settings = new SettingsService(_db.CreateFactory(_cityCare));
        var general = await settings.GetGeneralAsync();
        Assert.True(general.FestiveDecorations);

        general.FestiveDecorations = false;
        await settings.SaveGeneralAsync(general);
        Assert.False((await new SettingsService(_db.CreateFactory(_cityCare)).GetGeneralAsync()).FestiveDecorations);
    }

    [Fact]
    public async Task The_waiting_room_board_carries_the_theme_and_nothing_about_anyone()
    {
        await Themes.SaveAsync(FestiveKind.Christmas,
            Edit(new(2026, 12, 20), new(2027, 1, 1), every: false, clinics: _cityCare), null);
        var display = new WaitingDisplayService(_db.CreateFactory(_cityCare), _db.Options, _clock);

        var board = await display.BoardAsync();

        Assert.Equal(FestiveKind.Christmas, board.Festive?.Kind);
        var json = JsonSerializer.Serialize(board.Festive, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Converters = { new JsonStringEnumConverter() },
        });
        Assert.Equal("""{"kind":"Christmas","greeting":"Merry Christmas from {clinic}","greetingLocal":null}""", json);
        Assert.DoesNotContain(_cityCare.ToString(), JsonSerializer.Serialize(board));
    }

    [Theory]
    [InlineData("", "Write the greeting the clinics will see.")]
    [InlineData("   ", "Write the greeting the clinics will see.")]
    public async Task A_theme_without_a_greeting_is_refused(string greeting, string message)
    {
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Themes.SaveAsync(FestiveKind.Christmas, Edit(new(2026, 12, 20), new(2027, 1, 1), greeting: greeting), null));
        Assert.Equal(message, refused.Message);
    }

    [Fact]
    public async Task Wrong_days_a_long_greeting_or_no_clinics_are_refused_in_words()
    {
        async Task<string> Refused(FestiveKind kind, FestiveThemeEdit edit)
            => (await Assert.ThrowsAsync<InvalidOperationException>(() => Themes.SaveAsync(kind, edit, null))).Message;

        Assert.Equal("The last day can't be before the first.",
            await Refused(FestiveKind.Christmas, Edit(new(2026, 12, 24), new(2026, 12, 20))));
        Assert.Equal("A festive theme can show for 31 days at most.",
            await Refused(FestiveKind.Christmas, Edit(new(2026, 12, 1), new(2027, 1, 1))));
        Assert.StartsWith("Keep the greeting to 80 characters",
            await Refused(FestiveKind.Christmas, Edit(new(2026, 12, 20), new(2027, 1, 1), greeting: new string('x', 81))));
        Assert.Equal("Choose at least one clinic, or show it to every clinic.",
            await Refused(FestiveKind.Christmas, Edit(new(2026, 12, 20), new(2027, 1, 1), every: false)));
        Assert.Equal("One of the chosen clinics is no longer registered. Choose again.",
            await Refused(FestiveKind.Christmas, Edit(new(2026, 12, 20), new(2027, 1, 1), every: false, clinics: Guid.NewGuid())));
        Assert.Equal("Choose Christmas or Sankranthi.",
            await Refused((FestiveKind)99, Edit(new(2026, 12, 20), new(2027, 1, 1))));

        Assert.All(await Themes.GetAsync(), t => Assert.False(t.IsOn));   // nothing was saved
    }

    [Fact]
    public async Task Two_themes_cannot_both_be_on_for_the_same_day()
    {
        await Themes.SaveAsync(FestiveKind.Christmas, Edit(new(2026, 12, 20), new(2027, 1, 1)), null);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Themes.SaveAsync(FestiveKind.Sankranthi, Edit(new(2026, 12, 31), new(2027, 1, 5), greeting: "Happy Makara Sankranthi"), null));
        Assert.StartsWith("Christmas is on from 20 Dec to 1 Jan 2027, which overlaps.", refused.Message);

        // Off, the same days are fine: only one ever shows.
        await Themes.SaveAsync(FestiveKind.Sankranthi, Edit(new(2026, 12, 31), new(2027, 1, 5), on: false, greeting: "Happy Makara Sankranthi"), null);
    }
}
