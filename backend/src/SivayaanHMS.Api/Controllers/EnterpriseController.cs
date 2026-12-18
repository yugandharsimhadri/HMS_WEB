using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SivayaanHMS.Api.Auth;
using SivayaanHMS.Data.Enterprise;

namespace SivayaanHMS.Api.Controllers;

/// <summary>
/// The Enterprise Admin's watch over every clinic: health, people, records, refusals and
/// onboarding, over 4 hours to 30 days. Platform support only, like the rest of the console,
/// and like it never a patient, a bill or a prescription - counts and times.
/// </summary>
[ApiController]
[Route("api/platform")]
[Authorize(Policy = TenantClaimTypes.PlatformAdminPolicy)]
public class EnterpriseController(EnterpriseHealthService health, FestiveThemeService themes) : ControllerBase
{
    /// <summary>Every clinic's health, worst first. <paramref name="window"/> is 4h, 24h, 7d or 30d.</summary>
    [HttpGet("health")]
    public async Task<ActionResult<HealthBoard>> Health([FromQuery] string? window, CancellationToken ct)
        => Ok(await health.BoardAsync(window, ct));

    /// <summary>One clinic: its activity, onboarding, each user's timeline and what happened.</summary>
    [HttpGet("clinics/{tenantId:guid}/watch")]
    public async Task<ActionResult<ClinicWatch>> Watch(Guid tenantId, [FromQuery] string? window, CancellationToken ct)
        => Ok(await health.ClinicAsync(tenantId, window, ct));

    /// <summary>The festive themes - Christmas, Sankranthi - with their dates and clinics.</summary>
    [HttpGet("themes")]
    public async Task<ActionResult<IReadOnlyList<FestiveThemeView>>> Themes(CancellationToken ct)
        => Ok(await themes.GetAsync(ct));

    /// <summary>Changes one festive theme: on or off, its days, greeting and which clinics see it.</summary>
    [HttpPut("themes/{kind}")]
    public async Task<ActionResult<FestiveThemeView>> SaveTheme(SivayaanHMS.Core.FestiveKind kind, FestiveThemeEdit edit, CancellationToken ct)
        => Ok(await themes.SaveAsync(kind, edit, User.Identity?.Name, ct));
}
