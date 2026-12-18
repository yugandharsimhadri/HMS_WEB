using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SivayaanHMS.Api.Auth;
using SivayaanHMS.Core;
using SivayaanHMS.Data;
using static SivayaanHMS.Core.TextRules;

namespace SivayaanHMS.Api.Controllers;

public record BookVisitRequest(Guid PatientId, Guid DoctorId, DateTime ScheduledOn, string? Complaint, decimal Fee);
public record CollectFeeRequest(PaymentMode Mode, decimal? Amount, string? TransactionNo,
    decimal Concession = 0, string? ConcessionReason = null);
/// <summary>A reason is required to cancel a token; it goes into the audit log.</summary>
public record SetStatusRequest(VisitStatus Status, string? Reason = null);

/// <summary>The paid visit that still covers a patient with a doctor — what the
/// booking screen needs in order to say "free, because of receipt X until Y".
/// Wrapped so "nobody covers them" is a normal answer rather than an empty body.</summary>
public record FeeCoverResult(Guid VisitId, decimal Fee, string? ReceiptNo, DateTime? PaidOn, DateTime? FreeUntil);
public record FeeCoverResponse(FeeCoverResult? Cover, PackageCoverResult? Package = null);

/// <summary>A health package bought on a diagnostic bill whose consultation the patient
/// has not used yet: the visit being booked is that consultation, free.</summary>
public record PackageCoverResult(Guid BillId, string BillNo, string PackageName, DateTime BillDate, DateTime? ValidUntil, bool FromLabOrder = false);

public record PrescriptionLineRequest(
    Guid? ProductId, string MedicineName, string? Dosage, string? Frequency,
    int Days, int Quantity, string? Instructions, RxForm? Form = null);

public record DiagnosticRequestLine(Guid? TestId, string TestName);

/// <summary>Everything the consultation screen writes in one go — the
/// clinical notes, the vitals, the fee as the doctor may have revised it,
/// the follow-up, and the two lists (prescription and requested tests),
/// which replace whatever was there rather than merging.</summary>
public record SaveConsultationRequest(
    string? Complaint, string? Diagnosis, string? Notes,
    decimal? WeightKg, string? BloodPressure, decimal? TemperatureF,
    decimal? HeightCm, int? HeartRateBpm, int? Spo2Percent,
    decimal Fee, DateTime? FollowUpOn,
    List<PrescriptionLineRequest> Prescription,
    List<DiagnosticRequestLine> DiagnosticRequests,
    bool Complete,
    string? CaseNotes = null);

/// <summary>One day of the queue: its visits, and the pharmacy bill made for each.</summary>
/// <summary>What a consultation opens with. <paramref name="History"/> is for Doctor and Admin, as on
/// its own address; a part that could not be read is null and named.</summary>
public record ConsultationStart(Visit Visit, ClinicalHistory? History, List<CatalogueEntry>? Medicines, IReadOnlyList<string> NotLoaded);

public record OpdDay(List<Visit>? Visits, List<VisitPharmacyBill>? PharmacyBills, IReadOnlyList<string> NotLoaded);

/// <summary>The OPD queue: today's visits, booking, status changes and fee
/// collection. The consultation itself (SaveConsultationAsync) is deferred
/// to a later pass - this is the front-desk half of the module.</summary>
[ApiController]
[Authorize]
[Route("api/visits")]
public class VisitsController(OpdService opd) : ControllerBase
{
    [FrontDesk]
    [HttpGet]
    public async Task<ActionResult<List<Visit>>> ForDate([FromQuery] DateTime? date)
        => Ok(await opd.GetVisitsAsync(date ?? DateTime.Today));

    /// <summary>The queue screen's two lists for one day, in one answer. The pharmacy bills are
    /// optional to it: without them it offers no Med bill button.</summary>
    [FrontDesk]
    [HttpGet("day")]
    public async Task<ActionResult<OpdDay>> Day(
        [FromQuery] DateTime? date, [FromServices] PharmacyService pharmacy, [FromServices] ILogger<VisitsController> logger)
    {
        var day = date ?? DateTime.Today;
        using var parts = new ScreenParts(logger);
        var visits = parts.ReadAsync("visits", async () => (List<Visit>?)await opd.GetVisitsAsync(day));
        var bills = parts.ReadAsync("pharmacyBills", async () => (List<VisitPharmacyBill>?)await pharmacy.GetVisitBillsAsync(day));
        await Task.WhenAll(visits, bills);
        return Ok(new OpdDay(visits.Result, bills.Result, parts.NotLoaded()));
    }

    [FrontDesk]
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<Visit>> Get(Guid id)
    {
        var visit = await opd.GetVisitAsync(id);
        return visit is null ? NotFound() : Ok(visit);
    }

    /// <summary>The visit, the patient's past and the medicines to prescribe from, in one answer.</summary>
    [HttpGet("{id:guid}/consultation")]
    public async Task<ActionResult<ConsultationStart>> Consultation(
        Guid id, [FromServices] ClinicalHistoryService history, [FromServices] PharmacyService pharmacy,
        [FromServices] ILogger<VisitsController> logger)
    {
        var visit = await opd.GetVisitAsync(id);
        if (visit is null) return NotFound();

        using var parts = new ScreenParts(logger);
        var past = parts.ReadAsync("history", () => history.ForVisitAsync(id),
            wanted: User.IsInRole(nameof(UserRole.Doctor)) || User.IsInRole(nameof(UserRole.Admin)));
        var medicines = parts.ReadAsync("medicines", async () => (List<CatalogueEntry>?)await pharmacy.GetCatalogueAsync());
        await Task.WhenAll(past, medicines);
        return Ok(new ConsultationStart(visit, past.Result, medicines.Result, parts.NotLoaded()));
    }

    /// <summary>
    /// The patient's clinical past behind this visit, for the consultation
    /// screen: earlier visits (findings, vitals, prescriptions, tests and their
    /// results), other lab reports, and the allergy / pregnancy banner. Doctor
    /// and Admin only, like gynecology - the counter roles are refused.
    /// </summary>
    [HttpGet("{id:guid}/history")]
    [Authorize(Policy = TenantClaimTypes.ClinicDoctorOrAdminPolicy)]
    public async Task<ActionResult<ClinicalHistory>> History(Guid id, [FromServices] ClinicalHistoryService history)
    {
        var result = await history.ForVisitAsync(id);
        return result is null ? NotFound() : Ok(result);
    }

    /// <summary>
    /// Whether this patient has already paid this doctor inside a live OPD
    /// validity window on <paramref name="date"/> — the day of the visit being
    /// booked, not today. Read-only: it informs the booking screen, and the
    /// booking itself asks again rather than trusting what the screen showed.
    /// </summary>
    [FrontDesk]
    [HttpGet("fee-cover")]
    public async Task<ActionResult<FeeCoverResponse>> FeeCover(
        [FromQuery] Guid patientId, [FromQuery] Guid doctorId, [FromQuery] DateTime date)
    {
        var cover = await opd.FindCoverForBookingAsync(patientId, doctorId, date, fee: 0m);
        // A review inside a paid window costs nothing and keeps the package's
        // consultation for later; only without one is the package offered.
        var package = cover is null ? await opd.FindPackageCoverAsync(patientId, doctorId, date) : null;
        return Ok(new FeeCoverResponse(
            cover is null ? null : new FeeCoverResult(cover.Id, cover.Fee, cover.FeeReceiptNo, cover.FeePaidOn, cover.FreeFollowUpUntil),
            package is null ? null : new PackageCoverResult(package.Id, package.BillNo, package.PackageName, package.BillDate, package.ValidUntil, package.FromLabOrder)));
    }

    [FrontDesk]
    [HttpPost]
    public async Task<ActionResult<Visit>> Book(BookVisitRequest request)
    {
        // Re-checked here rather than trusted from the booking screen: the
        // patient may have been picked before the doctor, or changed after
        // it, and a fee typed back in means the desk decided to charge
        // after all. The client never names the payment a review rides on —
        // the server finds it, so a free visit cannot be claimed.
        var cover = await opd.FindCoverForBookingAsync(
            request.PatientId, request.DoctorId, request.ScheduledOn, request.Fee);

        // The same rule for a package's consultation: used when the fee was
        // left at nothing, never when the desk typed one in.
        var package = cover is null && request.Fee <= 0
            ? await opd.FindPackageCoverAsync(request.PatientId, request.DoctorId, request.ScheduledOn)
            : null;

        var visit = await opd.BookVisitAsync(
            request.PatientId, request.DoctorId, request.ScheduledOn, request.Complaint, request.Fee,
            feeWaivedAgainstVisitId: cover?.Id, package: package);
        return Ok(visit);
    }

    [FrontDesk]
    [HttpPost("{id:guid}/status")]
    public async Task<IActionResult> SetStatus(Guid id, SetStatusRequest request)
    {
        await opd.SetStatusAsync(id, request.Status, request.Reason, User.Identity?.Name);
        return NoContent();
    }

    [FrontDesk]
    [HttpPost("{id:guid}/collect-fee")]
    public async Task<ActionResult<Visit>> CollectFee(Guid id, CollectFeeRequest request)
    {
        var concession = await this.ConcessionAsync(ConcessionBill.Opd, request.Concession, request.ConcessionReason);
        // A review owes nothing, and is refused — see OpdService.CollectFeeAsync.
        var visit = await opd.CollectFeeAsync(id, request.Mode, request.Amount, request.TransactionNo, concession);
        return visit is null ? NotFound() : Ok(visit);
    }

    /// <summary>Saves the consultation. <c>Complete</c> also moves the visit
    /// to Completed, which is what drops its tile out of the waiting column.</summary>
    [HttpPost("{id:guid}/consultation")]
    public async Task<IActionResult> SaveConsultation(Guid id, SaveConsultationRequest request)
    {
        var visit = await opd.GetVisitAsync(id);
        if (visit is null) return NotFound();

        visit.Complaint = NullIfBlank(request.Complaint);
        visit.Diagnosis = NullIfBlank(request.Diagnosis);
        visit.Notes = NullIfBlank(request.Notes);
        visit.CaseNotes = NullIfBlank(request.CaseNotes);
        visit.WeightKg = request.WeightKg;
        visit.BloodPressure = NullIfBlank(request.BloodPressure);
        visit.TemperatureF = request.TemperatureF;
        visit.HeightCm = request.HeightCm;
        visit.HeartRateBpm = request.HeartRateBpm;
        visit.Spo2Percent = request.Spo2Percent;
        visit.Fee = request.Fee;
        visit.FollowUpOn = request.FollowUpOn;

        var items = request.Prescription
            .Where(l => !string.IsNullOrWhiteSpace(l.MedicineName))
            .Select(l => new PrescriptionItem
            {
                ProductId = l.ProductId,
                MedicineName = l.MedicineName.Trim(),
                Dosage = NullIfBlank(l.Dosage),
                Frequency = NullIfBlank(l.Frequency),
                Days = l.Days,
                Quantity = l.Quantity,
                Instructions = NullIfBlank(l.Instructions),
                Form = l.Form,
            })
            .ToList();

        var tests = request.DiagnosticRequests
            .Where(t => !string.IsNullOrWhiteSpace(t.TestName))
            .Select(t => new VisitDiagnosticRequest { TestId = t.TestId, TestName = t.TestName.Trim() })
            .ToList();

        await opd.SaveConsultationAsync(visit, items, tests, request.Complete);
        return NoContent();
    }

    /// <summary>Every visit this patient has ever made — the history panel
    /// on the Patients screen, and where a months-old receipt gets
    /// reprinted from.</summary>
    [FrontDesk]
    [HttpGet("by-patient/{patientId:guid}")]
    public async Task<ActionResult<List<Visit>>> ByPatient(Guid patientId)
        => Ok(await opd.GetPatientHistoryAsync(patientId));
}
