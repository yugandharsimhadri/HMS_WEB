using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SivayaanHMS.Api.Auth;
using SivayaanHMS.Core;
using SivayaanHMS.Data;
using SivayaanHMS.Printing;

namespace SivayaanHMS.Api.Controllers;

public record SaveGynecProfileRequest(
    int? Gravida, int? Para, int? Living, int? Abortions, int? PreviousCaesareans,
    int? MenarcheAge, int? CycleLengthDays, bool? CycleRegular, bool? RhNegative,
    string? Contraception, string? PastHistory, string? Notes);

public record SavePregnancyRequest(DateTime? Lmp, DateTime? ScanEdd, string? RiskNotes);

public record SetMilestoneRequest(string Key, bool Done);

public record SaveAntenatalVisitRequest(
    Guid? Id, DateTime VisitedOn, decimal? WeightKg, string? BloodPressure, decimal? FundalHeightCm,
    int? FetalHeartRate, string? Presentation, bool? Oedema, string? UrineAlbumin, string? UrineSugar,
    decimal? HbGdl, string? Notes, DateTime? NextVisitOn);

/// <summary>
/// Gynecology and antenatal care, for every clinic login. The confidential
/// details (abortions, contraception, past history and notes, risk notes, visit
/// notes, a miscarriage or "other" outcome) are for doctors - the Doctor and
/// Admin roles: for anyone else they are left out of every answer, including
/// the card print, and left untouched by every save. Refused while the clinic
/// has the module switched off.
/// </summary>
[ApiController]
[Authorize]
[Route("api/gynecology")]
public class GynecologyController(GynecologyService gynecology, SettingsService settings) : ControllerBase
{
    /// <summary>Whether this login sees and writes the confidential details.</summary>
    private bool Confidential => User.IsInRole(nameof(UserRole.Doctor)) || User.IsInRole(nameof(UserRole.Admin));

    [HttpGet("patients/{patientId:guid}")]
    public Task<ActionResult<GynecChart>> Chart(Guid patientId) => Run<GynecChart>(async () =>
    {
        var chart = await gynecology.GetChartAsync(patientId, Confidential);
        return chart is null ? NotFound() : Ok(chart);
    });

    [HttpPost("patients/{patientId:guid}/profile")]
    public Task<ActionResult<GynecChart>> SaveProfile(Guid patientId, SaveGynecProfileRequest r) => Run<GynecChart>(async () =>
    {
        await gynecology.SaveProfileAsync(patientId, new GynecProfile
        {
            Gravida = r.Gravida, Para = r.Para, Living = r.Living, Abortions = r.Abortions,
            PreviousCaesareans = r.PreviousCaesareans, MenarcheAge = r.MenarcheAge, CycleLengthDays = r.CycleLengthDays,
            CycleRegular = r.CycleRegular, RhNegative = r.RhNegative,
            Contraception = r.Contraception, PastHistory = r.PastHistory, Notes = r.Notes,
        }, Confidential);
        return Ok(await gynecology.GetChartAsync(patientId, Confidential));
    });

    [HttpPost("patients/{patientId:guid}/pregnancies")]
    public Task<ActionResult<GynecChart>> StartPregnancy(Guid patientId, SavePregnancyRequest r) => Run<GynecChart>(async () =>
    {
        await gynecology.StartPregnancyAsync(patientId, r.Lmp, r.ScanEdd, r.RiskNotes, Confidential);
        return Ok(await gynecology.GetChartAsync(patientId, Confidential));
    });

    [HttpPost("pregnancies/{id:guid}")]
    public Task<ActionResult<GynecChart>> UpdatePregnancy(Guid id, SavePregnancyRequest r) =>
        OnPregnancy(id, () => gynecology.UpdatePregnancyAsync(id, r.Lmp, r.ScanEdd, r.RiskNotes, Confidential));

    [HttpPost("pregnancies/{id:guid}/milestones")]
    public Task<ActionResult<GynecChart>> SetMilestone(Guid id, SetMilestoneRequest r) =>
        OnPregnancy(id, () => gynecology.SetMilestoneAsync(id, r.Key, r.Done));

    [HttpPost("pregnancies/{id:guid}/visits")]
    public Task<ActionResult<GynecChart>> SaveVisit(Guid id, SaveAntenatalVisitRequest r) =>
        OnPregnancy(id, () => gynecology.SaveVisitAsync(id, new AntenatalVisit
        {
            Id = r.Id ?? Guid.Empty, VisitedOn = r.VisitedOn, WeightKg = r.WeightKg, BloodPressure = r.BloodPressure,
            FundalHeightCm = r.FundalHeightCm, FetalHeartRate = r.FetalHeartRate, Presentation = r.Presentation,
            Oedema = r.Oedema, UrineAlbumin = r.UrineAlbumin, UrineSugar = r.UrineSugar, HbGdl = r.HbGdl,
            Notes = r.Notes, NextVisitOn = r.NextVisitOn,
        }, Confidential));

    [HttpPost("pregnancies/{id:guid}/visits/{visitId:guid}/remove")]
    public Task<ActionResult<GynecChart>> DeleteVisit(Guid id, Guid visitId) =>
        OnPregnancy(id, () => gynecology.DeleteVisitAsync(visitId));

    [HttpPost("pregnancies/{id:guid}/outcome")]
    public Task<ActionResult<GynecChart>> RecordOutcome(Guid id, PregnancyOutcomeEntry r) =>
        OnPregnancy(id, () => gynecology.RecordOutcomeAsync(id, r, Confidential));

    [HttpPost("pregnancies/{id:guid}/reopen")]
    public Task<ActionResult<GynecChart>> Reopen(Guid id) =>
        OnPregnancy(id, () => gynecology.ReopenAsync(id, Confidential));

    [HttpPost("pregnancies/{id:guid}/remove")]
    public Task<ActionResult<GynecChart>> DeletePregnancy(Guid id) =>
        OnPregnancy(id, () => gynecology.DeletePregnancyAsync(id, Confidential));

    /// <summary>The antenatal card as a PDF.</summary>
    [HttpGet("pregnancies/{id:guid}/card")]
    public async Task<IActionResult> Card(Guid id)
    {
        if (!(await settings.GetGeneralAsync()).GynecologyEnabled) return Conflict(Off);
        if (await gynecology.PatientOfPregnancyAsync(id) is not { } patientId) return NotFound();
        var chart = await gynecology.GetChartAsync(patientId, Confidential);
        var pregnancy = chart?.Pregnancies.FirstOrDefault(p => p.Id == id);
        if (chart is null || pregnancy is null) return NotFound();

        var pdf = AntenatalCardDocument.Generate(chart, pregnancy,
            await settings.GetClinicAsync(), await settings.GetDocumentThemeAsync());
        Response.Headers.ContentDisposition = $"inline; filename=\"antenatal-card-{chart.PatientNo}.pdf\"";
        return File(pdf, "application/pdf");
    }

    private const string Off = "Gynecology is switched off for this clinic (Settings > Features).";

    private async Task<ActionResult<T>> Run<T>(Func<Task<ActionResult<T>>> action)
    {
        if (!(await settings.GetGeneralAsync()).GynecologyEnabled) return Conflict(Off);
        try
        {
            return await action();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    /// <summary>Runs a change to a pregnancy and answers with the patient's chart as it now stands.</summary>
    private Task<ActionResult<GynecChart>> OnPregnancy(Guid pregnancyId, Func<Task> change) => Run<GynecChart>(async () =>
    {
        if (await gynecology.PatientOfPregnancyAsync(pregnancyId) is not { } patientId) return NotFound();
        await change();
        return Ok(await gynecology.GetChartAsync(patientId, Confidential));
    });
}
