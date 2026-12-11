using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;

namespace SivayaanHMS.Data;

/// <summary>
/// The built-in specialities for a clinic. Idempotent like every seeder here:
/// a code already present is left as it is, so a clinic that renamed one keeps
/// its name, and a name the clinic already has (say its own "Psychiatry") is not
/// added twice. What is added goes after everything the clinic has, so its own
/// order is kept. Runs at signup; clinics that existed before got theirs from
/// the DoctorSpecialities and MoreSpecialities migrations.
/// </summary>
public static class SpecialitySeeder
{
    public static async Task SeedAsync(AppDbContext db, CancellationToken ct = default)
    {
        var present = await db.DoctorSpecialities.IgnoreQueryFilters()
            .Where(s => s.TenantId == db.TenantId)
            .Select(s => new { s.Code, s.Name, s.SortOrder }).ToListAsync(ct);
        var codes = present.Select(p => p.Code).ToHashSet();
        var names = present.Select(p => p.Name.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var order = present.Count == 0 ? 0 : present.Max(p => p.SortOrder);
        foreach (var (code, name) in SpecialityCodes.BuiltIn)
        {
            if (codes.Contains(code) || names.Contains(name)) continue;
            order += 10;
            db.DoctorSpecialities.Add(new DoctorSpeciality { Code = code, Name = name, IsSystem = true, SortOrder = order });
        }
        await db.SaveChangesAsync(ct);
    }
}
