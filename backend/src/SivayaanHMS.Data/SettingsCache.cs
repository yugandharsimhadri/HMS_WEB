using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;

namespace SivayaanHMS.Data;

/// <summary>
/// A clinic's settings rows, kept for <see cref="Lifetime"/>. Nearly every screen asks
/// for the clinic's settings (modules switched on, branding, concession limits) and they
/// change a few times a year, so reading the table on every request was wasted work at
/// fifty clinics (load review, 2026-12-11).
///
/// Only the raw key/value rows are kept; every caller still builds its own settings
/// object from them. A save of any setting through <see cref="AppDbContext"/> drops the
/// clinic's entry at once; another API server (if there ever are several) sees a change
/// within <see cref="Lifetime"/>. Keyed by database and clinic, so two databases on one
/// server (the tests) never share an entry.
/// </summary>
public static class SettingsCache
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(30);

    private static readonly ConcurrentDictionary<string, (DateTime Until, IReadOnlyDictionary<string, string> Rows)> Entries = new();

    private static string Key(AppDbContext db) => $"{db.Database.GetDbConnection().Database}/{db.TenantId}";

    /// <summary>The clinic's settings as key → value, from the cache or the database.</summary>
    public static async Task<Dictionary<string, string>> MapAsync(AppDbContext db)
    {
        var key = Key(db);
        if (Entries.TryGetValue(key, out var hit) && hit.Until > DateTime.UtcNow)
            return new Dictionary<string, string>(hit.Rows);

        var rows = await db.Settings.AsNoTracking().ToDictionaryAsync(s => s.Key, s => s.Value);
        Entries[key] = (DateTime.UtcNow + Lifetime, rows);
        return new Dictionary<string, string>(rows);
    }

    /// <summary>Called by AppDbContext after it saves a change to any setting of the clinic.</summary>
    public static void Forget(AppDbContext db) => Entries.TryRemove(Key(db), out _);
}
