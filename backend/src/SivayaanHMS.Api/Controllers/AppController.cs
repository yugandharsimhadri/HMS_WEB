using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SivayaanHMS.Api.Documents;
using SivayaanHMS.Core;
using SivayaanHMS.Data;
using SivayaanHMS.Api.Auth;
using SivayaanHMS.Data.Enterprise;

namespace SivayaanHMS.Api.Controllers;

/// <summary>What every screen needs to know about the clinic, read once on signing in.
/// A part that could not be read is null and named in <see cref="NotLoaded"/>.</summary>
public record AppStart(
    GeneralSettings? General, WhatsAppStatus? WhatsApp, ClinicProfile? Clinic, DocumentTheme? DocumentTheme,
    PharmacyProfile? Pharmacy, List<Doctor>? Doctors, FestiveToday? Festive, IReadOnlyList<string> NotLoaded);

/// <summary>The one call the application makes when somebody signs in, in place of six.</summary>
[ApiController]
[FrontDesk]
[Authorize]
[Route("api/app")]
public class AppController(
    SettingsService settings, WhatsAppMessages whatsApp, OpdService opd, FestiveCalendar festive, ICurrentTenantContext tenant,
    ILogger<AppController> logger) : ControllerBase
{
    [HttpGet("start")]
    public async Task<ActionResult<AppStart>> Start()
    {
        using var parts = new ScreenParts(logger);
        var general = parts.ReadAsync("general", async () => (GeneralSettings?)await settings.GetGeneralAsync());
        var status = parts.ReadAsync("whatsApp", async () => (WhatsAppStatus?)await whatsApp.StatusAsync());
        var clinic = parts.ReadAsync("clinic", async () => (ClinicProfile?)await settings.GetClinicAsync());
        var theme = parts.ReadAsync("documentTheme", async () => (DocumentTheme?)await settings.GetDocumentThemeAsync());
        var pharmacy = parts.ReadAsync("pharmacy", async () => (PharmacyProfile?)await settings.GetPharmacyAsync());
        var doctors = parts.ReadAsync("doctors", async () => (List<Doctor>?)await opd.GetDoctorsAsync());
        var today = parts.ReadAsync("festive", async () => (FestiveToday?)await FestiveTodayAsync());
        await Task.WhenAll(general, status, clinic, theme, pharmacy, doctors, today);
        return Ok(new AppStart(general.Result, status.Result, clinic.Result, theme.Result, pharmacy.Result, doctors.Result,
            today.Result, parts.NotLoaded()));
    }

    /// <summary>The festive theme this clinic shows today - its kind and greeting, or none. Support
    /// schedules it; the clinic's "Festive decorations" setting can switch it off.</summary>
    [HttpGet("festive")]
    public async Task<ActionResult<FestiveToday>> Festive() => Ok(await FestiveTodayAsync());

    private async Task<FestiveToday> FestiveTodayAsync()
        => await festive.TodayAsync(tenant.TenantId, (await settings.GetGeneralAsync()).FestiveDecorations, HttpContext.RequestAborted);
}
