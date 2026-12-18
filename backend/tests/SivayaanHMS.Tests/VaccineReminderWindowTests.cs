using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Tests;

/// <summary>
/// Which vaccine doses the Reminders screen is allowed to call about.
///
/// A clinic can only chase what it could have given. A three-year-old
/// registering today has a dozen doses behind them that this clinic never
/// saw; listing those as "due" buried the ones actually coming up and read
/// as if the clinic had neglected a year of care. So the call list starts at
/// the day the patient joined.
///
/// The Immunization tab is deliberately not changed by any of this — the
/// whole schedule, missed doses included, is a clinical record and a
/// different question from who to ring today.
/// </summary>
[Trait("Category", TestCategory.QA)]
public sealed class VaccineReminderWindowTests : IAsyncLifetime
{
    private readonly TestDb _db = new();
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly TestClock _clock = new(DateTime.Today.AddHours(10));

    private readonly Guid _sixWeekDose = Guid.NewGuid();
    private readonly Guid _tenWeekDose = Guid.NewGuid();

    private static DateTime Today => DateTime.Today;

    public async Task InitializeAsync()
    {
        await _db.MigrateAsync();

        await using var db = _db.CreateContext(_tenant);
        db.VaccineMasters.Add(new VaccineMaster
        {
            Id = _sixWeekDose, Name = "Pentavalent", DoseNumber = 1,
            RecommendedAgeDays = 42, Category = "Primary", SequenceOrder = 1,
        });
        db.VaccineMasters.Add(new VaccineMaster
        {
            Id = _tenWeekDose, Name = "Pentavalent", DoseNumber = 2,
            RecommendedAgeDays = 70, Category = "Primary", SequenceOrder = 2,
        });
        await db.SaveChangesAsync();

        await new SettingsService(_db.CreateFactory(_tenant))
            .SaveGeneralAsync(new GeneralSettings { PediatricsEnabled = true });
    }

    public Task DisposeAsync()
    {
        _db.Dispose();
        return Task.CompletedTask;
    }

    private AppointmentsService Appointments()
    {
        var factory = _db.CreateFactory(_tenant);
        return new AppointmentsService(factory, new SettingsService(factory), _clock);
    }

    /// <param name="bornDaysAgo">Age today, in days.</param>
    /// <param name="joinedDaysAgo">When this clinic first registered them.</param>
    private async Task<Guid> AddChild(string name, int bornDaysAgo, int joinedDaysAgo)
    {
        var id = Guid.NewGuid();
        await using var db = _db.CreateContext(_tenant);
        var patient = new Patient
        {
            Id = id, PatientNo = name, Name = name, Phone = "9000000001",
            DateOfBirth = Today.AddDays(-bornDaysAgo),
        };
        db.Patients.Add(patient);
        await db.SaveChangesAsync();

        // CreatedAt is stamped by AppDbContext on insert and cannot be set by
        // the caller - which is exactly why it is trustworthy as the date the
        // patient joined. Backdating therefore takes a second save, where the
        // row is Modified and the stamp is left alone.
        patient.CreatedAt = Today.AddDays(-joinedDaysAgo);
        await db.SaveChangesAsync();
        return id;
    }

    [Fact]
    public async Task A_dose_that_fell_due_before_the_patient_registered_is_not_chased()
    {
        // Registered a week ago at ten weeks old: the six-week dose was
        // missed somewhere else, long before this clinic met them.
        await AddChild("Late joiner", bornDaysAgo: 70, joinedDaysAgo: 7);

        var due = await Appointments().GetDueRemindersAsync(leadDays: 30, ReminderFilter.Vaccination);

        Assert.DoesNotContain(due.SelectMany(d => d.Parts.Count > 0 ? d.Parts : [d]),
            p => p.Description.Contains("dose 1") || p.Description == "Pentavalent vaccine due");
    }

    [Fact]
    public async Task A_dose_falling_due_after_registration_is_chased()
    {
        // Registered at birth, now six weeks old: this clinic has had them
        // all along, so the dose due today is squarely its job.
        await AddChild("Ours all along", bornDaysAgo: 42, joinedDaysAgo: 42);

        var due = await Appointments().GetDueRemindersAsync(leadDays: 30, ReminderFilter.Vaccination);

        Assert.Contains(due, d => d.PatientName == "Ours all along");
    }

    [Fact]
    public async Task A_dose_missed_since_registration_still_shows_inside_the_grace_window()
    {
        // Registered at birth and the six-week dose went by three weeks ago.
        // That one is the clinic's to chase: it happened on their watch.
        await AddChild("Recently missed", bornDaysAgo: 63, joinedDaysAgo: 63);

        var due = await Appointments().GetDueRemindersAsync(leadDays: 3, ReminderFilter.Vaccination);

        Assert.Contains(due, d => d.PatientName == "Recently missed");
    }

    [Fact]
    public async Task Skipping_an_overdue_dose_leaves_the_next_one_showing()
    {
        // Ten weeks old, with us from birth: dose 1 is three weeks overdue
        // and dose 2 is due today.
        var child = await AddChild("Two doses", bornDaysAgo: 70, joinedDaysAgo: 70);
        var appointments = Appointments();

        var before = await appointments.GetDueReminderPartsAsync(30);
        var overdue = before.Single(p => p.PatientId == child && p.Description.Contains("Pentavalent") && !p.Description.Contains("dose 2"));
        var upcoming = before.Single(p => p.Description.Contains("dose 2"));
        Assert.True(overdue.DueOn < Today, "dose 1 should be the overdue one");

        await appointments.SkipReminderAsync(
            overdue.SourceKind, overdue.SourceId, child, overdue.DueOn, skippedBy: "reception@twinkle",
            reason: "Parent had the dose given elsewhere");

        var after = await appointments.GetDueReminderPartsAsync(30);

        // The skipped one is gone for good, and the next dose is what the
        // desk is now looking at.
        Assert.DoesNotContain(after, p => p.SourceId == overdue.SourceId);
        Assert.Contains(after, p => p.SourceId == upcoming.SourceId);
    }

    [Fact]
    public async Task A_dose_not_yet_due_cannot_be_skipped()
    {
        // Skipping something still to come would hide a dose the clinic
        // fully intends to give — the opposite of what the button is for.
        var child = await AddChild("Not yet", bornDaysAgo: 42, joinedDaysAgo: 42);
        var appointments = Appointments();

        var parts = await appointments.GetDueReminderPartsAsync(30);
        // Dose 2, four weeks off - a dose the clinic fully means to give.
        var upcoming = parts.Single(p => p.PatientId == child && p.DueOn > Today);

        await Assert.ThrowsAsync<InvalidOperationException>(() => appointments.SkipReminderAsync(
            upcoming.SourceKind, upcoming.SourceId, child, upcoming.DueOn, skippedBy: "reception@twinkle",
            reason: "Parent had the dose given elsewhere"));
    }

    [Fact]
    public async Task Skipping_a_dose_needs_a_reason_and_is_audited()
    {
        // Taking a dose off the call list for good is a cancellation like any
        // other: CLAUDE.md requires it carry a reason and leave an audit entry,
        // so Reports -> Cancellations can answer who stopped chasing it, and why.
        var child = await AddChild("Audited", bornDaysAgo: 70, joinedDaysAgo: 70);
        var appointments = Appointments();

        var overdue = (await appointments.GetDueReminderPartsAsync(30))
            .Single(p => p.PatientId == child && p.DueOn < Today);

        var blank = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            appointments.SkipReminderAsync(overdue.SourceKind, overdue.SourceId, child, overdue.DueOn,
                                           skippedBy: "reception@twinkle", reason: "   "));
        Assert.Contains("Say why", blank.Message);

        // Refused means refused: nothing came off the list.
        Assert.Contains(await appointments.GetDueReminderPartsAsync(30), p => p.SourceId == overdue.SourceId);

        await appointments.SkipReminderAsync(overdue.SourceKind, overdue.SourceId, child, overdue.DueOn,
                                             skippedBy: "reception@twinkle",
                                             reason: "Dose given at the government camp");

        await using var db = _db.CreateContext(_tenant);
        var entry = db.AuditLog.Single(a => a.RecordId == overdue.SourceId);
        Assert.Equal("Reminders", entry.Module);
        Assert.Equal("reception@twinkle", entry.By);
        Assert.Equal("Dose given at the government camp", entry.Reason);
        Assert.Equal(child, entry.PatientId);
        Assert.Equal(0m, entry.Amount);
    }

    private sealed class TestClock(DateTime now) : IClock
    {
        public DateTime Now { get; set; } = now;
    }

    [Fact]
    public async Task Marking_a_reminder_that_is_not_on_the_list_is_refused_in_words()
    {
        // An empty or stale request was a server error from the foreign key (found by the API
        // sweep, ApiNegativeTests): no kind, no source, no patient - or a patient who is gone.
        var appointments = Appointments();
        async Task<string> Refusal(ReminderSourceKind kind, Guid source, Guid patient) =>
            (await Assert.ThrowsAsync<InvalidOperationException>(() => appointments.SetReminderRowAsync(
                kind, source, patient, Today, reminded: true, leadDays: 3, actionedBy: "desk"))).Message;

        var child = await AddChild("Ira", bornDaysAgo: 50, joinedDaysAgo: 10);
        Assert.Equal("Choose a reminder from the list.", await Refusal(default, Guid.Empty, Guid.Empty));
        Assert.Equal("Choose a reminder from the list.", await Refusal(ReminderSourceKind.VaccineDue, _sixWeekDose, Guid.Empty));
        Assert.Equal("Choose a reminder from the list.", await Refusal(ReminderSourceKind.VaccineDue, Guid.Empty, child));
        Assert.Equal("That patient no longer exists.", await Refusal(ReminderSourceKind.VaccineDue, _sixWeekDose, Guid.NewGuid()));

        await using var db = _db.CreateContext(_tenant);
        Assert.Empty(db.ReminderLogs);
    }
}
