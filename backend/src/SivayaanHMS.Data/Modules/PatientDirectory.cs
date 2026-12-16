using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;

namespace SivayaanHMS.Data;

/// <summary>What a patient search box needs to show a row and choose it - and nothing more:
/// no address, date of birth or allergies.</summary>
public sealed record PatientLookup(Guid Id, string PatientNo, string Name, string AgeText, Gender Gender, string Phone)
{
    public static PatientLookup From(Patient p) => new(p.Id, p.PatientNo, p.Name, p.AgeText, p.Gender, p.Phone);
}

/// <summary>
/// How any other module reads the patient register.
///
/// Every module needs "this patient, by id", and each used to carry its own copy of the query.
/// They take the caller's context on purpose: most are asked in the middle of a save, and must
/// see - and be rolled back with - that same transaction.
/// Writing to the register stays with the register (PatientsController, OpdService).
/// </summary>
public static class PatientDirectory
{
    /// <summary>The patient, read-only, or null when there is none in this clinic.</summary>
    public static Task<Patient?> FindPatientAsync(this AppDbContext db, Guid id)
        => db.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);

    public static Task<bool> PatientExistsAsync(this AppDbContext db, Guid id)
        => db.Patients.AsNoTracking().AnyAsync(p => p.Id == id);
}
