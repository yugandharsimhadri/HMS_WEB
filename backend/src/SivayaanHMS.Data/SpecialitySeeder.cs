using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;

namespace SivayaanHMS.Data;

/// <summary>
/// The built-in specialities for a clinic. Idempotent like every seeder here:
/// a code already present is left as it is, so a clinic that renamed one keeps
/// its name. Runs at signup; clinics that existed before the master got theirs
/// from the migration that added it.
/// </summary>
public static class SpecialitySeeder
{
    public static async Task SeedAsync(AppDbContext db, CancellationToken ct = default)
    {
        var present = await db.DoctorSpecialities.IgnoreQueryFilters()
            .Where(s => s.TenantId == db.TenantId)
            .Select(s => s.Code).ToListAsync(ct);

        var order = 0;
        foreach (var (code, name) in SpecialityCodes.BuiltIn)
        {
            order += 10;
            if (present.Contains(code)) continue;
            db.DoctorSpecialities.Add(new DoctorSpeciality { Code = code, Name = name, IsSystem = true, SortOrder = order });
        }
        await db.SaveChangesAsync(ct);
    }
}
