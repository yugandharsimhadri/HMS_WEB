using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;

namespace SivayaanHMS.Data.Enterprise;

/// <summary>Limits on a festive theme, shared by the table and the editor.</summary>
public static class FestiveThemeRules
{
    public const int GreetingMax = 80;

    /// <summary>A festive theme decorates for a season, not for good.</summary>
    public const int MaxDays = 31;
}

/// <summary>
/// The theme a clinic shows today, or none: <see cref="Kind"/> null. Always an object, never null,
/// so a screen can tell "no theme today" from "could not be read". <see cref="Greeting"/> may
/// hold "{clinic}", which the screen fills with the clinic's name.
/// </summary>
public sealed record FestiveToday(FestiveKind? Kind, string? Greeting, string? GreetingLocal)
{
    public static readonly FestiveToday None = new(null, null, null);
}

/// <summary>A festive theme as support's console shows and edits it.</summary>
public sealed record FestiveThemeView(
    FestiveKind Kind, bool IsOn, DateTime StartsOn, DateTime EndsOn, string Greeting, string? GreetingLocal,
    bool EveryClinic, IReadOnlyList<Guid> ClinicIds, DateTime? UpdatedAt, string? UpdatedBy);

/// <summary>What support may change on a festive theme.</summary>
public sealed record FestiveThemeEdit(
    bool IsOn, DateTime StartsOn, DateTime EndsOn, string? Greeting, string? GreetingLocal,
    bool EveryClinic, List<Guid>? ClinicIds);

/// <summary>
/// Which festive theme is showing, for a clinic, its waiting-room board, or the sign-in page.
///
/// The themes are two platform rows that change a few times a year, read on every sign-in and
/// every board rebuild, so they are kept for 30 seconds per database and dropped at once when
/// support saves one on this server. Filtering two rows in memory is the point of keeping them.
/// </summary>
public sealed class FestiveCalendar(DbContextOptions<AppDbContext> options, IClock clock)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(30);

    private static readonly ConcurrentDictionary<string, (DateTime Until, FestiveTheme[] Rows)> Cache = new();

    /// <summary>The theme <paramref name="tenantId"/> shows today. <paramref name="clinicAllows"/> is the
    /// clinic's own "Festive decorations" setting: off, nothing shows whatever support scheduled.</summary>
    public async Task<FestiveToday> TodayAsync(Guid tenantId, bool clinicAllows, CancellationToken ct = default)
    {
        if (!clinicAllows) return FestiveToday.None;
        return Pick(await RowsAsync(ct), clock.Now.Date, t => t.EveryClinic || t.ClinicIds.Contains(tenantId));
    }

    /// <summary>The theme the sign-in page shows: only one meant for every clinic, as nobody has said
    /// which clinic they belong to yet.</summary>
    public async Task<FestiveToday> TodayForEveryClinicAsync(CancellationToken ct = default)
        => Pick(await RowsAsync(ct), clock.Now.Date, t => t.EveryClinic);

    internal async Task<FestiveTheme[]> RowsAsync(CancellationToken ct)
    {
        await using var db = new AppDbContext(options);
        var key = db.Database.GetDbConnection().Database;
        if (Cache.TryGetValue(key, out var hit) && hit.Until > DateTime.UtcNow) return hit.Rows;

        var rows = await db.FestiveThemes.AsNoTracking().ToArrayAsync(ct);
        Cache[key] = (DateTime.UtcNow + Lifetime, rows);
        return rows;
    }

    internal static void Forget(AppDbContext db) => Cache.TryRemove(db.Database.GetDbConnection().Database, out _);

    private static FestiveToday Pick(IEnumerable<FestiveTheme> rows, DateTime today, Func<FestiveTheme, bool> shownTo)
    {
        var row = rows
            .Where(t => t.IsOn && t.StartsOn.Date <= today && t.EndsOn.Date >= today && shownTo(t))
            .OrderBy(t => t.StartsOn)
            .FirstOrDefault();
        return row is null ? FestiveToday.None : new FestiveToday(row.Kind, row.Greeting, row.GreetingLocal);
    }
}

/// <summary>
/// Platform support's side of the festive themes: read both, and change one. A theme is a
/// decoration - colours, a garland, a scene in spare space - so the rules are about dates and
/// who sees it, never about clinic data.
/// </summary>
public sealed class FestiveThemeService(DbContextOptions<AppDbContext> options, IClock clock, EnterpriseHealthService health)
{
    public async Task<IReadOnlyList<FestiveThemeView>> GetAsync(CancellationToken ct = default)
    {
        await using var db = new AppDbContext(options);
        var rows = await db.FestiveThemes.AsNoTracking().OrderBy(t => t.StartsOn).ToListAsync(ct);
        return rows.Select(View).ToList();
    }

    public async Task<FestiveThemeView> SaveAsync(FestiveKind kind, FestiveThemeEdit edit, string? by, CancellationToken ct = default)
    {
        if (!Enum.IsDefined(kind)) throw new InvalidOperationException("Choose Christmas or Sankranthi.");

        var greeting = (edit.Greeting ?? "").Trim();
        var local = string.IsNullOrWhiteSpace(edit.GreetingLocal) ? null : edit.GreetingLocal.Trim();
        var from = edit.StartsOn.Date;
        var to = edit.EndsOn.Date;
        var clinics = (edit.ClinicIds ?? []).Where(id => id != Guid.Empty).Distinct().ToArray();

        if (greeting.Length == 0) throw new InvalidOperationException("Write the greeting the clinics will see.");
        if (greeting.Length > FestiveThemeRules.GreetingMax || local?.Length > FestiveThemeRules.GreetingMax)
            throw new InvalidOperationException($"Keep the greeting to {FestiveThemeRules.GreetingMax} characters, so it fits beside the search box.");
        if (from == default || to == default) throw new InvalidOperationException("Give the first and the last day it shows.");
        if (to < from) throw new InvalidOperationException("The last day can't be before the first.");
        if ((to - from).Days + 1 > FestiveThemeRules.MaxDays)
            throw new InvalidOperationException($"A festive theme can show for {FestiveThemeRules.MaxDays} days at most.");
        if (!edit.EveryClinic && clinics.Length == 0)
            throw new InvalidOperationException("Choose at least one clinic, or show it to every clinic.");
        if (!edit.EveryClinic && await health.CountClinicsAsync(clinics, ct) != clinics.Length)
            throw new InvalidOperationException("One of the chosen clinics is no longer registered. Choose again.");

        await using var db = new AppDbContext(options);
        var row = await db.FestiveThemes.FirstOrDefaultAsync(t => t.Kind == kind, ct);
        if (row is null)
        {
            row = new FestiveTheme { Kind = kind };
            db.FestiveThemes.Add(row);
        }

        if (edit.IsOn)
        {
            var clash = await db.FestiveThemes.AsNoTracking()
                .Where(t => t.Kind != kind && t.IsOn && t.StartsOn <= to && t.EndsOn >= from)
                .FirstOrDefaultAsync(ct);
            if (clash is not null)
                throw new InvalidOperationException(
                    $"{clash.Kind} is on from {clash.StartsOn:d MMM} to {clash.EndsOn:d MMM yyyy}, which overlaps. Change the dates so only one theme shows on a day.");
        }

        row.IsOn = edit.IsOn;
        row.StartsOn = from;
        row.EndsOn = to;
        row.Greeting = greeting;
        row.GreetingLocal = local;
        row.EveryClinic = edit.EveryClinic;
        row.ClinicIds = edit.EveryClinic ? [] : clinics;
        row.UpdatedAt = clock.Now;
        row.UpdatedBy = by;
        await db.SaveChangesAsync(ct);
        FestiveCalendar.Forget(db);

        return View(row);
    }

    private static FestiveThemeView View(FestiveTheme t) => new(
        t.Kind, t.IsOn, t.StartsOn, t.EndsOn, t.Greeting, t.GreetingLocal, t.EveryClinic, t.ClinicIds, t.UpdatedAt, t.UpdatedBy);
}
