using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Api.Controllers;

/// <summary>
/// What opening a case may set. `ProcedureId` and `PackageId` are mutually
/// exclusive and the service enforces it — a case's base cost has to come
/// from exactly one place.
///
/// Absent by design: `BaseCost`, `ProcedureName`, `PackageName` and
/// `Status`. The cost and names are snapshotted server-side from whichever
/// master the case was opened against, so a client cannot open a case at a
/// price the clinic never charged.
/// </summary>
public record OpenDentalCaseRequest(
    Guid PatientId, Guid DoctorId, Guid? ProcedureId, Guid? PackageId,
    string? ToothNumber, string? Notes, List<CaseProcedureRequest>? Procedures = null);

/// <summary>One procedure on a case; a null price takes the master price.</summary>
public record CaseProcedureRequest(Guid? ProcedureId, string? Teeth, decimal? Price, string? Name = null);

public record UpdateCaseProcedureRequest(string? Teeth, decimal Price);

/// <summary>A reason is required to cancel; it goes on the case and into the audit log.</summary>
public record SetDentalCaseStatusRequest(DentalCaseStatus Status, string? Reason = null);

/// <summary>Taking a procedure off says why, and may cancel the case's waiting lab tests with it.</summary>
public record RemoveCaseProcedureRequest(string? Reason, bool CancelLabTests = false);

/// <summary>What a status change did besides the status: lab tests cancelled with the case.</summary>
public record SetDentalCaseStatusResult(int LabTestsCancelled);

/// <summary><c>NextSittingOn</c> may carry the time ("2026-12-15T10:30"); a date alone books 10:00.
/// <c>BookAppointment</c> puts the next sitting on the appointment book.</summary>
public record AddSittingRequest(
    string? WorkDone, Guid? AnesthesiaTypeId, decimal? AnesthesiaCost, DateTime? NextSittingOn,
    bool BookAppointment = true);

/// <summary>The sitting added, and the appointment booked for the next one (or why not).</summary>
public record AddSittingResult(Guid Id, int SittingNumber, DateTime? NextSittingOn, string? AppointmentNo, DateTime? AppointmentOn, string? AppointmentNote);

public record AddReplacementRequest(Guid ReplacementId, int Quantity);

public record RecordDentalPaymentRequest(decimal Amount, PaymentMode PaymentMode, string? TransactionNo);

public record SetDentalConcessionRequest(decimal Amount, string? Reason);

/// <summary>One procedure inside a package, and how many times it is
/// included — a package with two cleanings is one line of quantity 2, not
/// two lines.</summary>
public record DentalPackageItemRequest(Guid? ProcedureId, string ProcedureName, int Quantity);

/// <summary>
/// A package quotes a course of treatment at one price. That price is set
/// here directly rather than summed from the items, because quoting a
/// discount against the à-la-carte total is the whole point of offering a
/// package — the items say what is included, not what it costs.
/// </summary>
public record SaveDentalPackageRequest(
    Guid? Id, string Name, string? Description, decimal PackagePrice, bool Active,
    List<DentalPackageItemRequest> Items);

/// <summary>A crown, a bridge, an implant — priced per unit, because one
/// case may need several of the same thing.</summary>
public record SaveDentalReplacementRequest(
    Guid? Id, string Name, string? Category, decimal UnitCost, bool Active);

/// <summary><paramref name="DefaultCost"/> is a default, not a fixed price:
/// a sitting may override it, since how much anaesthetic a patient actually
/// needed is not knowable when the master is written.</summary>
public record SaveAnesthesiaTypeRequest(Guid? Id, string Name, decimal DefaultCost, bool Active);

/// <summary>
/// The Dentist module: cases, the sittings and replacements that accumulate
/// against them, and the instalments paid off them.
///
/// The unit here is the **case**, not a bill — dentistry runs across several
/// visits and is paid in parts, so cost and payment both hang off the case
/// and the balance is derived, never stored.
///
/// The dental masters live here too — packages, replacements and anaesthesia
/// types — since a clinic that cannot price its own crowns is stuck with
/// whatever the seeder guessed. They are edited from the Masters screen,
/// which composes them alongside the pediatric and lab masters.
/// </summary>
[ApiController]
[Authorize]
[Route("api/dentist")]
public class DentistController(
    DentistService dentist,
    AppointmentsService appointments,
    ProcedureBillsService bills,
    IDbContextFactory<AppDbContext> factory) : ControllerBase
{
    // ── Masters, read-only ─────────────────────────────────────────────────

    [HttpGet("procedures")]
    public async Task<ActionResult<List<Procedure>>> Procedures([FromQuery] string? term)
        => Ok(await bills.SearchProceduresAsync(ProcedureDepartment.Dentist, term, activeOnly: true));

    [HttpGet("packages")]
    public async Task<ActionResult<List<DentalPackageMaster>>> Packages([FromQuery] string? term)
        => Ok(await dentist.SearchPackagesAsync(term, activeOnly: true));

    [HttpGet("replacements")]
    public async Task<ActionResult<List<DentalReplacementMaster>>> Replacements([FromQuery] string? term)
        => Ok(await dentist.SearchReplacementsAsync(term, activeOnly: true));

    /// <summary>What a package includes, for the editor to load — the list
    /// screen shows only the package and its price.</summary>
    [HttpGet("packages/{id:guid}/items")]
    public async Task<ActionResult<List<DentalPackageItem>>> PackageItems(Guid id)
        => Ok(await dentist.GetPackageItemsAsync(id));

    [HttpPost("packages")]
    public async Task<ActionResult<DentalPackageMaster>> SavePackage(SaveDentalPackageRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return BadRequest("Package name is required.");

        await using var db = await factory.CreateDbContextAsync();

        var package = request.Id is { } id
            ? await db.DentalPackageMasters.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id)
            : null;

        package ??= new DentalPackageMaster();

        package.Name = request.Name.Trim();
        package.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        package.PackagePrice = request.PackagePrice;
        package.Active = request.Active;

        // Quantity clamped to at least 1: a package line included zero times
        // is not a line, and would price the package against nothing.
        var items = (request.Items ?? [])
            .Where(i => !string.IsNullOrWhiteSpace(i.ProcedureName))
            .Select(i => new DentalPackageItem
            {
                ProcedureId = i.ProcedureId,
                ProcedureName = i.ProcedureName.Trim(),
                Quantity = Math.Max(1, i.Quantity),
            })
            .ToList();

        try
        {
            return Ok(await dentist.SavePackageAsync(package, items));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    /// <summary>Refused once a case has been opened against it — that case
    /// quotes this package by name and price, and deleting the row is what
    /// would strip it of what was agreed. Deactivate instead.</summary>
    [HttpPost("packages/{id:guid}/remove")]
    public async Task<IActionResult> DeletePackage(Guid id)
    {
        try
        {
            await dentist.DeletePackageAsync(id);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpPost("replacements")]
    public async Task<ActionResult<DentalReplacementMaster>> SaveReplacement(SaveDentalReplacementRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return BadRequest("Replacement name is required.");

        await using var db = await factory.CreateDbContextAsync();

        var replacement = request.Id is { } id
            ? await db.DentalReplacementMasters.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id)
            : null;

        replacement ??= new DentalReplacementMaster();

        replacement.Name = request.Name.Trim();
        replacement.Category = string.IsNullOrWhiteSpace(request.Category) ? "Others" : request.Category.Trim();
        replacement.UnitCost = request.UnitCost;
        replacement.Active = request.Active;

        try
        {
            await dentist.SaveReplacementAsync(replacement);
            return Ok(replacement);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpPost("replacements/{id:guid}/remove")]
    public async Task<IActionResult> DeleteReplacement(Guid id)
    {
        try
        {
            await dentist.DeleteReplacementAsync(id);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    /// <summary>
    /// No delete, deliberately — matching the desktop. An anaesthesia type is
    /// referenced by every sitting that used it, and unlike a package there is
    /// no natural "has this been used" guard that is cheap to ask. Deactivating
    /// takes it out of the picker, which is the actual requirement.
    /// </summary>
    [HttpPost("anesthesia-types")]
    public async Task<ActionResult<AnesthesiaTypeMaster>> SaveAnesthesiaType(SaveAnesthesiaTypeRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return BadRequest("Anesthesia type name is required.");

        await using var db = await factory.CreateDbContextAsync();

        var type = request.Id is { } id
            ? await db.AnesthesiaTypeMasters.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id)
            : null;

        type ??= new AnesthesiaTypeMaster();

        type.Name = request.Name.Trim();
        type.DefaultCost = request.DefaultCost;
        type.Active = request.Active;

        try
        {
            await dentist.SaveAnesthesiaTypeAsync(type);
            return Ok(type);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpGet("anesthesia-types")]
    public async Task<ActionResult<List<AnesthesiaTypeMaster>>> AnesthesiaTypes()
        => Ok(await dentist.SearchAnesthesiaTypesAsync(activeOnly: true));

    // ── Cases ──────────────────────────────────────────────────────────────

    [HttpGet("cases/by-patient/{patientId:guid}")]
    public async Task<ActionResult<List<DentalCase>>> CasesByPatient(Guid patientId)
        => Ok(await dentist.GetCasesByPatientAsync(patientId));

    [HttpGet("cases/open")]
    public async Task<ActionResult<List<DentalCase>>> OpenCases()
        => Ok(await dentist.GetOpenCasesAsync());

    [HttpGet("cases/{id:guid}")]
    public async Task<ActionResult<DentalCase>> Case(Guid id)
    {
        var dentalCase = await dentist.GetCaseAsync(id);
        return dentalCase is null ? NotFound() : Ok(dentalCase);
    }

    [HttpPost("cases")]
    public async Task<ActionResult<DentalCase>> OpenCase(OpenDentalCaseRequest request)
    {
        await using var db = await factory.CreateDbContextAsync();

        var patient = await db.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.Id == request.PatientId);
        if (patient is null) return BadRequest("Select a patient first.");

        try
        {
            return Ok(await dentist.OpenCaseAsync(new DentalCase
            {
                PatientId = patient.Id,
                PatientName = patient.Name,
                DoctorId = request.DoctorId,
                ProcedureId = request.ProcedureId,
                PackageId = request.PackageId,
                ToothNumber = NullIfBlank(request.ToothNumber),
                Notes = NullIfBlank(request.Notes)
            }, procedures: request.Procedures?.Select(p => new DentistService.CaseProcedureLine(p.ProcedureId, p.Teeth, p.Price, p.Name)).ToList()));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpPost("cases/{id:guid}/procedures")]
    public async Task<ActionResult<DentalCase>> AddProcedure(Guid id, CaseProcedureRequest request)
    {
        try { return Ok(await dentist.AddCaseProcedureAsync(id, new DentistService.CaseProcedureLine(request.ProcedureId, request.Teeth, request.Price, request.Name))); }
        catch (InvalidOperationException ex) { return BadRequest(ex.Message); }
    }

    [HttpPut("cases/{id:guid}/procedures/{lineId:guid}")]
    public async Task<ActionResult<DentalCase>> UpdateProcedure(Guid id, Guid lineId, UpdateCaseProcedureRequest request)
    {
        try { return Ok(await dentist.UpdateCaseProcedureAsync(id, lineId, request.Teeth, request.Price)); }
        catch (InvalidOperationException ex) { return BadRequest(ex.Message); }
    }

    [HttpPost("cases/{id:guid}/procedures/{lineId:guid}/remove")]
    public async Task<ActionResult<DentalCase>> RemoveProcedure(Guid id, Guid lineId, RemoveCaseProcedureRequest request)
    {
        try { return Ok(await dentist.RemoveCaseProcedureAsync(id, lineId, request.CancelLabTests, request.Reason, User.Identity?.Name)); }
        catch (InvalidOperationException ex) { return BadRequest(ex.Message); }
    }

    [HttpPost("cases/{id:guid}/status")]
    public async Task<ActionResult<SetDentalCaseStatusResult>> SetStatus(Guid id, SetDentalCaseStatusRequest request)
    {
        try { return Ok(new SetDentalCaseStatusResult(await dentist.UpdateCaseStatusAsync(id, request.Status, request.Reason, User.Identity?.Name))); }
        catch (InvalidOperationException ex) { return BadRequest(ex.Message); }
    }

    // ── Sittings ───────────────────────────────────────────────────────────

    /// <summary>
    /// Adds a sitting. The sitting number is allocated server-side as
    /// max+1 within the case — "sitting 2 of 4" has to be stable, not a
    /// number the client guessed and two tabs could both guess the same.
    /// The first sitting also moves the case Planned → InProgress.
    /// </summary>
    [HttpPost("cases/{id:guid}/sittings")]
    public async Task<ActionResult<AddSittingResult>> AddSitting(Guid id, AddSittingRequest request)
    {
        await using var db = await factory.CreateDbContextAsync();

        // The anesthesia name is snapshotted onto the sitting, so read it
        // rather than accept it — the master row may be renamed later.
        string? anesthesiaName = null;
        if (request.AnesthesiaTypeId is { } typeId)
            anesthesiaName = (await db.AnesthesiaTypeMasters.AsNoTracking()
                .FirstOrDefaultAsync(a => a.Id == typeId))?.Name;

        try
        {
            var sitting = await dentist.AddSittingAsync(new DentalSitting
            {
                DentalCaseId = id,
                WorkDone = NullIfBlank(request.WorkDone),
                AnesthesiaTypeId = request.AnesthesiaTypeId,
                AnesthesiaTypeName = anesthesiaName,
                AnesthesiaCost = request.AnesthesiaCost,
                NextSittingOn = request.NextSittingOn?.Date
            });

            var (booked, note) = request.NextSittingOn is { } next && request.BookAppointment
                ? await BookNextSittingAsync(db, id, next)
                : (null, null);
            return Ok(new AddSittingResult(sitting.Id, sitting.SittingNumber, sitting.NextSittingOn,
                booked?.AppointmentNo, booked?.ScheduledOn, note));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    /// <summary>
    /// The next sitting on the appointment book, so it shows with the day's appointments and
    /// its reminder goes out like any other. Not booked twice: a Dentist appointment already
    /// waiting for this patient that day stands. A booking that cannot be made does not undo
    /// the sitting - the note says why.
    /// </summary>
    private async Task<(Appointment? Booked, string? Note)> BookNextSittingAsync(AppDbContext db, Guid caseId, DateTime next)
    {
        var dentalCase = await db.DentalCases.AsNoTracking().FirstOrDefaultAsync(c => c.Id == caseId);
        if (dentalCase is null) return (null, null);
        if (next.Date < DateTime.Today) return (null, "The next sitting date is in the past, so no appointment was booked.");

        var when = next.TimeOfDay == TimeSpan.Zero ? next.Date.AddHours(10) : next;
        var from = next.Date;
        var to = from.AddDays(1);
        var already = await db.Appointments.AsNoTracking().FirstOrDefaultAsync(a =>
            a.PatientId == dentalCase.PatientId && a.ModuleContext == AppointmentModuleContext.Dentist
            && a.Status == AppointmentStatus.Scheduled && a.ScheduledOn >= from && a.ScheduledOn < to);
        if (already is not null) return (already, $"Already booked for {already.ScheduledOn:dd MMM, h:mm tt}.");

        var patient = await db.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.Id == dentalCase.PatientId);
        var doctor = await db.Doctors.AsNoTracking().FirstOrDefaultAsync(d => d.Id == dentalCase.DoctorId);
        try
        {
            var booked = await appointments.BookAsync(new Appointment
            {
                PatientId = dentalCase.PatientId,
                PatientName = patient?.Name ?? dentalCase.PatientName,
                PatientPhone = patient?.Phone ?? "",
                DoctorId = dentalCase.DoctorId,
                DoctorName = doctor?.Name ?? "",
                ScheduledOn = when,
                DurationMinutes = 30,
                ModuleContext = AppointmentModuleContext.Dentist,
                Reason = $"Dental sitting · {dentalCase.ProcedureName ?? dentalCase.PackageName}",
            });
            return (booked, null);
        }
        catch (InvalidOperationException ex)
        {
            return (null, $"No appointment booked: {ex.Message}");
        }
    }

    // ── Replacements ───────────────────────────────────────────────────────

    [HttpPost("cases/{id:guid}/replacements")]
    public async Task<ActionResult<DentalCaseReplacement>> AddReplacement(Guid id, AddReplacementRequest request)
    {
        await using var db = await factory.CreateDbContextAsync();

        // Name and unit cost come from the master, not the request — they
        // are snapshotted onto the case and become part of what it cost.
        var replacement = await db.DentalReplacementMasters.AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == request.ReplacementId);
        if (replacement is null) return BadRequest("Pick a replacement first.");

        try
        {
            return Ok(await dentist.AddReplacementAsync(
                id, replacement.Id, replacement.Name, replacement.UnitCost, request.Quantity));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    // ── Payments ───────────────────────────────────────────────────────────

    /// <summary>
    /// One instalment against the case's running balance — never the whole
    /// bill in one shot. Allowed on a Completed case (a late payment is
    /// still a payment); refused on a Cancelled one.
    /// </summary>
    [HttpPost("cases/{id:guid}/payments")]
    public async Task<ActionResult<DentalPayment>> RecordPayment(Guid id, RecordDentalPaymentRequest request)
    {
        try
        {
            return Ok(await dentist.RecordPaymentAsync(new DentalPayment
            {
                DentalCaseId = id,
                Amount = request.Amount,
                PaymentMode = request.PaymentMode,
                TransactionNo = NullIfBlank(request.TransactionNo)
            }));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    /// <summary>The concession on the whole case: replaces any earlier one; 0 removes it.
    /// Capped by the dental limit in Settings; an Admin may give more.</summary>
    [HttpPost("cases/{id:guid}/concession")]
    public async Task<ActionResult<DentalCase>> SetConcession(Guid id, SetDentalConcessionRequest request)
    {
        try
        {
            var concession = await this.ConcessionAsync(ConcessionBill.Dental, request.Amount, request.Reason);
            return Ok(await dentist.SetConcessionAsync(id, concession));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
