using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;
using SivayaanHMS.Data.Enterprise;

namespace SivayaanHMS.Data;

/// <summary>One token as a waiting room may see it: the number called, and whose it is.</summary>
public sealed record DisplayToken(string TokenCode, string PatientName);

/// <summary>One doctor's column on the board.</summary>
/// <param name="NowServing">The token in consultation, or null when the doctor is between
/// patients. Never the last completed one — a board that keeps showing a finished token
/// tells the room the queue has stopped moving.</param>
/// <param name="Next">The next few still to be called, in the queue's own order.</param>
/// <param name="Waiting">How many are still to be called in total, not just the few listed.</param>
public sealed record DisplayDoctor(
    Guid DoctorId, string DoctorName, DisplayToken? NowServing,
    IReadOnlyList<DisplayToken> Next, int Waiting);

/// <summary>Everything the waiting-room screen shows, and nothing else.</summary>
/// <param name="Festive">The festive theme the clinic shows today - a kind and a greeting, nothing
/// about anyone. Null only on a board built by a caller that does not ask.</param>
public sealed record DisplayBoard(string ClinicName, DateTime AsOf, IReadOnlyList<DisplayDoctor> Doctors, FestiveToday? Festive = null);

/// <summary>
/// The OPD queue as the waiting room may see it.
///
/// This is the one place in the application that answers an **anonymous**
/// request with a clinic's own data, so what it may send is a rule rather
/// than a style: the token code, the patient's name, the doctor's name, and
/// counts. No phone, no date of birth, no age, no fee, no identifier of any
/// kind — not hidden by the screen, absent from the response. Anything added
/// to <see cref="DisplayBoard"/> is on a television in a public room, so the
/// test that asserts this reads the serialized JSON, not the C# type.
///
/// Two ways in, both ending here:
///
///   * signed in — the reception PC's second tab, on the ambient tenant;
///   * a display key — a television with no session at all, which resolves
///     its clinic the way <see cref="PasswordResetFlow"/> resolves one from
///     a token it was handed: find the row across tenants, then do all the
///     real work through a context pinned to that tenant, so the global
///     query filter is still what keeps clinics apart.
/// </summary>
public sealed class WaitingDisplayService(
    IDbContextFactory<AppDbContext> factory,
    DbContextOptions<AppDbContext> dbOptions,
    IClock clock)
{
    /// <summary>How many of the waiting are named. The sixth person's wait is not
    /// shortened by their name being on a wall, and a long list stops being readable
    /// from across a room.</summary>
    public const int NextShown = 5;

    /// <summary>The board for the clinic this request is already signed in to.</summary>
    /// <param name="date">Today unless a test says otherwise.</param>
    public Task<DisplayBoard> BoardAsync(DateTime? date = null) => BuildAsync(factory, date ?? clock.Now.Date);

    /// <summary>
    /// The board for whichever clinic owns this display key, or null when no clinic
    /// does — an unknown key, a key whose clinic has since turned the display off,
    /// and a key that has been regenerated are all the same answer, so the address
    /// tells a stranger nothing it would not tell the waiting room anyway.
    /// </summary>
    public async Task<DisplayBoard?> BoardForKeyAsync(string? key, DateTime? date = null)
    {
        if (await TenantForKeyAsync(key) is not { } tenantId) return null;

        var pinned = new TenantScopedDbContextFactory(dbOptions, tenantId);
        var display = await new SettingsService(pinned).GetWaitingDisplayAsync();
        if (!display.Enabled) return null;

        return await BuildAsync(pinned, date ?? clock.Now.Date);
    }

    /// <summary>
    /// Which clinic a display key belongs to. The only cross-tenant read here, and
    /// the reason it is allowed: the key is what names the clinic, exactly as a
    /// username does at sign-in. Everything after this runs inside that one tenant.
    /// </summary>
    private async Task<Guid?> TenantForKeyAsync(string? key)
    {
        // A short or empty key is refused before the database is touched: these
        // are 43 characters of randomness, so anything shorter is a typo or a
        // probe, and neither deserves a query.
        if (string.IsNullOrWhiteSpace(key) || key.Length < 32) return null;

        await using var db = new AppDbContext(dbOptions);
        var row = await db.Settings.AsNoTracking().IgnoreQueryFilters()
            .Where(s => s.Key == SettingsService.KeyWaitingDisplayKey && s.Value == key && !s.IsDeleted)
            .Select(s => new { s.TenantId })
            .FirstOrDefaultAsync();

        return row?.TenantId;
    }

    private async Task<DisplayBoard> BuildAsync(IDbContextFactory<AppDbContext> source, DateTime date)
    {
        await using var db = await source.CreateDbContextAsync();

        if (WaitingBoardCache.Get(db, date) is { } cached) return cached;

        var from = date.Date;
        var to = from.AddDays(1);

        // Projected, never Included: this reads four columns of each row, so a
        // phone number or a date of birth is not merely unused here, it is never
        // fetched. Completed and cancelled tokens are left in the database.
        var rows = await db.Visits.AsNoTracking()
            .Where(v => !v.IsDeleted && v.ScheduledOn >= from && v.ScheduledOn < to
                        && (v.Status == VisitStatus.Booked
                            || v.Status == VisitStatus.Waiting
                            || v.Status == VisitStatus.InConsultation))
            // The queue's own order, so the board calls them in the order the desk does.
            .OrderBy(v => v.CreatedAt).ThenBy(v => v.TokenNo)
            .Select(v => new BoardRow(v.DoctorId, v.TokenCode, v.Patient.Name, v.Status))
            .ToListAsync();

        // Every active doctor, not only those with somebody waiting: the operator
        // picks a doctor on the screen itself, and a picker that is empty until the
        // first patient of the day arrives is a picker nobody can set up with.
        var doctors = await db.Doctors.AsNoTracking()
            .Where(d => d.IsActive && !d.IsDeleted)
            .OrderBy(d => d.Name)
            .Select(d => new { d.Id, d.Name })
            .ToListAsync();

        var byDoctor = rows.GroupBy(r => r.DoctorId).ToDictionary(g => g.Key, g => g.ToList());

        var panels = doctors.Select(d =>
        {
            var mine = byDoctor.GetValueOrDefault(d.Id) ?? [];

            // At most one: the server refuses a second patient in consultation
            // with the same doctor, which is what makes "now serving" exact.
            var serving = mine.FirstOrDefault(r => r.Status == VisitStatus.InConsultation);
            var queue = mine.Where(r => r.Status != VisitStatus.InConsultation).ToList();

            return new DisplayDoctor(
                d.Id, d.Name,
                serving is null ? null : new DisplayToken(serving.TokenCode, serving.PatientName),
                queue.Take(NextShown).Select(r => new DisplayToken(r.TokenCode, r.PatientName)).ToList(),
                queue.Count);
        }).ToList();

        var settings = new SettingsService(source);
        var festive = await new FestiveCalendar(dbOptions, clock)
            .TodayAsync(db.TenantId, (await settings.GetGeneralAsync()).FestiveDecorations);
        var board = new DisplayBoard(
            (await settings.GetClinicAsync()).Name,
            clock.Now,
            panels,
            festive);

        WaitingBoardCache.Keep(db, date, board);
        return board;
    }

    /// <summary>What one visit contributes, before it is grouped by doctor.</summary>
    private sealed record BoardRow(Guid DoctorId, string TokenCode, string PatientName, VisitStatus Status);
}

/// <summary>
/// A built board, kept for <see cref="Lifetime"/>. The screen asks every five
/// seconds, a clinic may have more than one television, and one of the two ways
/// in needs no sign-in — so without this an address anyone can type costs a pair
/// of queries per ask.
///
/// Dropped the moment the clinic's own queue changes, exactly as
/// <see cref="SettingsCache"/> is dropped on a settings save (AppDbContext does
/// both). So the lifetime below is only what bounds a run of identical asks; a
/// token called at the desk is on the television at its very next poll, not two
/// seconds after it.
/// </summary>
public static class WaitingBoardCache
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(2);

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (DateTime Until, DisplayBoard Board)> Entries = new();

    // Keyed by database as well as clinic, so two databases on one server (the
    // tests) never share an entry.
    private static string Key(AppDbContext db) => $"{db.Database.GetDbConnection().Database}/{db.TenantId}";

    public static DisplayBoard? Get(AppDbContext db, DateTime date)
        => Entries.TryGetValue($"{Key(db)}/{date:yyyy-MM-dd}", out var hit) && hit.Until > DateTime.UtcNow
            ? hit.Board
            : null;

    public static void Keep(AppDbContext db, DateTime date, DisplayBoard board)
        => Keep(db, date, board, DateTime.UtcNow);

    /// <summary>
    /// Keeps a freshly built board, and drops every board that has outlived <see cref="Lifetime"/>.
    /// Without the second half an entry stayed until its clinic next saved a visit - and one is
    /// made for every date the board is asked about - so the cache grew by a board per clinic per
    /// day for as long as the API ran, patient names and all. Now it holds only boards built in the
    /// last two seconds. A miss is the only caller, at most once per clinic per date per
    /// <see cref="Lifetime"/>, and the walk is over at most that many entries.
    /// </summary>
    /// <param name="utcNow">Now, in UTC; a parameter so a test can make an entry stale.</param>
    public static void Keep(AppDbContext db, DateTime date, DisplayBoard board, DateTime utcNow)
    {
        Entries[$"{Key(db)}/{date:yyyy-MM-dd}"] = (utcNow + Lifetime, board);

        foreach (var entry in Entries)
            if (entry.Value.Until <= utcNow)
                Entries.TryRemove(entry);   // that exact entry only: one kept again meanwhile stays
    }

    /// <summary>How many boards are held for the clinic, stale or not - for the tests.</summary>
    public static int HeldFor(AppDbContext db)
    {
        var prefix = Key(db) + "/";
        return Entries.Keys.Count(key => key.StartsWith(prefix, StringComparison.Ordinal));
    }

    /// <summary>Called by AppDbContext after it saves anything the board is built from.
    /// Every day of this clinic goes, not only today's: the saved row's own date is not
    /// worth digging out of the change tracker to save one rebuild.</summary>
    public static void Forget(AppDbContext db)
    {
        var prefix = Key(db) + "/";
        foreach (var key in Entries.Keys)
            if (key.StartsWith(prefix, StringComparison.Ordinal))
                Entries.TryRemove(key, out _);
    }
}
