using System.Security.Claims;
using Microsoft.AspNetCore.Mvc.Controllers;
using SivayaanHMS.Api.Auth;
using SivayaanHMS.Core;
using SivayaanHMS.Data;
using SivayaanHMS.Data.Enterprise;

namespace SivayaanHMS.Api.Enterprise;

/// <summary>
/// Counts each signed-in clinic user's requests, refusals (400) and server failures (500) for
/// the Enterprise Admin watch. In memory only (see <see cref="EnterpriseWatch"/>); it never
/// changes, delays or fails the request - anything it throws is swallowed. Platform-support
/// and anonymous requests carry no clinic and are not counted, and neither is the waiting-room
/// board, which a TV signed in as a clinic user polls all day.
/// </summary>
public sealed class EnterpriseWatchMiddleware(RequestDelegate next, EnterpriseWatch watch, IClock clock, ILogger<EnterpriseWatchMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext http)
    {
        if (!TryWho(http.User, out var tenantId, out var userId))
        {
            await next(http);
            return;
        }

        try
        {
            await next(http);
        }
        catch (Exception ex)
        {
            // A request the browser gave up on is not the server failing.
            if (ex is not OperationCanceledException) Note(http, tenantId, userId, failed: true);
            throw;
        }
        Note(http, tenantId, userId, failed: false);
    }

    private void Note(HttpContext http, Guid tenantId, Guid userId, bool failed)
    {
        try
        {
            var action = http.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>();
            if (action?.ControllerName == "Display") return;

            var now = clock.Now;
            watch.Saw(tenantId, userId, EnterpriseWatch.DeviceOf(http.Request.Headers.UserAgent), now);

            var status = http.Response.StatusCode;
            WatchIssueKind? kind = failed || status >= 500 ? WatchIssueKind.Failed : status == 400 ? WatchIssueKind.Refused : null;
            if (kind is { } k)
                watch.Issue(tenantId, userId, k, action is null ? "Other" : $"{action.ControllerName}.{action.ActionName}", now);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Enterprise watch: a request was not counted.");
        }
    }

    private static bool TryWho(ClaimsPrincipal user, out Guid tenantId, out Guid userId)
    {
        tenantId = userId = Guid.Empty;
        return user.Identity?.IsAuthenticated == true
            && Guid.TryParse(user.FindFirst(TenantClaimTypes.TenantId)?.Value, out tenantId)
            && Guid.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, out userId);
    }
}
