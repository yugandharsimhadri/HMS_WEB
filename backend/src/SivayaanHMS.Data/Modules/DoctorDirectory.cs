using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;

namespace SivayaanHMS.Data;

/// <summary>How any other module reads the doctor list. See <see cref="PatientDirectory"/> for
/// why these take the caller's context.</summary>
public static class DoctorDirectory
{
    /// <summary>The doctor, read-only, or null when there is none in this clinic.</summary>
    public static Task<Doctor?> FindDoctorAsync(this AppDbContext db, Guid id)
        => db.Doctors.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id);

    /// <summary>Just the name, for a line that only prints it. Null for no doctor.</summary>
    public static async Task<string?> DoctorNameAsync(this AppDbContext db, Guid? id)
        => id is { } d ? await db.Doctors.AsNoTracking().Where(x => x.Id == d).Select(x => x.Name).FirstOrDefaultAsync() : null;

    public static Task<bool> DoctorExistsAsync(this AppDbContext db, Guid id)
        => db.Doctors.AsNoTracking().AnyAsync(d => d.Id == id);
}
