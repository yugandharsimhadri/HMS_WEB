using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Api.Controllers;

public record SetToothRequest(string Tooth, DentalToothCondition? Condition, string? Note);

public record SaveMedicalHistoryRequest(List<string> Conditions, string? Notes);

public record PlanLineRequest(Guid? Id, Guid? ProcedureId, string? Teeth, decimal Price, string? Notes, string? Name = null);

public record SavePlanRequest(Guid PatientId, Guid DoctorId, string? Title, string? Notes, List<PlanLineRequest> Items);

public record SetPlanStatusRequest(DentalPlanStatus Status);

public record StartPlanItemsRequest(List<Guid> ItemIds, bool Together = false);

public record SaveLabWorkRequest(
    Guid PatientId, Guid? CaseId, string LabName, string WorkType, string? Teeth, string? Shade, string? Material,
    DateTime? SentOn, DateTime? DueOn, decimal LabCost, string? Notes);

public record SetLabStatusRequest(DentalLabStatus Status, string? Reason = null);

/// <summary>Why something is being cancelled - every cancellation says, for the audit log.</summary>
public record CancelReasonRequest(string? Reason);

/// <summary>Pathology tests a dentist orders: single tests, a panel (lab package), or both.
/// The case is the one the charge goes on.</summary>
public record OrderLabTestsRequest(Guid PatientId, Guid CaseId, Guid? DoctorId, List<Guid>? ReportIds, Guid? PackageId, string? Remarks);

/// <summary>A picture sent as base64 inside the JSON - an X-ray is one file of a few MB at
/// most, and this keeps every call on the one JSON client.</summary>
public record XrayImageRequest(string ContentType, string FileName, string DataBase64);

public record AddXrayRequest(
    Guid PatientId, Guid? CaseId, DentalXrayType Type, string? Teeth, DateTime? TakenOn, string? Findings,
    decimal Charge, XrayImageRequest? Image);

/// <summary>The medical alert as the screen reads it, with the patient's allergies beside it.</summary>
public record MedicalHistoryDto(List<string> Conditions, string? Notes, string? Allergies, DateTime? UpdatedOn, string? UpdatedBy);

/// <summary>
/// The dental records around the cases: tooth chart, medical alerts, treatment plans, lab
/// work and X-rays. Cases themselves are in <see cref="DentistController"/>.
/// </summary>
[ApiController]
[Authorize]
[Route("api/dentist")]
public class DentalRecordsController(DentalRecordsService records, IDbContextFactory<AppDbContext> factory) : ControllerBase
{
    // ── Tooth chart ─────────────────────────────────────────────────────────

    [HttpGet("patients/{patientId:guid}/chart")]
    public async Task<List<DentalToothRecord>> Chart(Guid patientId) => await records.GetChartAsync(patientId);

    [HttpPost("patients/{patientId:guid}/chart")]
    public Task<IActionResult> SetTooth(Guid patientId, SetToothRequest request)
        => Run(async () => { await records.SetToothAsync(patientId, request.Tooth, request.Condition, request.Note); return NoContent(); });

    // ── Medical alerts ──────────────────────────────────────────────────────

    [HttpGet("medical-conditions")]
    public IReadOnlyList<string> MedicalConditions() => DentalRecordsService.MedicalConditions;

    [HttpGet("patients/{patientId:guid}/medical-history")]
    public async Task<ActionResult<MedicalHistoryDto>> MedicalHistory(Guid patientId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var patient = await db.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.Id == patientId);
        if (patient is null) return NotFound();
        var history = await records.GetMedicalHistoryAsync(patientId);
        return new MedicalHistoryDto(
            history?.Conditions.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList() ?? [],
            history?.Notes, patient.Allergies, history?.UpdatedOn, history?.UpdatedBy);
    }

    [HttpPost("patients/{patientId:guid}/medical-history")]
    public Task<IActionResult> SaveMedicalHistory(Guid patientId, SaveMedicalHistoryRequest request)
        => Run(async () =>
        {
            await records.SaveMedicalHistoryAsync(patientId, request.Conditions, request.Notes, User.Identity?.Name);
            return NoContent();
        });

    // ── Treatment plans ─────────────────────────────────────────────────────

    [HttpGet("patients/{patientId:guid}/plans")]
    public async Task<List<DentalTreatmentPlan>> Plans(Guid patientId) => await records.GetPlansAsync(patientId);

    [HttpPost("plans")]
    public Task<IActionResult> CreatePlan(SavePlanRequest request) => SavePlan(null, request);

    [HttpPut("plans/{id:guid}")]
    public Task<IActionResult> UpdatePlan(Guid id, SavePlanRequest request) => SavePlan(id, request);

    private Task<IActionResult> SavePlan(Guid? id, SavePlanRequest request)
        => Run(async () => Ok(await records.SavePlanAsync(
            id, request.PatientId, request.DoctorId, request.Title, request.Notes,
            request.Items.Select(i => new DentalRecordsService.PlanLine(i.Id, i.ProcedureId, i.Teeth, i.Price, i.Notes, i.Name)).ToList())));

    [HttpPost("plans/{id:guid}/status")]
    public Task<IActionResult> SetPlanStatus(Guid id, SetPlanStatusRequest request)
        => Run(async () => { await records.SetPlanStatusAsync(id, request.Status); return NoContent(); });

    [HttpPost("plans/{id:guid}/start")]
    public Task<IActionResult> StartPlanItems(Guid id, StartPlanItemsRequest request)
        => Run(async () => Ok(await records.StartPlanItemsAsync(id, request.ItemIds, request.Together)));

    // ── Lab work ────────────────────────────────────────────────────────────

    [HttpGet("patients/{patientId:guid}/lab-work")]
    public async Task<List<DentalLabWork>> LabWork(Guid patientId) => await records.GetLabWorkAsync(patientId);

    [HttpGet("lab-work/pending")]
    public async Task<List<DentalLabWork>> PendingLabWork() => await records.GetPendingLabWorkAsync();

    [HttpGet("lab-names")]
    public async Task<List<string>> LabNames() => await records.GetLabNamesAsync();

    [HttpPost("lab-work")]
    public Task<IActionResult> CreateLabWork(SaveLabWorkRequest request) => SaveLabWork(Guid.Empty, request);

    [HttpPut("lab-work/{id:guid}")]
    public Task<IActionResult> UpdateLabWork(Guid id, SaveLabWorkRequest request) => SaveLabWork(id, request);

    private Task<IActionResult> SaveLabWork(Guid id, SaveLabWorkRequest r)
        => Run(async () => Ok(await records.SaveLabWorkAsync(new DentalLabWork
        {
            Id = id, PatientId = r.PatientId, CaseId = r.CaseId, LabName = r.LabName ?? "", WorkType = r.WorkType ?? "",
            Teeth = r.Teeth, Shade = r.Shade, Material = r.Material, SentOn = r.SentOn ?? default, DueOn = r.DueOn,
            LabCost = r.LabCost, Notes = r.Notes,
        })));

    [HttpPost("lab-work/{id:guid}/status")]
    public Task<IActionResult> SetLabStatus(Guid id, SetLabStatusRequest request)
        => Run(async () => Ok(await records.SetLabStatusAsync(id, request.Status, request.Reason, User.Identity?.Name)));

    // ── Lab tests (Pathology Lab) ───────────────────────────────────────────

    [HttpGet("patients/{patientId:guid}/lab-tests")]
    public async Task<List<LabOrder>> LabTests(Guid patientId) => await records.GetLabTestsAsync(patientId);

    [HttpPost("lab-tests")]
    public Task<IActionResult> OrderLabTests(OrderLabTestsRequest r)
        => Run(async () => Ok(await records.OrderLabTestsAsync(r.PatientId, r.CaseId, r.DoctorId, r.ReportIds ?? [], r.PackageId, r.Remarks)));

    [HttpPost("patients/{patientId:guid}/lab-tests/seen")]
    public async Task<IActionResult> LabTestsSeen(Guid patientId)
    {
        await records.MarkLabResultsSeenAsync(patientId);
        return NoContent();
    }

    [HttpPost("lab-tests/{id:guid}/cancel")]
    public Task<IActionResult> CancelLabTests(Guid id, CancelReasonRequest request)
        => Run(async () => { await records.CancelLabTestsAsync(id, request.Reason, User.Identity?.Name); return NoContent(); });

    // ── X-rays ──────────────────────────────────────────────────────────────

    [HttpGet("patients/{patientId:guid}/xrays")]
    public async Task<List<DentalXray>> Xrays(Guid patientId) => await records.GetXraysAsync(patientId);

    [HttpPost("xrays")]
    [RequestSizeLimit(16 * 1024 * 1024)]
    public Task<IActionResult> AddXray(AddXrayRequest r)
        => Run(async () =>
        {
            var image = Decode(r.Image);
            return Ok(await records.AddXrayAsync(new DentalXray
            {
                PatientId = r.PatientId, CaseId = r.CaseId, Type = r.Type, Teeth = r.Teeth,
                TakenOn = r.TakenOn ?? default, Findings = r.Findings, Charge = r.Charge,
            }, image, r.Image?.ContentType, r.Image?.FileName));
        });

    [HttpPost("xrays/{id:guid}/image")]
    [RequestSizeLimit(16 * 1024 * 1024)]
    public Task<IActionResult> SetXrayImage(Guid id, XrayImageRequest request)
        => Run(async () => Ok(await records.SetXrayImageAsync(id, Decode(request)!, request.ContentType, request.FileName)));

    [HttpGet("xrays/{id:guid}/image")]
    public async Task<IActionResult> XrayImage(Guid id)
    {
        var image = await records.GetXrayImageAsync(id);
        if (image is null) return NotFound();
        Response.Headers.CacheControl = "private, no-store";
        return File(image.Value.Data, image.Value.ContentType);
    }

    [HttpPost("xrays/{id:guid}/remove")]
    public Task<IActionResult> RemoveXray(Guid id)
        => Run(async () => { await records.DeleteXrayAsync(id); return NoContent(); });

    private static byte[]? Decode(XrayImageRequest? image)
    {
        if (image is null) return null;
        try
        {
            // A data URL ("data:image/png;base64,....") is accepted as well as bare base64.
            var data = image.DataBase64;
            var comma = data.IndexOf(',');
            if (data.StartsWith("data:", StringComparison.Ordinal) && comma > 0) data = data[(comma + 1)..];
            return Convert.FromBase64String(data);
        }
        catch (FormatException)
        {
            throw new InvalidOperationException("The picture could not be read.");
        }
    }

    private async Task<IActionResult> Run(Func<Task<IActionResult>> action)
    {
        try { return await action(); }
        catch (InvalidOperationException ex) { return BadRequest(ex.Message); }
    }
}
