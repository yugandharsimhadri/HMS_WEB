using Microsoft.AspNetCore.Mvc;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Api;

/// <summary>
/// Turns a counter's concession into a <see cref="ConcessionGrant"/>: the amount and reason
/// it typed, the signed-in user (who gave it), whether they are an Admin (who may go past
/// the limit), and the limit Settings has for this kind of bill. Every bill's controller
/// goes through here, so the limit is read the same way at every counter.
/// </summary>
public static class ConcessionAccess
{
    public static async Task<ConcessionGrant> ConcessionAsync(
        this ControllerBase controller, ConcessionBill bill, decimal amount, string? reason)
    {
        var settings = controller.HttpContext.RequestServices.GetRequiredService<SettingsService>();
        var general = await settings.GetGeneralAsync();
        var user = controller.User;
        return new ConcessionGrant(
            bill, amount, reason,
            user.Identity?.Name,
            user.IsInRole(nameof(UserRole.Admin)),
            general.ConcessionMaxPercent(bill));
    }
}
