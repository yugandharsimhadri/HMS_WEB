using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SivayaanHMS.Core;

namespace SivayaanHMS.Data.Messaging;

/// <summary>One row the front desk ticked on the Reminders screen.</summary>
public sealed record ReminderPick(ReminderSourceKind SourceKind, Guid SourceId);

/// <summary>What happened to one ticked row.</summary>
/// <param name="Outcome">sent, alreadySent, noPhone, failed or notFound.</param>
public sealed record ReminderSendResult(
    ReminderSourceKind SourceKind, Guid SourceId, string PatientName, string Outcome, string? Message = null);

public sealed record ReminderSendSummary(int Sent, int Skipped, int Failed, IReadOnlyList<ReminderSendResult> Results);

/// <summary>Whether the WhatsApp reminder button can work for this clinic, and if not why.</summary>
public sealed record WhatsAppReminderStatus(bool Available, string? Reason, string Template, bool LogOnly);

/// <summary>
/// WhatsApp reminders from the Reminders screen: the front desk ticks rows and
/// presses one button, and every ticked patient is sent one approved template -
/// hms_appointment_reminder or hms_followup_reminder (see <see cref="Build"/>).
///
/// The rows are looked up again here rather than taken from the browser, so
/// the name, phone and time sent are the ones on file for this clinic, and a
/// row from another clinic simply is not found. The clinic's WhatsApp switch
/// (platform console) and the solution's (Messaging:WhatsAppEnabled) both
/// have to be on.
/// </summary>
public sealed class WhatsAppReminders(
    AppointmentsService appointments,
    SettingsService settings,
    IDbContextFactory<AppDbContext> factory,
    ICurrentTenantContext tenantContext,
    IMessageSender sender,
    IClock clock,
    IOptions<MessagingOptions> messagingOptions,
    IOptions<SivaComOptions> sivaComOptions,
    IOptions<WhatsAppOptions> whatsAppOptions,
    ILogger<WhatsAppReminders> logger)
{
    /// <summary>The most rows one press may send. The Reminders list is a few
    /// days of a clinic's appointments; this only stops a runaway request.</summary>
    public const int MaxPerRequest = 500;

    /// <summary>How far ahead the server looks for a ticked row: wider than the
    /// screen's "next N days" choice, so a row on screen is always found.</summary>
    private const int LookAheadDays = 60;

    public async Task<WhatsAppReminderStatus> StatusAsync()
    {
        var tenant = await TenantAsync();
        var template = sivaComOptions.Value.Enabled
            ? "set in SivaCom"
            : $"{whatsAppOptions.Value.ReminderTemplate}, {whatsAppOptions.Value.AppointmentReminderTemplate}";
        var logOnly = !sivaComOptions.Value.Enabled && !whatsAppOptions.Value.IsConfigured;
        var reason = await ClinicReasonAsync(tenant);
        return new(reason is null, reason, template, logOnly);
    }

    /// <param name="leadDays">The screen's "due within" days, so a combined row
    /// is looked up with the same reminders it showed; wider when not given.</param>
    public async Task<ReminderSendSummary> SendAsync(
        IReadOnlyList<ReminderPick> picks, string? sentBy, CancellationToken ct = default, int? leadDays = null,
        ReminderFilter filter = ReminderFilter.All)
    {
        var tenant = await TenantAsync();
        if (await ClinicReasonAsync(tenant) is { } why)
            throw new InvalidOperationException(why);
        if (picks.Count == 0)
            throw new InvalidOperationException("Tick at least one reminder to send.");
        if (picks.Count > MaxPerRequest)
            throw new InvalidOperationException($"Send at most {MaxPerRequest} reminders at a time.");

        // One row per patient; found by its own key or by any reminder it combines.
        // The same filter as the screen, so the message names what the row showed.
        var rows = await appointments.GetDueRemindersAsync(Math.Max(0, leadDays ?? LookAheadDays), filter);
        var due = new Dictionary<(ReminderSourceKind, Guid), ReminderItem>();
        foreach (var row in rows)
        {
            due.TryAdd((row.SourceKind, row.SourceId), row);
            foreach (var part in row.Parts) due.TryAdd((part.SourceKind, part.SourceId), row);
        }
        var clinic = await ClinicContactAsync(tenant!);
        var today = clock.Now.Date;

        var results = new List<ReminderSendResult>(picks.Count);
        var outgoing = new List<(ReminderPick Pick, ReminderItem Item, BatchMessage Message)>();
        var patients = new HashSet<Guid>();

        // Results carry the key that was ticked, so the screen can clear that tick.
        foreach (var pick in picks.Distinct())
        {
            if (!due.TryGetValue((pick.SourceKind, pick.SourceId), out var item))
            {
                results.Add(new(pick.SourceKind, pick.SourceId, "", "notFound", "No longer on the reminders list."));
                continue;
            }
            if (!patients.Add(item.PatientId))
            {
                results.Add(new(pick.SourceKind, pick.SourceId, item.PatientName, "alreadySent", "Already in this message to the patient."));
                continue;
            }
            if (string.IsNullOrWhiteSpace(item.PatientPhone))
            {
                results.Add(new(pick.SourceKind, pick.SourceId, item.PatientName, "noPhone", "No phone number on file."));
                continue;
            }
            // Pressing the button twice must not message a patient twice in a day.
            if (item.RemindedVia == ReminderChannel.Whatsapp && item.RemindedOn?.Date == today)
            {
                results.Add(new(pick.SourceKind, pick.SourceId, item.PatientName, "alreadySent", "Already sent on WhatsApp today."));
                continue;
            }

            outgoing.Add((pick, item, new BatchMessage(Reference(tenant!.Id, item, today), item.PatientPhone!, Build(item, clinic, today))));
        }

        var answers = outgoing.Count == 0 ? []
            : (await sender.SendBatchAsync(outgoing.Select(o => o.Message).ToList(), ct)).ToDictionary(r => r.Reference);

        var sent = new List<ReminderItem>();
        foreach (var (pick, item, message) in outgoing)
        {
            var answer = answers.GetValueOrDefault(message.Reference);
            if (answer is { Sent: true })
            {
                sent.Add(item);
                results.Add(new(pick.SourceKind, pick.SourceId, item.PatientName, "sent"));
                logger.LogInformation("WhatsApp reminder ({Kind}, due {Due:yyyy-MM-dd}) to {Phone:l}: {Outcome:l} [{Reference:l}]",
                    item.SourceKind, item.DueOn, ResetLogText.Mask(item.PatientPhone), Transport(answer), message.Reference);
            }
            else
            {
                results.Add(new(pick.SourceKind, pick.SourceId, item.PatientName, "failed", answer?.Error ?? "Not sent."));
                logger.LogWarning("WhatsApp reminder ({Kind}, due {Due:yyyy-MM-dd}) to {Phone:l}: NOT SENT - {Reason:l} [{Reference:l}]",
                    item.SourceKind, item.DueOn, ResetLogText.Mask(item.PatientPhone), answer?.Error ?? "no answer", message.Reference);
            }
        }

        // Skipped rows (no phone, already sent today, gone from the list) are not sends; one line says how many.
        foreach (var skip in results.Where(r => r.Outcome is "noPhone" or "alreadySent" or "notFound"))
            logger.LogInformation("WhatsApp reminder ({Kind}) skipped: {Why:l}", skip.SourceKind, skip.Message);

        await appointments.MarkRemindedByWhatsAppAsync(sent, sentBy);

        var failed = results.Count(r => r.Outcome is "failed");
        logger.LogInformation(
            "WhatsApp reminders for clinic {Clinic} by {User}: {Sent} sent, {Failed} failed, {Skipped} skipped.",
            tenant!.Slug, sentBy, sent.Count, failed, results.Count - sent.Count - failed);

        return new(sent.Count, results.Count - sent.Count - failed, failed, results);
    }

    /// <summary>
    /// One reminder message per patient, on one of two templates:
    /// <list type="bullet">
    /// <item>an appointment still to come → <c>hms_appointment_reminder</c>
    /// (patient_name, hospital_name, doctor_name, appointment_date, appointment_time, phone_number);</item>
    /// <item>anything else - the doctor's follow-up date, vaccines due → <c>hms_followup_reminder</c>
    /// (patient_name, hospital_name, followup_date, phone_number).</item>
    /// </list>
    /// The follow-up date is the first thing due from today; something overdue is due today.
    /// Public and static so the wording is pinned by a test.
    /// </summary>
    public static OutboundMessage Build(ReminderItem item, ClinicContact clinic, DateTime today)
    {
        var parts = item.Parts.Count > 0 ? item.Parts : [item];
        var name = TemplateValues.Text(item.PatientName);
        var hospital = TemplateValues.Hospital(clinic);
        var phone = TemplateValues.Phone(clinic);

        var appointment = parts.Where(p => p.SourceKind == ReminderSourceKind.Appointment && p.DueOn >= today)
            .OrderBy(p => p.DueOn).FirstOrDefault();
        if (appointment is not null)
        {
            var doctor = TemplateValues.Doctor(appointment.DoctorName);
            var date = TemplateValues.Day(appointment.DueOn);
            var time = TemplateValues.Time(appointment.DueOn);
            return new OutboundMessage(MessagePurpose.AppointmentReminder,
                $"Hello {name}, this is a reminder of your appointment at {hospital} with {doctor} on {date} at {time}. " +
                $"Please arrive 30 minutes early. To reschedule, call {phone} during working hours.",
                [name, hospital, doctor, date, time, phone]);
        }

        var due = parts.Where(p => p.DueOn.Date >= today).Select(p => p.DueOn.Date).DefaultIfEmpty(today).Min();
        var followUp = TemplateValues.Day(due);
        return new OutboundMessage(MessagePurpose.Reminder,
            $"Hello {name}, your follow-up visit at {hospital} is due on {followUp}. Please call {phone} to book an appointment. Thank you.",
            [name, hospital, followUp, phone]);
    }

    /// <summary>Same reminder, same day: the same reference, which SivaCom treats
    /// as one message however many times it is sent.</summary>
    private static string Reference(Guid tenantId, ReminderItem item, DateTime day) =>
        "reminder-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"{tenantId:N}|{item.SourceKind}|{item.SourceId:N}|{item.DueOn:O}|{day:yyyy-MM-dd}")))[..32];

    /// <summary>How it went, for the messages log: SivaCom's message id when there is one.</summary>
    private string Transport(BatchMessageResult answer) =>
        answer.MessageId is { } id ? $"queued at SivaCom as message {id}"
        : sivaComOptions.Value.Enabled ? "queued at SivaCom"
        : whatsAppOptions.Value.IsConfigured ? "accepted by WhatsApp"
        : "written to the log only, NOT delivered (no SivaCom and no WhatsApp settings)";

    /// <summary>The platform's switches first (solution, then clinic), then the clinic's own choice in Settings.</summary>
    private async Task<string?> ClinicReasonAsync(Tenant? tenant) =>
        tenant is null ? "This clinic could not be found."
        : !messagingOptions.Value.WhatsAppEnabled ? "WhatsApp messaging is switched off for this installation."
        : !tenant.WhatsAppEnabled ? "WhatsApp messages are not enabled for this clinic. Platform support can switch them on."
        : !(await settings.GetGeneralAsync()).WhatsAppReminders ? "WhatsApp reminders are switched off for this clinic (Settings > Features)."
        : null;

    private async Task<Tenant?> TenantAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantContext.TenantId);
    }

    private Task<ClinicContact> ClinicContactAsync(Tenant tenant) => ClinicContact.ForClinicAsync(settings, tenant.ClinicName);
}
