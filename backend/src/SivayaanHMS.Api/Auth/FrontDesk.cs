using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using SivayaanHMS.Api.Documents;
using SivayaanHMS.Core;

namespace SivayaanHMS.Api.Auth;

/// <summary>
/// A Reception login may call this endpoint (on an action) or every endpoint of this
/// controller (on the class). Everything else answers a Reception login with a 403.
///
/// The front desk's work is the OPD queue (booking a visit, the fee, the token's status),
/// Appointments and the patient register, with the receipts and bills that go with them.
/// Mark an endpoint only when one of those screens needs it: an endpoint left unmarked is closed
/// to Reception, so a new endpoint is safe by default. <c>FrontDeskTests</c> lists every marked
/// endpoint, so opening one more is a deliberate change.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class FrontDeskAttribute : Attribute;

/// <summary>Who counts as the front desk, and what it may send.</summary>
public static class FrontDesk
{
    /// <summary>A Reception login: the front desk only.</summary>
    public static bool IsReception(this ClaimsPrincipal user) => user.IsInRole(nameof(UserRole.Reception));

    /// <summary>
    /// The documents the front desk may print and send on WhatsApp: the OPD receipt and
    /// prescription from the queue, and a patient's pharmacy and diagnostics bills from the
    /// register. Not a lab report, an IP bill or a dental receipt.
    /// </summary>
    public static readonly IReadOnlySet<ClinicDocumentKind> Documents = new HashSet<ClinicDocumentKind>
    {
        ClinicDocumentKind.OpdReceipt,
        ClinicDocumentKind.Prescription,
        ClinicDocumentKind.PharmacyBill,
        ClinicDocumentKind.DiagnosticBill,
    };

    /// <summary>The answer to anything else, said in the words the screen shows.</summary>
    public const string Refusal = "A Reception login cannot open this. Ask an Admin.";

    /// <summary>Whether a Reception login may call an endpoint with this metadata.</summary>
    public static bool Opens(IEnumerable<object> endpointMetadata) =>
        endpointMetadata.Any(m => m is FrontDeskAttribute or IAllowAnonymous);
}

/// <summary>
/// Refuses a Reception login every endpoint not marked <see cref="FrontDeskAttribute"/>.
/// Registered for every controller in Program.cs, so no controller can forget it; other roles
/// pass straight through.
/// </summary>
public sealed class FrontDeskFilter : IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        if (!context.HttpContext.User.IsReception()) return;
        if (FrontDesk.Opens(context.ActionDescriptor.EndpointMetadata)) return;
        context.Result = new ObjectResult(FrontDesk.Refusal) { StatusCode = StatusCodes.Status403Forbidden };
    }
}
