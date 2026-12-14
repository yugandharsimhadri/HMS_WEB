using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SivayaanHMS.Api.Auth;
using SivayaanHMS.Data;

namespace SivayaanHMS.Api.Controllers;

/// <summary>Turn the waiting-room display on or off, and optionally mint a new key —
/// which makes every address handed out before now a dead end.</summary>
public record SaveWaitingDisplayRequest(bool Enabled, bool Regenerate = false);

/// <summary>
/// Every settings group from the desktop's Settings screen, unchanged:
/// clinic identity and session hours, pharmacy identity and GST/licence,
/// document branding, and the module toggles that decide which nav items
/// even exist. All four groups are exposed here so the web edition has the
/// same configurability as HMS_WPF - an explicit requirement for this port,
/// not an afterthought.
/// </summary>
[ApiController]
[Authorize]
[Route("api/settings")]
public class SettingsController(SettingsService settings) : ControllerBase
{
    [HttpGet("clinic")]
    public async Task<ActionResult<ClinicProfile>> GetClinic() => Ok(await settings.GetClinicAsync());

    [HttpPost("clinic")]
    public async Task<IActionResult> SaveClinic(ClinicProfile profile)
    {
        await settings.SaveClinicAsync(profile);
        return NoContent();
    }

    [HttpGet("pharmacy")]
    public async Task<ActionResult<PharmacyProfile>> GetPharmacy() => Ok(await settings.GetPharmacyAsync());

    [HttpPost("pharmacy")]
    public async Task<IActionResult> SavePharmacy(PharmacyProfile profile)
    {
        await settings.SavePharmacyAsync(profile);
        return NoContent();
    }

    [HttpGet("document-theme")]
    public async Task<ActionResult<DocumentTheme>> GetDocumentTheme() => Ok(await settings.GetDocumentThemeAsync());

    [HttpPost("document-theme")]
    public async Task<IActionResult> SaveDocumentTheme(DocumentTheme theme)
    {
        await settings.SaveDocumentThemeAsync(theme);
        return NoContent();
    }

    [HttpGet("general")]
    public async Task<ActionResult<GeneralSettings>> GetGeneral() => Ok(await settings.GetGeneralAsync());

    [HttpPost("general")]
    public async Task<IActionResult> SaveGeneral(GeneralSettings general)
    {
        try
        {
            await settings.SaveGeneralAsync(general);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    /// <summary>
    /// The waiting-room display's switch and key. Admin only, unlike the rest of
    /// this controller: the key is what lets a device with no sign-in at all show
    /// this clinic's queue, so handing it out is the Admin's decision, not the
    /// front desk's.
    /// </summary>
    [HttpGet("waiting-display")]
    [Authorize(Policy = TenantClaimTypes.ClinicAdminPolicy)]
    public async Task<ActionResult<WaitingDisplaySettings>> GetWaitingDisplay()
        => Ok(await settings.GetWaitingDisplayAsync());

    [HttpPost("waiting-display")]
    [Authorize(Policy = TenantClaimTypes.ClinicAdminPolicy)]
    public async Task<ActionResult<WaitingDisplaySettings>> SaveWaitingDisplay(SaveWaitingDisplayRequest request)
        => Ok(await settings.SaveWaitingDisplayAsync(request.Enabled, request.Regenerate));
}
