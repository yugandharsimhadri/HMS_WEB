using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SivayaanHMS.Api.Auth;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Api.Controllers;

/// <summary>A supplier import format as the platform console edits it.</summary>
public record SharedImportProfileDto(
    Guid Id, string Name, string? Description, string ColumnMap,
    string DateFormats, string ExpiryFormats, decimal DefaultGstRate, bool IsActive);

/// <summary>
/// The shared masters - lists kept once for every clinic - maintained by the platform admin
/// (the enterprise admin sign-in today; a separate admin portal later, on the same database
/// and the same <see cref="SharedMasterService"/>). Clinics see these rows read-only.
/// See docs/SHARED_MASTERS.md.
/// </summary>
[ApiController]
[Route("api/platform/masters")]
[Authorize(Policy = TenantClaimTypes.PlatformAdminPolicy)]
public class PlatformMastersController(SharedMasterService masters) : ControllerBase
{
    [HttpGet("import-profiles")]
    public async Task<ActionResult<List<SharedImportProfileDto>>> ImportProfiles()
        => Ok((await masters.GetImportProfilesAsync()).Select(ToDto).ToList());

    /// <summary>Adds a format (no id) or changes one.</summary>
    [HttpPost("import-profiles")]
    public async Task<ActionResult<SharedImportProfileDto>> SaveImportProfile([FromBody] SharedImportProfileDto input)
    {
        try
        {
            var saved = await masters.SaveImportProfileAsync(new ImportProfile
            {
                Id = input.Id,
                Name = input.Name ?? "",
                Description = input.Description,
                ColumnMap = input.ColumnMap ?? "",
                DateFormats = input.DateFormats ?? "",
                ExpiryFormats = input.ExpiryFormats ?? "",
                DefaultGstRate = input.DefaultGstRate,
                IsActive = input.IsActive,
            });
            return Ok(ToDto(saved));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    private static SharedImportProfileDto ToDto(ImportProfile p) => new(
        p.Id, p.Name, p.Description, p.ColumnMap, p.DateFormats, p.ExpiryFormats, p.DefaultGstRate, p.IsActive);
}
