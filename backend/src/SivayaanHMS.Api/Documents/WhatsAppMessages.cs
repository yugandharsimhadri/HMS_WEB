using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SivayaanHMS.Core;
using SivayaanHMS.Data;
using SivayaanHMS.Data.Messaging;

namespace SivayaanHMS.Api.Documents;

/// <summary>
/// What the WhatsApp buttons may do for this clinic. <c>Available</c> is the
/// platform half (solution and clinic switched on by platform support); the
/// three below it are the clinic's own choices in Settings, already combined
/// with it - a button shows only when its flag here is true.
/// </summary>
public sealed record WhatsAppStatus(
    bool Available, string? Reason, bool Bills, bool Prescriptions, bool Reminders, bool LogOnly);

/// <summary>What happened to one message; <c>Message</c> is worded for the screen.</summary>
public sealed record WhatsAppSendResult(bool Sent, string Message);

/// <summary>
/// Bills, receipts and prescriptions as PDFs on WhatsApp, and general messages
/// typed by staff. Two switches must be on for any of it: WhatsApp for the
/// clinic (platform support, which pays per message) and, for documents, the
/// clinic's own choice in Settings - bills and prescriptions separately.
///
/// Templates (approved in WhatsApp Manager):
///   bill / prescription - Document header (the PDF) and "Hello {{name}}, Thanks for visiting. Please find the bill." / "...the Prescription."
///   common              - "Hello {{1}}, {{2}} Thank you, Sivayaan Technologies."
/// </summary>
public sealed class WhatsAppMessages(
    ClinicDocuments documents,
    SettingsService settings,
    IDbContextFactory<AppDbContext> factory,
    ICurrentTenantContext tenantContext,
    IMessageSender sender,
    IClock clock,
    IOptions<MessagingOptions> messagingOptions,
    IOptions<SivaComOptions> sivaComOptions,
    IOptions<WhatsAppOptions> whatsAppOptions,
    ILogger<WhatsAppMessages> logger)
{
    /// <summary>WhatsApp's limit on one template value, and SivaCom's.</summary>
    public const int MaxMessageLength = 200;

    public async Task<WhatsAppStatus> StatusAsync()
    {
        var reason = PlatformReason(await TenantAsync());
        var general = await settings.GetGeneralAsync();
        var on = reason is null;
        return new(on, reason, on && general.WhatsAppBills, on && general.WhatsAppPrescriptions, on && general.WhatsAppReminders,
            !sivaComOptions.Value.Enabled && !whatsAppOptions.Value.IsConfigured);
    }

    /// <summary>Sends a bill, receipt or prescription to the patient it belongs to.</summary>
    /// <exception cref="InvalidOperationException">Not allowed for this clinic, or nothing to send; the message says which.</exception>
    /// <returns>Null when the record does not exist.</returns>
    public Task<WhatsAppSendResult?> SendDocumentAsync(ClinicDocumentKind kind, Guid id, string? sentBy, CancellationToken ct = default) =>
        Refusals($"{kind} {id}", sentBy, () => SendDocumentCoreAsync(kind, id, sentBy, ct));

    private async Task<WhatsAppSendResult?> SendDocumentCoreAsync(ClinicDocumentKind kind, Guid id, string? sentBy, CancellationToken ct)
    {
        var tenant = await TenantAsync();
        if (PlatformReason(tenant) is { } why) throw new InvalidOperationException(why);

        var prescription = ClinicDocuments.IsPrescription(kind);
        var general = await settings.GetGeneralAsync();
        if (prescription ? !general.WhatsAppPrescriptions : !general.WhatsAppBills)
            throw new InvalidOperationException(prescription
                ? "Prescriptions on WhatsApp are switched off for this clinic (Settings > Features)."
                : "Bills on WhatsApp are switched off for this clinic (Settings > Features).");

        var document = await documents.RenderAsync(kind, id);
        if (document is null) return null;
        if (document.PatientId is not { } patientId)
            throw new InvalidOperationException("This bill is not for a registered patient, so there is no number to send it to.");

        var patient = await PatientAsync(patientId);
        if (patient is null) return null;
        if (string.IsNullOrWhiteSpace(patient.Phone))
            throw new InvalidOperationException($"{patient.Name} has no phone number on file.");

        var purpose = prescription ? MessagePurpose.Prescription : MessagePurpose.Bill;
        var name = Clean(patient.Name);
        var text = prescription
            ? $"Hello {name}, Thanks for visiting. Please find the Prescription. [{document.FileName}]"
            : $"Hello {name}, Thanks for visiting. Please find the bill. [{document.FileName}]";
        var message = new OutboundMessage(purpose, text, [name]) { Document = new MessageDocument(document.FileName, document.Pdf) };

        var result = await SendAsync(tenant!, $"{kind}|{id:N}", $"{kind} {document.FileName} ({document.Pdf.Length / 1024} KB)",
            patient.Phone, message, sentBy, ct);
        return result.Sent
            ? new(true, $"{(prescription ? "Prescription" : "Bill")} sent to {patient.Name} on WhatsApp.")
            : result;
    }

    /// <summary>A general message to one patient, on the common template.</summary>
    /// <returns>Null when the patient does not exist.</returns>
    public Task<WhatsAppSendResult?> SendCommonAsync(Guid patientId, string text, string? sentBy, CancellationToken ct = default) =>
        Refusals($"general message to patient {patientId}", sentBy, () => SendCommonCoreAsync(patientId, text, sentBy, ct));

    /// <summary>A send refused before it reached SivaCom or WhatsApp (switched off, no phone, nothing to send)
    /// is a line in the messages log too, so "why did it not go?" is answered there.</summary>
    private async Task<WhatsAppSendResult?> Refusals(string what, string? sentBy, Func<Task<WhatsAppSendResult?>> send)
    {
        try
        {
            var result = await send();
            if (result is null) logger.LogWarning("WhatsApp {What:l} by {User:l}: NOT SENT - not found in this clinic", what, sentBy ?? "-");
            return result;
        }
        catch (InvalidOperationException ex)
        {
            logger.LogWarning("WhatsApp {What:l} by {User:l}: NOT SENT - {Reason:l}", what, sentBy ?? "-", ex.Message);
            throw;
        }
    }

    private async Task<WhatsAppSendResult?> SendCommonCoreAsync(Guid patientId, string text, string? sentBy, CancellationToken ct)
    {
        var tenant = await TenantAsync();
        if (PlatformReason(tenant) is { } why) throw new InvalidOperationException(why);

        var body = Clean(text);
        if (body.Length == 0) throw new InvalidOperationException("Type the message to send.");
        if (body.Length > MaxMessageLength)
            throw new InvalidOperationException($"Keep the message to {MaxMessageLength} characters - it is {body.Length}.");

        var patient = await PatientAsync(patientId);
        if (patient is null) return null;
        if (string.IsNullOrWhiteSpace(patient.Phone))
            throw new InvalidOperationException($"{patient.Name} has no phone number on file.");

        var name = Clean(patient.Name);
        var message = new OutboundMessage(MessagePurpose.Common,
            $"Hello {name}, {body} Thank you, Sivayaan Technologies.", [name, body]);

        var result = await SendAsync(tenant!, $"common|{patientId:N}|{body}", $"general message ({body.Length} characters)",
            patient.Phone, message, sentBy, ct);
        return result.Sent ? new(true, $"Message sent to {patient.Name} on WhatsApp.") : result;
    }

    /// <summary>
    /// One message through whichever sender is configured. The reference is
    /// unique to this press of the button (to the second), so a double click
    /// is one message at SivaCom but sending again later is a new one.
    /// </summary>
    /// <remarks>
    /// One line in the messages log per send, to answer "did it go?": what,
    /// to which number (masked), by whom, and how it went - with SivaCom's
    /// message id, which SivaCom's own messages log and dashboard follow to
    /// accepted / delivered / read / failed. In log-only mode (no SivaCom, no
    /// WhatsApp settings) it says plainly that nothing was delivered.
    /// </remarks>
    private async Task<WhatsAppSendResult> SendAsync(
        Tenant tenant, string what, string label, string phone, OutboundMessage message, string? sentBy, CancellationToken ct)
    {
        var reference = message.Purpose.ToString().ToLowerInvariant() + "-" + Convert.ToHexStringLower(SHA256.HashData(
            Encoding.UTF8.GetBytes($"{tenant.Id:N}|{what}|{clock.Now:yyyyMMddHHmmss}")))[..32];
        var answer = (await sender.SendBatchAsync([new BatchMessage(reference, phone, message)], ct)).Single();

        if (answer.Sent)
            logger.LogInformation("WhatsApp {What:l} to {Phone:l} for clinic {Clinic:l} by {User:l}: {Outcome:l} [{Reference:l}]",
                label, ResetLogText.Mask(phone), tenant.Slug, sentBy ?? "-", Transport(answer), reference);
        else
            logger.LogWarning("WhatsApp {What:l} to {Phone:l} for clinic {Clinic:l} by {User:l}: NOT SENT - {Reason:l} [{Reference:l}]",
                label, ResetLogText.Mask(phone), tenant.Slug, sentBy ?? "-", answer.Error ?? "no reason given", reference);
        return new(answer.Sent, answer.Sent ? "Sent." : answer.Error ?? "Not sent.");
    }

    private string Transport(BatchMessageResult answer) =>
        answer.MessageId is { } id ? $"queued at SivaCom as message {id}"
        : sivaComOptions.Value.Enabled ? "queued at SivaCom"
        : whatsAppOptions.Value.IsConfigured ? "accepted by WhatsApp"
        : "written to the log only, NOT delivered (no SivaCom and no WhatsApp settings)";

    private string? PlatformReason(Tenant? tenant) =>
        tenant is null ? "This clinic could not be found."
        : !messagingOptions.Value.WhatsAppEnabled ? "WhatsApp messaging is switched off for this installation."
        : !tenant.WhatsAppEnabled ? "WhatsApp messages are not enabled for this clinic. Platform support can switch them on."
        : null;

    private async Task<Tenant?> TenantAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantContext.TenantId);
    }

    private async Task<Patient?> PatientAsync(Guid id)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
    }

    /// <summary>WhatsApp refuses a template value with a newline, a tab or more than four spaces in a row.</summary>
    private static string Clean(string? s) => Regex.Replace(s ?? "", @"\s+", " ").Trim();
}
