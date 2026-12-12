using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;

namespace SivayaanHMS.Data;

/// <summary>
/// The platform's maintenance of the shared masters - the lists kept once for every clinic
/// (<see cref="ISharedMaster"/>). Every context it opens is the platform's own
/// (<see cref="PlatformTenantContext"/>): it reads and writes the shared rows only, never a
/// clinic's. Callers must already be the platform admin (the API's PlatformAdmin policy);
/// kept in the Data layer so a separate admin portal can use it unchanged.
/// See docs/SHARED_MASTERS.md.
/// </summary>
public class SharedMasterService(DbContextOptions<AppDbContext> options, IClock clock)
{
    private AppDbContext Db() => new(options, currentTenant: new PlatformTenantContext(), clock: clock);

    // ── Supplier import formats ──────────────────────────────────────────

    public async Task<List<ImportProfile>> GetImportProfilesAsync()
    {
        await using var db = Db();
        return await db.ImportProfiles.AsNoTracking().OrderBy(p => p.Name).ToListAsync();
    }

    /// <summary>Adds (<paramref name="input"/>.Id empty) or changes a shared profile.</summary>
    public async Task<ImportProfile> SaveImportProfileAsync(ImportProfile input)
    {
        var name = input.Name.Trim();
        if (name.Length == 0) throw new InvalidOperationException("Give the format a name.");
        if (input.ParseColumnMap().Count == 0)
            throw new InvalidOperationException("The column map is empty - one line per field, like BillNo=FeedNo.");
        foreach (var line in input.ColumnMap.Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries))
            if (!line.Contains('='))
                throw new InvalidOperationException($"\"{line.Trim()}\" in the column map needs an = (field=column).");
        if (string.IsNullOrWhiteSpace(input.DateFormats)) throw new InvalidOperationException("Give at least one bill-date format.");
        if (string.IsNullOrWhiteSpace(input.ExpiryFormats)) throw new InvalidOperationException("Give at least one expiry format.");
        if (input.DefaultGstRate is < 0 or > 28) throw new InvalidOperationException("The default GST rate is between 0 and 28.");

        await using var db = Db();
        if (await db.ImportProfiles.AnyAsync(p => p.Name == name && p.Id != input.Id))
            throw new InvalidOperationException($"There is already a format called \"{name}\".");

        var profile = input.Id == Guid.Empty ? null : await db.ImportProfiles.FirstOrDefaultAsync(p => p.Id == input.Id);
        if (profile is null)
        {
            profile = new ImportProfile();
            if (input.Id != Guid.Empty) profile.Id = input.Id;
            db.ImportProfiles.Add(profile);
        }

        profile.Name = name;
        profile.Description = string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim();
        profile.ColumnMap = input.ColumnMap.Trim();
        profile.DateFormats = input.DateFormats.Trim();
        profile.ExpiryFormats = input.ExpiryFormats.Trim();
        profile.DefaultGstRate = input.DefaultGstRate;
        profile.IsActive = input.IsActive;

        await db.SaveChangesAsync();
        return profile;
    }
}
