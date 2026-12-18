using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging.Abstractions;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Tests;

/// <summary>
/// The waiting-room board — the OPD queue on a television in a public room.
///
/// Two things are being proved here, and the first one matters most. A board
/// hangs where patients, their families, a medical rep and anybody walking
/// past can read it, so what the server sends is a rule: the token code, the
/// patient's name, the doctor's name, counts. The test for that reads the
/// serialized JSON rather than the C# type, because a field added later is on
/// a wall in a public room whether or not the screen chooses to draw it.
///
/// The second is the display key, which lets a television with no sign-in at
/// all show one clinic's queue. A key names its own clinic and nothing else —
/// the same claim <see cref="TenancyIsolationTests"/> makes about every other
/// read in this application, made again here because this one route is the
/// only anonymous way to a clinic's own data.
/// </summary>
[Trait("Category", TestCategory.Integration)]
public sealed class WaitingDisplayTests : IAsyncLifetime
{
    private readonly TestDb _testDb = new();
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly Guid _otherTenant = Guid.NewGuid();
    private readonly BoardClock _clock = new(DateTime.Today.AddHours(10));

    private readonly Guid _doctor = Guid.NewGuid();
    private readonly Guid _secondDoctor = Guid.NewGuid();
    private readonly Guid _retiredDoctor = Guid.NewGuid();

    private OpdService _opd = null!;
    private WaitingDisplayService _display = null!;

    /// <summary>The phone of every patient below. Distinctive on purpose: the privacy
    /// test looks for it in the response and fails if it is anywhere at all.</summary>
    private const string Phone = "9876500011";

    public async Task InitializeAsync()
    {
        await _testDb.MigrateAsync();
        _opd = new OpdService(_testDb.CreateFactory(_tenant), _clock, NullLogger<OpdService>.Instance);
        _display = new WaitingDisplayService(_testDb.CreateFactory(_tenant), _testDb.Options, _clock);

        await using var db = _testDb.CreateContext(_tenant);
        db.Doctors.Add(new Doctor { Id = _doctor, Name = "Dr A Kumar", TokenPrefix = "DRAK", ConsultationFee = 500m });
        db.Doctors.Add(new Doctor { Id = _secondDoctor, Name = "Dr S Rao", TokenPrefix = "DRSR", ConsultationFee = 400m });
        db.Doctors.Add(new Doctor { Id = _retiredDoctor, Name = "Dr Who Left", TokenPrefix = "DRWL", ConsultationFee = 400m, IsActive = false });
        await db.SaveChangesAsync();
    }

    public Task DisposeAsync()
    {
        _testDb.Dispose();
        return Task.CompletedTask;
    }

    // ── Helpers ───────────────────────────────────────────────────────────

    private async Task<Guid> Patient(string name)
    {
        var id = Guid.NewGuid();
        await using var db = _testDb.CreateContext(_tenant);
        db.Patients.Add(new Patient
        {
            Id = id,
            PatientNo = $"P{Guid.NewGuid().ToString()[..6]}",
            Name = name,
            Phone = Phone,
            Age = 44,
            DateOfBirth = new DateTime(1982, 3, 14),
        });
        await db.SaveChangesAsync();
        return id;
    }

    private async Task<Visit> Book(string name, Guid? doctorId = null)
        => await _opd.BookVisitAsync(await Patient(name), doctorId ?? _doctor, _clock.Now, "Fever", 500m);

    private static DisplayDoctor Panel(DisplayBoard board, Guid doctorId)
        => board.Doctors.Single(d => d.DoctorId == doctorId);

    // ── What the board may say ────────────────────────────────────────────

    [Fact]
    public async Task A_token_in_consultation_is_the_one_being_served()
    {
        var first = await Book("Aarav Rao");
        await Book("Sita Patel");
        await _opd.SetStatusAsync(first.Id, VisitStatus.InConsultation);

        var panel = Panel(await _display.BoardAsync(), _doctor);

        Assert.Equal(first.TokenCode, panel.NowServing!.TokenCode);
        Assert.Equal("Aarav Rao", panel.NowServing.PatientName);

        // The one being seen is not also in the queue behind themselves.
        Assert.DoesNotContain(panel.Next, t => t.TokenCode == first.TokenCode);
        Assert.Equal(1, panel.Waiting);
    }

    [Fact]
    public async Task Between_patients_nothing_is_being_served()
    {
        await Book("Aarav Rao");

        var panel = Panel(await _display.BoardAsync(), _doctor);

        // Not the next one: a board that promotes the next token before the
        // doctor has called them sends somebody in early.
        Assert.Null(panel.NowServing);
        Assert.Equal("Aarav Rao", panel.Next.Single().PatientName);
    }

    [Fact]
    public async Task A_finished_token_stops_being_the_one_being_served()
    {
        var visit = await Book("Aarav Rao");
        await _opd.SetStatusAsync(visit.Id, VisitStatus.InConsultation);
        await _opd.SetStatusAsync(visit.Id, VisitStatus.Completed);

        var panel = Panel(await _display.BoardAsync(), _doctor);

        Assert.Null(panel.NowServing);
        Assert.Empty(panel.Next);
        Assert.Equal(0, panel.Waiting);
    }

    [Fact]
    public async Task A_cancelled_token_is_not_on_the_board()
    {
        await Book("Aarav Rao");
        var cancelled = await Book("Sita Patel");
        await _opd.SetStatusAsync(cancelled.Id, VisitStatus.Cancelled, "Patient went home", "admin");

        var panel = Panel(await _display.BoardAsync(), _doctor);

        Assert.Equal("Aarav Rao", panel.Next.Single().PatientName);
        Assert.Equal(1, panel.Waiting);
    }

    [Fact]
    public async Task Only_a_few_are_named_but_all_of_them_are_counted()
    {
        for (var i = 1; i <= 8; i++) await Book($"Patient {i}");

        var panel = Panel(await _display.BoardAsync(), _doctor);

        // The sixth person's wait is not shortened by their name being on a wall.
        Assert.Equal(WaitingDisplayService.NextShown, panel.Next.Count);
        Assert.Equal(8, panel.Waiting);
        Assert.Equal("Patient 1", panel.Next.First().PatientName);
    }

    [Fact]
    public async Task Each_doctor_counts_only_their_own_queue()
    {
        var mine = await Book("Aarav Rao");
        await Book("Sita Patel", _secondDoctor);
        await _opd.SetStatusAsync(mine.Id, VisitStatus.InConsultation);

        var board = await _display.BoardAsync();

        Assert.Equal("Aarav Rao", Panel(board, _doctor).NowServing!.PatientName);
        Assert.Null(Panel(board, _secondDoctor).NowServing);
        Assert.Equal("Sita Patel", Panel(board, _secondDoctor).Next.Single().PatientName);
        Assert.Equal(0, Panel(board, _doctor).Waiting);
    }

    [Fact]
    public async Task Every_working_doctor_is_on_the_board_before_anybody_arrives()
    {
        var board = await _display.BoardAsync();

        // Empty panels, so the operator can pick a doctor on the screen first
        // thing in the morning rather than waiting for a patient to appear.
        Assert.Equal(2, board.Doctors.Count);
        Assert.All(board.Doctors, d => Assert.Null(d.NowServing));
        Assert.DoesNotContain(board.Doctors, d => d.DoctorId == _retiredDoctor);
    }

    [Fact]
    public async Task Yesterdays_queue_is_not_todays()
    {
        var yesterday = await _opd.BookVisitAsync(
            await Patient("Aarav Rao"), _doctor, _clock.Now.AddDays(-1), "Fever", 500m);

        Assert.Empty(Panel(await _display.BoardAsync(), _doctor).Next);
        Assert.Equal("Aarav Rao",
            Panel(await _display.BoardAsync(yesterday.ScheduledOn.Date), _doctor).Next.Single().PatientName);
    }

    // ── What the board may never say ──────────────────────────────────────

    [Fact]
    public async Task The_board_sends_nothing_but_tokens_names_and_counts()
    {
        var visit = await Book("Aarav Rao");
        await _opd.SetStatusAsync(visit.Id, VisitStatus.InConsultation);
        await Book("Sita Patel");

        var json = JsonSerializer.Serialize(await _display.BoardAsync(), ApiJson);

        // What it is for.
        Assert.Contains(visit.TokenCode, json);
        Assert.Contains("Aarav Rao", json);
        Assert.Contains("Dr A Kumar", json);

        // What a wall in a public room must never carry. Asserted on the wire
        // format, not the type: a field added to the record later is on that
        // wall whether or not the screen draws it.
        Assert.DoesNotContain(Phone, json);
        Assert.DoesNotContain("1982", json);
        Assert.DoesNotContain(visit.Id.ToString(), json);
        Assert.DoesNotContain(visit.PatientId.ToString(), json);
        Assert.DoesNotContain("500", json);
        foreach (var forbidden in new[] { "phone", "dateOfBirth", "age", "patientId", "visitId", "fee", "address" })
            Assert.DoesNotContain(forbidden, json, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Serialized the way the API serializes, so the test reads what a
    /// television would actually receive (Program.cs — enums as strings).</summary>
    private static readonly JsonSerializerOptions ApiJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    // ── The display key ───────────────────────────────────────────────────

    [Fact]
    public async Task A_key_opens_its_own_clinics_board()
    {
        await Book("Aarav Rao");
        var key = (await Settings(_tenant).SaveWaitingDisplayAsync(enabled: true)).Key;

        var board = await _display.BoardForKeyAsync(key);

        Assert.Equal("Aarav Rao", Panel(board!, _doctor).Next.Single().PatientName);
    }

    [Fact]
    public async Task A_key_never_opens_another_clinics_board()
    {
        await Book("Aarav Rao");
        var mine = (await Settings(_tenant).SaveWaitingDisplayAsync(enabled: true)).Key;

        // The other clinic, in the same database, with its own doctor, its own
        // patient and its own key.
        var theirDoctor = Guid.NewGuid();
        var theirPatient = Guid.NewGuid();
        await using (var db = _testDb.CreateContext(_otherTenant))
        {
            db.Doctors.Add(new Doctor { Id = theirDoctor, Name = "Dr Elsewhere", TokenPrefix = "DRE", ConsultationFee = 300m });
            db.Patients.Add(new Patient { Id = theirPatient, PatientNo = "P00001", Name = "Someone Else", Phone = "9000000000", Age = 30 });
            await db.SaveChangesAsync();
        }
        var theirOpd = new OpdService(_testDb.CreateFactory(_otherTenant), _clock, NullLogger<OpdService>.Instance);
        await theirOpd.BookVisitAsync(theirPatient, theirDoctor, _clock.Now, "Cough", 300m);
        var theirs = (await Settings(_otherTenant).SaveWaitingDisplayAsync(enabled: true)).Key;

        var mineBoard = await _display.BoardForKeyAsync(mine);
        var theirBoard = await _display.BoardForKeyAsync(theirs);

        Assert.DoesNotContain(mineBoard!.Doctors, d => d.DoctorName == "Dr Elsewhere");
        Assert.DoesNotContain(theirBoard!.Doctors, d => d.DoctorName == "Dr A Kumar");
        Assert.Equal("Someone Else", Panel(theirBoard, theirDoctor).Next.Single().PatientName);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("short")]
    [InlineData("a-key-long-enough-to-be-asked-about-but-nobodys")]
    public async Task A_key_nobody_owns_opens_nothing(string? key)
    {
        await Settings(_tenant).SaveWaitingDisplayAsync(enabled: true);
        Assert.Null(await _display.BoardForKeyAsync(key));
    }

    [Fact]
    public async Task A_key_opens_nothing_while_the_display_is_switched_off()
    {
        var key = (await Settings(_tenant).SaveWaitingDisplayAsync(enabled: true)).Key;
        await Settings(_tenant).SaveWaitingDisplayAsync(enabled: false);

        Assert.Null(await _display.BoardForKeyAsync(key));

        // Signing in still works: the switch governs the keyed address, not the
        // screen, so reception's own second tab needs no setting at all.
        Assert.NotNull(await _display.BoardAsync());
    }

    [Fact]
    public async Task Switching_the_display_off_and_on_again_keeps_the_key()
    {
        var first = (await Settings(_tenant).SaveWaitingDisplayAsync(enabled: true)).Key;
        await Settings(_tenant).SaveWaitingDisplayAsync(enabled: false);
        var again = (await Settings(_tenant).SaveWaitingDisplayAsync(enabled: true)).Key;

        // A television somebody set up months ago must not die because the
        // switch was flicked twice.
        Assert.Equal(first, again);
    }

    [Fact]
    public async Task Regenerating_the_key_closes_the_old_address()
    {
        var old = (await Settings(_tenant).SaveWaitingDisplayAsync(enabled: true)).Key;
        var fresh = (await Settings(_tenant).SaveWaitingDisplayAsync(enabled: true, regenerate: true)).Key;

        Assert.NotEqual(old, fresh);
        Assert.Null(await _display.BoardForKeyAsync(old));
        Assert.NotNull(await _display.BoardForKeyAsync(fresh));
    }

    [Fact]
    public async Task A_key_is_long_enough_to_be_worth_having()
    {
        var key = (await Settings(_tenant).SaveWaitingDisplayAsync(enabled: true)).Key;

        // 256 bits, base64url: no padding, and nothing that needs escaping in
        // the address bar of a television.
        Assert.Equal(43, key.Length);
        Assert.DoesNotContain('=', key);
        Assert.DoesNotContain('+', key);
        Assert.DoesNotContain('/', key);
    }

    [Fact]
    public async Task No_key_exists_until_the_display_is_first_switched_on()
        => Assert.Equal("", (await Settings(_tenant).GetWaitingDisplayAsync()).Key);

    private SettingsService Settings(Guid tenant) => new(_testDb.CreateFactory(tenant));

    private sealed class BoardClock(DateTime now) : IClock
    {
        public DateTime Now { get; set; } = now;
    }

    [Fact]
    public async Task The_cache_lets_go_of_a_board_once_it_is_stale()
    {
        // A board was kept per clinic per date asked about, and stayed until the clinic next
        // saved a visit: a slow leak with patient names in it. Now each keep drops the stale ones.
        await using var db = _testDb.CreateContext(_tenant);
        var board = new DisplayBoard("Clinic", DateTime.Today, []);
        var now = DateTime.UtcNow;
        var earlier = now - WaitingBoardCache.Lifetime - TimeSpan.FromSeconds(1);

        for (var day = 1; day <= 5; day++)
            WaitingBoardCache.Keep(db, DateTime.Today.AddDays(-day), board, earlier);
        Assert.Equal(5, WaitingBoardCache.HeldFor(db));      // five boards, all stale by now

        WaitingBoardCache.Keep(db, DateTime.Today, board, now);
        Assert.Equal(1, WaitingBoardCache.HeldFor(db));      // the next keep let all five go
        Assert.Same(board, WaitingBoardCache.Get(db, DateTime.Today));

        WaitingBoardCache.Forget(db);
        Assert.Equal(0, WaitingBoardCache.HeldFor(db));
    }
}
