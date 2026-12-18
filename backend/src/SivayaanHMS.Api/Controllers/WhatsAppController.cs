using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SivayaanHMS.Api.Documents;
using SivayaanHMS.Api.Auth;

namespace SivayaanHMS.Api.Controllers;

/// <param name="Id">The visit (prescription, OPD receipt), sale, bill, dental payment, admission (IP bill) or IP payment.</param>
public record SendDocumentRequest(ClinicDocumentKind Kind, Guid Id);

/// <summary>
/// The "Send on WhatsApp" buttons: bills, receipts and prescriptions as PDFs.
/// The appointment welcome is on AppointmentsController. Only ids come from the browser; the
/// document is built from what was saved and the number is the one on the
/// patient's record. Reminders have their own endpoint on AppointmentsController.
/// </summary>
[ApiController]
[Authorize]
[Route("api/whatsapp")]
public class WhatsAppController(WhatsAppMessages whatsApp) : ControllerBase
{
    /// <summary>Which WhatsApp buttons to show, and why none are when none are.</summary>
    [FrontDesk]
    [HttpGet("status")]
    public async Task<ActionResult<WhatsAppStatus>> Status() => Ok(await whatsApp.StatusAsync());

    /// <summary>200 with whether it went (and why not) - a refusal by WhatsApp or
    /// SivaCom is an answer, not an error. 409 when the clinic may not send it.</summary>
    [FrontDesk]
    [HttpPost("documents")]
    public async Task<ActionResult<WhatsAppSendResult>> SendDocument(SendDocumentRequest request, CancellationToken ct)
    {
        // The front desk sends what it may print, nothing else.
        if (User.IsReception() && !FrontDesk.Documents.Contains(request.Kind))
            return StatusCode(StatusCodes.Status403Forbidden, FrontDesk.Refusal);

        try
        {
            var result = await whatsApp.SendDocumentAsync(request.Kind, request.Id, User.Identity?.Name, ct);
            return result is null ? NotFound() : Ok(result);
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(ex.Message);
        }
    }
}
