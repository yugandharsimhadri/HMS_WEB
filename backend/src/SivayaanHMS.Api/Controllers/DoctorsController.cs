using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Api.Controllers;

/// <summary>What the Doctors screen may set. A DTO rather than the entity,
/// for the same reason as <see cref="SavePatientRequest"/> — binding the
/// entity would let a client write TenantId and the audit columns.
///
/// <paramref name="Qualification"/> and <paramref name="OpdValidDays"/> are
/// "leave alone when absent", not "reset when absent": a browser tab still
/// running last week's screen does not know about them, and saving an
/// unrelated edit from it must not silently blank a doctor's degrees or switch
/// off the free-review window a clinic is relying on. Send an empty
/// qualification to clear it, and 0 to turn the window off.
///
/// The specialities are <paramref name="SpecialityIds"/>, from the speciality
/// master - never free text - one or more. <paramref name="SpecialityId"/> is a
/// single one, as a screen that offers only one sends it. <paramref name="Speciality"/>
/// is the old text field, accepted from an older screen and ignored. Sent with
/// neither, a new doctor gets General Physician and an existing one keeps theirs.</summary>
public record SaveDoctorRequest(
    Guid? Id, string Name, string? Speciality, string? RegistrationNo,
    decimal ConsultationFee, bool IsActive,
    string? Qualification = null, int? OpdValidDays = null, Guid? SpecialityId = null,
    List<Guid>? SpecialityIds = null, string? TokenPrefix = null);

/// <summary>Adds a speciality (no id) or renames / (de)activates one.</summary>
public record SaveSpecialityRequest(Guid? Id, string Name, bool Active = true);

[ApiController]
[Authorize]
[Route("api/doctors")]
public class DoctorsController(OpdService opd, IDbContextFactory<AppDbContext> factory) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<Doctor>>> List([FromQuery] bool includeInactive = false)
        => Ok(await opd.GetDoctorsAsync(includeInactive));

    [HttpPost]
    public async Task<ActionResult<Doctor>> Save(SaveDoctorRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return BadRequest("The doctor's name is required.");

        await using var db = await factory.CreateDbContextAsync();

        var doctor = request.Id is { } id ? await db.Doctors.FirstOrDefaultAsync(d => d.Id == id) : null;
        var isNew = doctor is null;
        doctor ??= new Doctor();

        doctor.Name = request.Name.Trim();

        // The specialities: the list sent; or the one an older screen sends; or,
        // with neither, what the doctor already has (a new doctor: General Physician).
        var current = isNew ? [] : await db.DoctorSpecialityAssignments
            .Where(a => a.DoctorId == doctor.Id).Select(a => a.SpecialityId).ToListAsync();
        List<Guid> wanted = request.SpecialityIds is { } ids ? ids.Distinct().ToList()
            : request.SpecialityId is { } one ? [one]
            : current.Count > 0 ? current
            : doctor.SpecialityId is { } legacy ? [legacy]
            : await DefaultSpecialityAsync(db) is { } general ? [general.Id] : [];
        if (wanted.Count == 0) return BadRequest("Choose at least one speciality.");

        var chosen = await db.DoctorSpecialities.Where(s => wanted.Contains(s.Id))
            .OrderBy(s => s.SortOrder).ThenBy(s => s.Name).ToListAsync();
        if (chosen.Count != wanted.Count) return BadRequest("Choose the doctor's specialities from the list.");
        // A switched-off speciality is not given out; a doctor who has one keeps it.
        if (chosen.FirstOrDefault(s => !s.Active && !current.Contains(s.Id) && s.Id != doctor.SpecialityId) is { } off)
            return BadRequest($"{off.Name} is switched off in the speciality list.");

        doctor.SpecialityId = chosen[0].Id;
        doctor.Speciality = string.Join(", ", chosen.Select(s => s.Name));
        doctor.SpecialityIds = chosen.Select(s => s.Id).ToList();
        db.DoctorSpecialityAssignments.RemoveRange(
            await db.DoctorSpecialityAssignments.Where(a => a.DoctorId == doctor.Id && !wanted.Contains(a.SpecialityId)).ToListAsync());
        foreach (var add in wanted.Where(id => !current.Contains(id)))
            db.DoctorSpecialityAssignments.Add(new DoctorSpecialityAssignment { DoctorId = doctor.Id, SpecialityId = add });
        doctor.RegistrationNo = NullIfBlank(request.RegistrationNo);
        doctor.ConsultationFee = request.ConsultationFee;
        if (request.Qualification is not null) doctor.Qualification = NullIfBlank(request.Qualification);

        // A negative window is a typo, not a policy, and it would make every
        // visit look like it was already covered.
        if (request.OpdValidDays is { } validDays) doctor.OpdValidDays = Math.Max(0, validDays);
        doctor.IsActive = request.IsActive;

        // The token prefix: as typed (cleaned up), or made from the name when left empty.
        // Typed, it must be the doctor's own; made up, it steps aside (DRAK2) for one taken.
        var taken = await db.Doctors.Where(d => d.Id != doctor.Id && d.TokenPrefix != null)
            .Select(d => new { d.TokenPrefix, d.Name }).ToListAsync();
        if (TokenCodes.Normalise(request.TokenPrefix) is { } typed)
        {
            if (taken.FirstOrDefault(t => string.Equals(t.TokenPrefix, typed, StringComparison.OrdinalIgnoreCase)) is { } clash)
                return BadRequest($"{typed} is already {clash.Name}'s token prefix - choose another.");
            doctor.TokenPrefix = typed;
        }
        else if (request.TokenPrefix is not null || string.IsNullOrWhiteSpace(doctor.TokenPrefix))
            doctor.TokenPrefix = TokenCodes.MakeUnique(TokenCodes.DerivePrefix(doctor.Name), taken.Select(t => t.TokenPrefix!).ToList());

        if (isNew) db.Doctors.Add(doctor);

        await db.SaveChangesAsync();
        return Ok(doctor);
    }

    // ── Speciality master ──────────────────────────────────────────────────

    /// <summary>The clinic's specialities in display order; inactive ones only when asked (the master screen).</summary>
    [HttpGet("specialities")]
    public async Task<ActionResult<List<DoctorSpeciality>>> Specialities([FromQuery] bool includeInactive = false)
    {
        await using var db = await factory.CreateDbContextAsync();
        // A clinic with none (signed up between the master arriving and its own
        // seeding) gets the built-in list on first look.
        if (!await db.DoctorSpecialities.AnyAsync()) await SpecialitySeeder.SeedAsync(db);
        var query = db.DoctorSpecialities.AsNoTracking();
        if (!includeInactive) query = query.Where(s => s.Active);
        return Ok(await query.OrderBy(s => s.SortOrder).ThenBy(s => s.Name).ToListAsync());
    }

    /// <summary>
    /// Adds a speciality of the clinic's own, or renames / switches one off.
    /// A built-in speciality keeps its code whatever it is renamed to. Renaming
    /// updates the name on every doctor who has it. General Physician, the
    /// default, cannot be switched off.
    /// </summary>
    [HttpPost("specialities")]
    public async Task<ActionResult<DoctorSpeciality>> SaveSpeciality(SaveSpecialityRequest request)
    {
        var name = (request.Name ?? "").Trim();
        if (name.Length == 0) return BadRequest("The speciality's name is required.");
        if (name.Length > 100) return BadRequest("Keep the name to 100 characters.");

        await using var db = await factory.CreateDbContextAsync();
        if (await db.DoctorSpecialities.AnyAsync(s => s.Id != request.Id && s.Name.ToLower() == name.ToLower()))
            return BadRequest($"There is already a speciality called {name}.");

        var speciality = request.Id is { } id ? await db.DoctorSpecialities.FirstOrDefaultAsync(s => s.Id == id) : null;
        if (request.Id is not null && speciality is null) return NotFound();
        var renamed = false;

        if (speciality is null)
        {
            var code = "custom-" + new string(name.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');
            while (await db.DoctorSpecialities.IgnoreQueryFilters().AnyAsync(s => s.TenantId == db.TenantId && s.Code == code))
                code += "-" + Guid.NewGuid().ToString("N")[..4];
            speciality = new DoctorSpeciality
            {
                Code = code,
                Name = name,
                SortOrder = (await db.DoctorSpecialities.MaxAsync(s => (int?)s.SortOrder) ?? 0) + 10,
            };
            db.DoctorSpecialities.Add(speciality);
        }
        else if (speciality.Name != name)
        {
            speciality.Name = name;
            renamed = true;
        }

        if (!request.Active && speciality.Code == SpecialityCodes.Default)
            return BadRequest($"{speciality.Name} is the default speciality and stays on.");
        speciality.Active = request.Active;

        await db.SaveChangesAsync();
        if (renamed) await RefreshDoctorNamesAsync(db, speciality.Id);
        return Ok(speciality);
    }

    /// <summary>Rebuilds the printed speciality names of every doctor who has this speciality.</summary>
    private static async Task RefreshDoctorNamesAsync(AppDbContext db, Guid specialityId)
    {
        var doctorIds = await db.DoctorSpecialityAssignments.Where(a => a.SpecialityId == specialityId)
            .Select(a => a.DoctorId).ToListAsync();
        var links = await db.DoctorSpecialityAssignments.Where(a => doctorIds.Contains(a.DoctorId))
            .Join(db.DoctorSpecialities, a => a.SpecialityId, s => s.Id, (a, s) => new { a.DoctorId, s.Name, s.SortOrder })
            .ToListAsync();
        foreach (var doctor in await db.Doctors.Where(d => doctorIds.Contains(d.Id)).ToListAsync())
            doctor.Speciality = string.Join(", ", links.Where(l => l.DoctorId == doctor.Id)
                .OrderBy(l => l.SortOrder).ThenBy(l => l.Name).Select(l => l.Name));
        await db.SaveChangesAsync();
    }

    private static async Task<DoctorSpeciality?> DefaultSpecialityAsync(AppDbContext db)
    {
        var general = await db.DoctorSpecialities.FirstOrDefaultAsync(s => s.Code == SpecialityCodes.Default);
        if (general is not null) return general;
        await SpecialitySeeder.SeedAsync(db);
        return await db.DoctorSpecialities.FirstOrDefaultAsync(s => s.Code == SpecialityCodes.Default);
    }

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
