using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Api.Documents;
using SivayaanHMS.Core;
using SivayaanHMS.Data;
using SivayaanHMS.Data.Messaging;
using static SivayaanHMS.Core.TextRules;
using SivayaanHMS.Api.Auth;

namespace SivayaanHMS.Api.Controllers;

/// <summary>
/// What the booking screen may actually set on an appointment.
///
/// Deliberately not the <see cref="Appointment"/> entity — the same reasoning
/// as <see cref="SavePatientRequest"/>. Note what is *not* here: the patient
/// and doctor names, the appointment number, and the status. The desktop's
/// viewmodel copies those off the objects it already has selected; over HTTP
/// they are read from the database instead, so a client cannot book a slot
/// that prints one patient's name against another's record.
/// </summary>
public record BookAppointmentRequest(
    Guid PatientId, Guid DoctorId, DateTime ScheduledOn, int DurationMinutes,
    AppointmentModuleContext ModuleContext, string? Reason, string? Notes);

public record CancelAppointmentRequest(string Reason);

/// <summary>A time is always sent; the screen falls back to the original
/// appointment's time when the user leaves the field blank, so the decision
/// is made where the original is on screen rather than here.</summary>
public record RescheduleAppointmentRequest(DateTime ScheduledOn, int? DurationMinutes);

/// <param name="LeadDays">The screen's "due within" days, so each patient's row is the one shown.</param>
public record SendWhatsAppRemindersRequest(IReadOnlyList<ReminderPick> Items, int? LeadDays = null, ReminderFilter Filter = ReminderFilter.All);

/// <param name="LeadDays">The screen's "due within" days: marking a row marks every reminder it showed.</param>
/// <param name="Filter">The screen's filter, for the same reason.</param>
public record ToggleReminderRequest(
    ReminderSourceKind SourceKind, Guid SourceId, Guid PatientId, DateTime DueOn, bool IsReminded, int? LeadDays = null,
    ReminderFilter Filter = ReminderFilter.All);

/// <summary>One overdue dose the desk has decided not to chase.</summary>
public record SkipReminderRequest(ReminderSourceKind SourceKind, Guid SourceId, Guid PatientId, DateTime DueOn, string? Reason = null);

/// <summary>The reminder list and the figures above it. A part that could not be read is null and named.</summary>
public record ReminderDay(List<ReminderItem>? Items, ReminderSummary? Summary, IReadOnlyList<string> NotLoaded);

/// <summary>What a check-in produced, so the desk can read the token back.</summary>
public record CheckInResult(Guid VisitId, int TokenNo, string TokenCode, string PatientName, bool IsReview = false, string? PackageName = null, bool DentalSitting = false);

/// <summary>The booking, and what happened to the WhatsApp welcome: null when the
/// clinic does not send it automatically.</summary>
public record BookAppointmentResult(Appointment Appointment, WhatsAppSendResult? Welcome);

/// <summary>
/// Advance booking shared by every clinical module: the day's list, booking,
/// cancel/reschedule, check-in, and the on-screen reminder call list.
///
/// Thin on purpose — <see cref="AppointmentsService"/> already holds every
/// rule (module-enabled refusal, the checked-in guards, reschedule-as-new-row).
/// The one piece of orchestration here is check-in, which in the desktop
/// lives in the viewmodel: creating the module's own working record and then
/// closing the loop. That has to live somewhere the browser cannot get wrong,
/// so it lives here.
/// </summary>
[ApiController]
[Authorize]
[Route("api/appointments")]
public class AppointmentsController(
    AppointmentsService appointments,
    OpdService opd,
    IDbContextFactory<AppDbContext> factory) : ControllerBase
{
    // ── The day's list ─────────────────────────────────────────────────────

    [FrontDesk]
    [HttpGet]
    public async Task<ActionResult<List<Appointment>>> ForDate(
        [FromQuery] DateTime? date, [FromQuery] Guid? doctorId)
        => Ok(await appointments.GetForDateAsync(date ?? DateTime.Today, doctorId));

    // ── Booking ────────────────────────────────────────────────────────────

    [FrontDesk]
    [HttpPost]
    public async Task<ActionResult<BookAppointmentResult>> Book(
        BookAppointmentRequest request, [FromServices] WhatsAppMessages whatsApp, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync();

        // Read the names rather than accepting them. Both lookups also serve
        // as existence checks that the global query filter scopes to this
        // tenant, so an Id belonging to another clinic simply is not found.
        var patient = await db.FindPatientAsync(request.PatientId);
        if (patient is null) return BadRequest("Select a patient, or add a new one.");

        var doctor = await db.FindDoctorAsync(request.DoctorId);
        if (doctor is null) return BadRequest("Select a doctor.");

        var saved = await appointments.BookAsync(new Appointment
        {
            PatientId = patient.Id,
            PatientName = patient.Name,
            PatientPhone = patient.Phone,
            DoctorId = doctor.Id,
            DoctorName = doctor.Name,
            ScheduledOn = request.ScheduledOn,
            DurationMinutes = request.DurationMinutes,
            ModuleContext = request.ModuleContext,
            Reason = NullIfBlank(request.Reason),
            Notes = NullIfBlank(request.Notes)
        });

        // The welcome goes out now when the clinic has it on; whatever
        // happens to it, the appointment is booked.
        var welcome = await whatsApp.SendWelcomeOnBookingAsync(saved.Id, User.Identity?.Name, ct);
        if (welcome is { Sent: true }) saved.WelcomeSentAt = DateTime.Now;

        return Ok(new BookAppointmentResult(saved, welcome));
    }

    // ── Cancel and reschedule ──────────────────────────────────────────────

    [FrontDesk]
    [HttpPost("{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, CancelAppointmentRequest request)
    {
        // Refused here as well as on the screen: a cancellation with no
        // reason recorded is one nobody can account for later.
        if (string.IsNullOrWhiteSpace(request.Reason))
            return BadRequest("Say why the appointment is being cancelled.");

        await appointments.CancelAsync(id, request.Reason.Trim(), User.Identity?.Name);
        return NoContent();
    }

    [FrontDesk]
    [HttpPost("{id:guid}/reschedule")]
    public async Task<ActionResult<Appointment>> Reschedule(Guid id, RescheduleAppointmentRequest request)
    {
        return Ok(await appointments.RescheduleAsync(id, request.ScheduledOn, request.DurationMinutes));
    }

    // ── Check-in ───────────────────────────────────────────────────────────

    /// <summary>
    /// Turns a booked appointment into the working record its module actually
    /// uses, then marks it checked in. Only <see cref="AppointmentModuleContext.General"/>
    /// has a module to route to today; Dentist and Pathology Lab join this
    /// same switch once their own services exist.
    ///
    /// The visit is booked at <c>now</c>, not at the appointment's scheduled
    /// time — the token has to reflect when the patient actually walked in,
    /// or the queue stops ordering by arrival.
    /// </summary>
    [FrontDesk]
    [HttpPost("{id:guid}/check-in")]
    public async Task<ActionResult<CheckInResult>> CheckIn(Guid id)
    {
        await using var db = await factory.CreateDbContextAsync();

        var appointment = await db.Appointments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id);
        if (appointment is null) return NotFound();

        // General, Pediatrics and Dentist appointments all arrive as a visit in the doctor's
        // queue with a token. A lab appointment has no visit to become.
        if (appointment.ModuleContext is AppointmentModuleContext.PathologyLab)
            return BadRequest("A lab appointment is not checked in here - open the patient's order on the Pathology Lab screen.");

        var doctor = await db.FindDoctorAsync(appointment.DoctorId);

        // A dental patient coming back for the next sitting of a case already open is
        // paying on that case, so the visit carries no consultation fee of its own.
        var dentalFollowUp = appointment.ModuleContext is AppointmentModuleContext.Dentist
            && await db.DentalCases.AnyAsync(c => c.PatientId == appointment.PatientId
                && (c.Status == DentalCaseStatus.Planned || c.Status == DentalCaseStatus.InProgress));

        // The doctor's OPD validity window applies however the visit was
        // created. Checking in an appointment from a patient who is still
        // covered and taking the fee anyway would charge them for something
        // they have already paid for, purely because they booked ahead
        // instead of walking in.
        var cover = !dentalFollowUp && doctor is { OpdValidDays: > 0 }
            ? await opd.FindFeeCoverAsync(appointment.PatientId, appointment.DoctorId, DateTime.Today)
            : null;
        // Likewise a health package bought earlier whose consultation is unused.
        var package = !dentalFollowUp && cover is null
            ? await opd.FindPackageCoverAsync(appointment.PatientId, appointment.DoctorId, DateTime.Today)
            : null;

        var fee = dentalFollowUp || cover is not null || package is not null ? 0m : doctor?.ConsultationFee ?? 0;
        var reason = dentalFollowUp && string.IsNullOrWhiteSpace(appointment.Reason) ? "Dental sitting" : appointment.Reason;

        var visit = await opd.BookVisitAsync(
            appointment.PatientId, appointment.DoctorId, DateTime.Now,
            reason, fee,
            appointment.Id, feeWaivedAgainstVisitId: cover?.Id, package: package);

        await appointments.MarkCheckedInAsync(appointment.Id, visit.Id);

        return Ok(new CheckInResult(visit.Id, visit.TokenNo, visit.TokenCode, appointment.PatientName, cover is not null, package?.PackageName, dentalFollowUp));
    }

    /// <summary>
    /// The WhatsApp welcome for this appointment, sent by hand: for a clinic
    /// that does not send it automatically, or to send it again. The wording is
    /// fixed; nothing is typed. 200 with whether it went, 409 when the clinic may not send.
    /// </summary>
    [FrontDesk]
    [HttpPost("{id:guid}/welcome")]
    public async Task<ActionResult<WhatsAppSendResult>> SendWelcome(
        Guid id, [FromServices] WhatsAppMessages whatsApp, CancellationToken ct)
    {
        try
        {
            var result = await whatsApp.SendWelcomeAsync(id, User.Identity?.Name, ct);
            return result is null ? NotFound() : Ok(result);
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(ex.Message);
        }
    }

    // ── Reminders ──────────────────────────────────────────────────────────

    [HttpGet("reminders")]
    public async Task<ActionResult<List<ReminderItem>>> Reminders(
        [FromQuery] int leadDays = 3, [FromQuery] ReminderFilter filter = ReminderFilter.All)
        => Ok(await appointments.GetDueRemindersAsync(Math.Max(0, leadDays), filter));

    /// <summary>The reminder list and its header, in one answer.</summary>
    [HttpGet("reminders/day")]
    public async Task<ActionResult<ReminderDay>> ReminderDay(
        [FromServices] ILogger<AppointmentsController> logger,
        [FromQuery] int leadDays = 3, [FromQuery] ReminderFilter filter = ReminderFilter.All)
    {
        using var parts = new ScreenParts(logger);
        var items = parts.ReadAsync("items", async () => (List<ReminderItem>?)await appointments.GetDueRemindersAsync(Math.Max(0, leadDays), filter));
        var summary = parts.ReadAsync("summary", async () => (ReminderSummary?)await appointments.GetReminderSummaryAsync());
        await Task.WhenAll(items, summary);
        return Ok(new ReminderDay(items.Result, summary.Result, parts.NotLoaded()));
    }

    /// <summary>Patients reminded today, this week and each of the last seven
    /// days, and the last reminder sent — the Reminders screen's header.</summary>
    [HttpGet("reminders/summary")]
    public async Task<ActionResult<ReminderSummary>> ReminderSummary()
        => Ok(await appointments.GetReminderSummaryAsync());

    /// <summary>
    /// Marks a reminder done, or undoes it. One endpoint rather than two
    /// because the screen has one button whose label flips — splitting it
    /// would let the client's idea of the current state disagree with the
    /// server's and write the wrong one.
    ///
    /// <c>IsReminded</c> is the state the row is in *now*; this moves it to
    /// the other one.
    /// </summary>
    [HttpPost("reminders/toggle")]
    public async Task<IActionResult> ToggleReminder(ToggleReminderRequest request)
    {
        // One row per patient: the row's every reminder moves together.
        await appointments.SetReminderRowAsync(
            request.SourceKind, request.SourceId, request.PatientId, request.DueOn,
            reminded: !request.IsReminded, leadDays: request.LeadDays ?? 3,
            // The desktop stamps the literal "front desk"; the web has a
            // real authenticated user, which is strictly better.
            actionedBy: User.Identity?.Name, filter: request.Filter);

        return NoContent();
    }

    /// <summary>
    /// Takes one overdue dose off the call list for good. The patient's next
    /// dose then becomes their row, which is the point: the desk clears what
    /// it cannot act on and is left looking at what it can.
    /// </summary>
    [HttpPost("reminders/skip")]
    public async Task<IActionResult> SkipReminder(SkipReminderRequest request)
    {
        await appointments.SkipReminderAsync(
            request.SourceKind, request.SourceId, request.PatientId, request.DueOn,
            skippedBy: User.Identity?.Name, reason: request.Reason);
        return NoContent();
    }

    /// <summary>Whether the WhatsApp reminder button can send for this clinic,
    /// and if not why — so the screen can say so before anyone ticks rows.</summary>
    [HttpGet("reminders/whatsapp")]
    public async Task<ActionResult<WhatsAppReminderStatus>> WhatsAppReminderStatus(
        [FromServices] WhatsAppReminders reminders)
        => Ok(await reminders.StatusAsync());

    /// <summary>
    /// Sends the WhatsApp reminder template to every ticked row at once and
    /// marks each one sent reminded (channel WhatsApp). Only the row keys come
    /// from the browser; name, phone and time are read from the clinic's own
    /// records. 200 with a result per row, whatever happened to each.
    /// </summary>
    [HttpPost("reminders/whatsapp")]
    public async Task<ActionResult<ReminderSendSummary>> SendWhatsAppReminders(
        SendWhatsAppRemindersRequest request, [FromServices] WhatsAppReminders reminders, CancellationToken ct)
    {
        try
        {
            return Ok(await reminders.SendAsync(request.Items ?? [], User.Identity?.Name, ct, request.LeadDays, request.Filter));
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(ex.Message);
        }
    }
}
