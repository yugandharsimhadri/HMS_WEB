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
/// <param name="Welcome">The welcome goes out by itself when an appointment is booked.
/// Without it the desk can still send it with a click while <c>Available</c>.</param>
public sealed record WhatsAppStatus(
    bool Available, string? Reason, bool Bills, bool Prescriptions, bool Reminders, bool LogOnly, bool Welcome = false);

/// <summary>What happened to one message; <c>Message</c> is worded for the screen.</summary>
public sealed record WhatsAppSendResult(bool Sent, string Message);

/// <summary>
/// Bills, receipts and prescriptions as PDFs on WhatsApp, and the welcome for
/// a booked appointment. Two switches must be on for any of it: WhatsApp for
/// the clinic (platform support, which pays per message) and, for documents,
/// the clinic's own choice in Settings - bills and prescriptions separately.
///
/// Templates (approved in WhatsApp Manager):
///   hms_bill_generated / hms_prescription_ready - Document header (the PDF); see <see cref="Bill"/> and <see cref="Prescription"/>.
///   common              - "Hello {{1}}, {{2}} Thank you, Sivayaan Technologies." The welcome, worded
///                         here and never typed by staff: free text on a template is how a
///                         clinic's number gets reported and its quality rating dropped.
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
            !sivaComOptions.Value.Enabled && !whatsAppOptions.Value.IsConfigured, on && general.WhatsAppWelcome);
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

        var from = document.FromPharmacy
            ? await ClinicContact.ForPharmacyAsync(settings, tenant!.ClinicName)
            : await ClinicContact.ForClinicAsync(settings, tenant!.ClinicName);
        var message = (prescription ? Prescription(patient.Name, from, document) : Bill(patient.Name, from, document))
            with { Document = new MessageDocument(document.FileName, document.Pdf) };

        var result = await SendAsync(tenant!, $"{kind}|{id:N}", $"{kind} {document.FileName} ({document.Pdf.Length / 1024} KB)",
            patient.Phone, message, sentBy, ct);
        return result.Sent
            ? new(true, $"{(prescription ? "Prescription" : "Bill")} sent to {patient.Name} on WhatsApp.")
            : result;
    }

    /// <summary>
    /// hms_prescription_ready, the PDF in its header: "Hello {{patient_name}}, your prescription
    /// from your visit to {{hospital_name}} on {{visit_date}} with {{doctor_name}} is ready.
    /// Please collect it at the pharmacy or call {{phone_number}} for help."
    /// </summary>
    public static OutboundMessage Prescription(string patientName, ClinicContact from, RenderedDocument document)
    {
        var name = TemplateValues.Text(patientName);
        var hospital = TemplateValues.Hospital(from);
        var date = TemplateValues.Date(document.Date ?? DateTime.Today);
        var doctor = TemplateValues.Doctor(document.DoctorName);
        var phone = TemplateValues.Phone(from);
        return new OutboundMessage(MessagePurpose.Prescription,
            $"Hello {name}, your prescription from your visit to {hospital} on {date} with {doctor} is ready. " +
            $"Please collect it at the pharmacy or call {phone} for help. [{document.FileName}]",
            [name, hospital, date, doctor, phone]);
    }

    /// <summary>
    /// hms_bill_generated, the PDF in its header: "Hello {{patient_name}}, bill {{bill_number}}
    /// dated {{bill_date}} has been generated at {{hospital_name}}. The amount is Rs. {{amount}}.
    /// Please contact the billing desk on {{phone_number}} for any questions."
    /// Every bill and receipt goes on this one template.
    /// </summary>
    public static OutboundMessage Bill(string patientName, ClinicContact from, RenderedDocument document)
    {
        var name = TemplateValues.Text(patientName);
        var number = TemplateValues.Text(document.Number, Path.GetFileNameWithoutExtension(document.FileName));
        var date = TemplateValues.Date(document.Date ?? DateTime.Today);
        var hospital = TemplateValues.Hospital(from);
        var amount = TemplateValues.Amount(document.Amount ?? 0m);
        var phone = TemplateValues.Phone(from);
        return new OutboundMessage(MessagePurpose.Bill,
            $"Hello {name}, bill {number} dated {date} has been generated at {hospital}. The amount is Rs. {amount}. " +
            $"Please contact the billing desk on {phone} for any questions. [{document.FileName}]",
            [name, number, date, hospital, amount, phone]);
    }

    /// <summary>
    /// The welcome for a booked appointment, on the common template:
    /// "Hello {name}, Welcome to {clinic}. Your appointment with {doctor} is
    /// booked for {day} at {time}. Thank you, Sivayaan Technologies."
    /// </summary>
    /// <returns>Null when the appointment does not exist.</returns>
    public Task<WhatsAppSendResult?> SendWelcomeAsync(Guid appointmentId, string? sentBy, CancellationToken ct = default) =>
        Refusals($"welcome for appointment {appointmentId}", sentBy, () => SendWelcomeCoreAsync(appointmentId, sentBy, ct));

    /// <summary>
    /// The automatic welcome right after booking, when the clinic has it on
    /// (Settings > Features). Never throws: the appointment is booked whatever
    /// happens to the message. Null when it is not on for this clinic.
    /// </summary>
    public async Task<WhatsAppSendResult?> SendWelcomeOnBookingAsync(Guid appointmentId, string? sentBy, CancellationToken ct = default)
    {
        try
        {
            if (!(await StatusAsync()).Welcome) return null;
            return await SendWelcomeAsync(appointmentId, sentBy, ct);
        }
        catch (InvalidOperationException ex)
        {
            return new(false, ex.Message);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "WhatsApp welcome for appointment {Appointment} failed", appointmentId);
            return new(false, "The WhatsApp welcome could not be sent.");
        }
    }

    private async Task<WhatsAppSendResult?> SendWelcomeCoreAsync(Guid appointmentId, string? sentBy, CancellationToken ct)
    {
        var tenant = await TenantAsync();
        if (PlatformReason(tenant) is { } why) throw new InvalidOperationException(why);

        await using var db = await factory.CreateDbContextAsync();
        var appointment = await db.Appointments.FirstOrDefaultAsync(a => a.Id == appointmentId);
        if (appointment is null) return null;
        if (appointment.Status is AppointmentStatus.Cancelled or AppointmentStatus.Rescheduled)
            throw new InvalidOperationException($"This appointment is {appointment.Status.ToString().ToLowerInvariant()}; there is nothing to welcome the patient to.");

        // The patient as on file now, not as when the appointment was made.
        var patient = await db.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.Id == appointment.PatientId);
        if (patient is null) return null;
        if (string.IsNullOrWhiteSpace(patient.Phone))
            throw new InvalidOperationException($"{patient.Name} has no phone number on file.");

        var message = Welcome(patient.Name, await ClinicNameAsync(tenant!), appointment.DoctorName, appointment.ScheduledOn);
        var result = await SendAsync(tenant!, $"welcome|{appointmentId:N}", $"welcome for {appointment.AppointmentNo}",
            patient.Phone, message, sentBy, ct);
        if (!result.Sent) return result;

        appointment.WelcomeSentAt = clock.Now;
        await db.SaveChangesAsync(ct);
        return new(true, $"Welcome sent to {patient.Name} on WhatsApp.");
    }

    /// <summary>
    /// The two values of the common template for a welcome, and the sentence
    /// whole for the log. Public and static so the wording is pinned by a test.
    /// </summary>
    public static OutboundMessage Welcome(string patientName, string clinic, string? doctorName, DateTime scheduledOn)
    {
        var name = Cap(Clean(patientName));
        var with = string.IsNullOrWhiteSpace(doctorName) ? "" : $" with {TemplateValues.Doctor(doctorName)}";
        var at = scheduledOn.ToString("ddd, d MMM yyyy 'at' h:mm tt", System.Globalization.CultureInfo.InvariantCulture);
        var welcome = string.IsNullOrWhiteSpace(clinic) ? "Welcome." : $"Welcome to {Clean(clinic)}.";
        var body = Cap($"{welcome} Your appointment{with} is booked for {at}.");
        return new OutboundMessage(MessagePurpose.Common, $"Hello {name}, {body} Thank you, Sivayaan Technologies.", [name, body]);
    }

    private static string Cap(string s) => s.Length <= MaxMessageLength ? s : s[..(MaxMessageLength - 1)] + "…";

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

    /// <summary>The name on the clinic's printed documents (Settings), or the
    /// name it registered with while Settings still has the default.</summary>
    private async Task<string> ClinicNameAsync(Tenant tenant)
    {
        var profile = await settings.GetClinicAsync();
        return string.IsNullOrWhiteSpace(profile.Name) || profile.Name == new ClinicProfile().Name
            ? tenant.ClinicName
            : profile.Name;
    }

    private async Task<Patient?> PatientAsync(Guid id)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
    }

    /// <summary>WhatsApp refuses a template value with a newline, a tab or more than four spaces in a row.</summary>
    private static string Clean(string? s) => Regex.Replace(s ?? "", @"\s+", " ").Trim();
}
