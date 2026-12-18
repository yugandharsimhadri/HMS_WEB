using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Api.Auth;
using SivayaanHMS.Core;
using SivayaanHMS.Data;
using static SivayaanHMS.Core.TextRules;

namespace SivayaanHMS.Api.Controllers;

/// <summary>
/// What the register screen may actually set on a patient.
///
/// Deliberately not the <see cref="Patient"/> entity itself. Binding an EF
/// entity straight from a request body hands the client every column on it —
/// including TenantId, IsDeleted and the audit stamps — so a caller could
/// post a patient into another clinic's register or resurrect a deleted one.
/// A DTO of exactly the editable fields makes that impossible by
/// construction rather than by remembering to check.
/// </summary>
public record SavePatientRequest(
    Guid? Id, string Name, string? Phone, int Age, DateTime? DateOfBirth,
    string? BloodGroup, string? GuardianName, Gender Gender,
    string? Address, string? Allergies, int AgeMonths = 0, string? AlternatePhone = null);

/// <summary>Everything on record behind one patient, for the register screen. A part is null when
/// its module is off, this login may not see it, or it could not be read (then it is in
/// <paramref name="NotLoaded"/>).</summary>
public record PatientRecord(
    List<Visit>? Visits, List<Sale>? Sales, List<DiagnosticBill>? DiagnosticBills,
    List<VaccinationRecord>? Vaccinations, List<GrowthMeasurement>? Growth, List<PatientAdmission>? Stays,
    List<PatientLabOrder>? LabResults, IReadOnlyList<string> NotLoaded);

/// <summary>
/// OPD patient register: search, the visit history behind each patient, and
/// adding or editing them. A request carrying a token issued for one tenant
/// only ever sees, and only ever writes, that tenant's patients —
/// AppDbContext's global filter, not anything in this file.
/// </summary>
[ApiController]
[Authorize]
[Route("api/patients")]
public class PatientsController(OpdService opd, IDbContextFactory<AppDbContext> factory) : ControllerBase
{
    [FrontDesk]
    [HttpGet]
    public async Task<ActionResult<List<Patient>>> Search([FromQuery] string? term, [FromQuery] int take = 50)
        => Ok(await opd.SearchPatientsAsync(term, take));

    /// <summary>The search every patient box makes: the same patients the register finds, with
    /// only what a row shows. Choosing one asks for the whole patient by id.</summary>
    [FrontDesk]
    [HttpGet("lookup")]
    public async Task<ActionResult<List<PatientLookup>>> Lookup([FromQuery] string? term, [FromQuery] int take = 20)
        => Ok((await opd.SearchPatientsAsync(term, take)).Select(PatientLookup.From).ToList());

    [FrontDesk]
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<Patient>> Get(Guid id)
    {
        await using var db = await factory.CreateDbContextAsync();
        var patient = await db.FindPatientAsync(id);
        return patient is null ? NotFound() : Ok(patient);
    }

    /// <summary>The patient's lab tests, newest first, for any department. The values are there
    /// only once the lab has verified the order - see <see cref="LabRelease"/>.</summary>
    [HttpGet("{id:guid}/lab-results")]
    [Authorize(Policy = TenantClaimTypes.LabResultsPolicy)]
    public async Task<ActionResult<List<PatientLabOrder>>> LabResults(
        Guid id, [FromServices] LabResultsService lab, [FromServices] SettingsService settings,
        [FromQuery] DateTime? from = null, [FromQuery] int take = LabResultsService.MaxOrders)
        => (await settings.GetGeneralAsync()).PathologyLabEnabled
            ? Ok(await lab.GetForPatientAsync(id, from, take))
            : Conflict("The Pathology Lab is switched off for this clinic (Settings > Features).");

    /// <summary>Visits, bills, vaccinations, growth, stays and lab results in one answer - what
    /// choosing a patient on the register used to ask for separately.</summary>
    [FrontDesk]
    [HttpGet("{id:guid}/record")]
    public async Task<ActionResult<PatientRecord>> Record(
        Guid id, [FromServices] PharmacyService pharmacy, [FromServices] DiagnosticsService diagnostics,
        [FromServices] PediatricsService pediatrics, [FromServices] InpatientService inpatient,
        [FromServices] LabResultsService lab, [FromServices] SettingsService settings,
        [FromServices] ILogger<PatientsController> logger)
    {
        var general = await settings.GetGeneralAsync();
        using var parts = new ScreenParts(logger);
        var visits = parts.ReadAsync("visits", async () => (List<Visit>?)await opd.GetPatientHistoryAsync(id));
        var sales = parts.ReadAsync("sales", async () => (List<Sale>?)await pharmacy.GetSalesByPatientAsync(id));
        var bills = parts.ReadAsync("diagnosticBills", async () => (List<DiagnosticBill>?)await diagnostics.GetBillsByPatientAsync(id));
        // The front desk sees a patient's visits and bills, not their vaccinations, growth or stays.
        var frontDesk = User.IsReception();
        var doses = parts.ReadAsync("vaccinations", async () => (List<VaccinationRecord>?)await pediatrics.GetVaccinationHistoryAsync(id),
            wanted: !frontDesk);
        var growth = parts.ReadAsync("growth", async () => (List<GrowthMeasurement>?)await pediatrics.GetGrowthHistoryAsync(id),
            wanted: !frontDesk);
        var stays = parts.ReadAsync("stays", async () => (List<PatientAdmission>?)await inpatient.GetAdmissionsByPatientAsync(id),
            wanted: general.InpatientEnabled && !frontDesk);
        var labResults = parts.ReadAsync("labResults", async () => (List<PatientLabOrder>?)await lab.GetForPatientAsync(id),
            wanted: general.PathologyLabEnabled && User.MaySeeLabResults());
        await Task.WhenAll(visits, sales, bills, doses, growth, stays, labResults);
        return Ok(new PatientRecord(visits.Result, sales.Result, bills.Result, doses.Result, growth.Result,
            stays.Result, labResults.Result, parts.NotLoaded()));
    }

    [FrontDesk]
    [HttpGet("{id:guid}/history")]
    public async Task<ActionResult<List<Visit>>> History(Guid id)
        => Ok(await opd.GetPatientHistoryAsync(id));

    /// <summary>
    /// Adds a patient, or updates one when <c>Id</c> names an existing row.
    ///
    /// An update loads the tracked row and copies the editable fields onto
    /// it rather than attaching what the client sent. Two reasons: the
    /// client never gets to write TenantId or the audit columns, and the
    /// row keeps its own RowVersion — attaching a detached entity whose
    /// token the client did not round-trip made every edit fail as a
    /// spurious concurrency conflict.
    /// </summary>
    [FrontDesk]
    [HttpPost]
    public async Task<ActionResult<Patient>> Save(SavePatientRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return BadRequest("Patient name is required.");

        // Age is not required here on purpose. The register's own editor asks
        // for a date of birth or an age and refuses without one, but booking
        // a walk-in does not — the desk has a queue and the child's exact age
        // can be filled in later. The desktop draws the line in the same
        // place, and moving it would make quick booking impossible.
        if (request.AgeMonths is < 0 or > 11)
            return BadRequest("Months must be between 0 and 11.");

        var (age, months) = request.DateOfBirth is { } dob
            ? Patient.AgePartsFromDob(dob)
            : (request.Age, request.AgeMonths);

        await using var db = await factory.CreateDbContextAsync();

        var patient = request.Id is { } id
            ? await db.Patients.FirstOrDefaultAsync(p => p.Id == id)
            : null;

        var isNew = patient is null;
        patient ??= new Patient();

        patient.Name = request.Name.Trim();
        patient.Phone = request.Phone?.Trim() ?? "";
        patient.AlternatePhone = NullIfBlank(request.AlternatePhone);
        patient.Age = age;
        patient.AgeMonths = months;
        patient.DateOfBirth = request.DateOfBirth;
        patient.BloodGroup = NullIfBlank(request.BloodGroup);
        // A guardian only means anything for a minor; keeping one on an adult
        // is a leftover from when they were not.
        patient.GuardianName = age < 18 ? NullIfBlank(request.GuardianName) : null;
        patient.Gender = request.Gender;
        patient.Address = NullIfBlank(request.Address);
        patient.Allergies = NullIfBlank(request.Allergies);

        if (isNew)
        {
            patient.PatientNo = await NumberService.NextAsync(db, NumberService.Patient);
            db.Patients.Add(patient);
        }
        else
        {
            // Appointments carry a copy of the name and phone for the day list.
            // A corrected name or a new number must reach them too, or the
            // list, the slip and the WhatsApp reminder keep the old ones.
            await AppointmentBook.FollowPatientAsync(db, patient);
        }

        await db.SaveChangesAsync();
        return Ok(patient);
    }

    /// <summary>
    /// Soft-deletes a patient, refused while visits still reference them —
    /// a register that can lose somebody who has been seen is a register
    /// nobody can rely on. Returns the reason when it is refused, null when
    /// it went through.
    /// </summary>
    [FrontDesk]
    [HttpPost("{id:guid}/remove")]
    public async Task<ActionResult<string?>> Remove(Guid id)
        => Ok(await opd.DeletePatientAsync(id));
}
