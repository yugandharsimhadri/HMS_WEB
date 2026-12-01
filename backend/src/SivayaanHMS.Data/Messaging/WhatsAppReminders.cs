using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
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
/// presses one button, and every ticked patient is sent the approved
/// <c>reminder</c> template —
///
/// <code>Hello {{name}},
/// This is regarding your {{msg1}} for {{msg2}}
/// Thank you, Sivayaan Technologies.</code>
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
        var template = sivaComOptions.Value.Enabled ? "reminder (set in SivaCom)" : whatsAppOptions.Value.ReminderTemplate;
        var logOnly = !sivaComOptions.Value.Enabled && !whatsAppOptions.Value.IsConfigured;
        var reason = await ClinicReasonAsync(tenant);
        return new(reason is null, reason, template, logOnly);
    }

    public async Task<ReminderSendSummary> SendAsync(IReadOnlyList<ReminderPick> picks, string? sentBy, CancellationToken ct = default)
    {
        var tenant = await TenantAsync();
        if (await ClinicReasonAsync(tenant) is { } why)
            throw new InvalidOperationException(why);
        if (picks.Count == 0)
            throw new InvalidOperationException("Tick at least one reminder to send.");
        if (picks.Count > MaxPerRequest)
            throw new InvalidOperationException($"Send at most {MaxPerRequest} reminders at a time.");

        var due = (await appointments.GetDueRemindersAsync(LookAheadDays))
            .ToDictionary(r => (r.SourceKind, r.SourceId));
        var clinic = await ClinicNameAsync(tenant!);
        var today = clock.Now.Date;

        var results = new List<ReminderSendResult>(picks.Count);
        var outgoing = new List<(ReminderItem Item, BatchMessage Message)>();

        foreach (var pick in picks.Distinct())
        {
            if (!due.TryGetValue((pick.SourceKind, pick.SourceId), out var item))
            {
                results.Add(new(pick.SourceKind, pick.SourceId, "", "notFound", "No longer on the reminders list."));
                continue;
            }
            if (string.IsNullOrWhiteSpace(item.PatientPhone))
            {
                results.Add(new(item.SourceKind, item.SourceId, item.PatientName, "noPhone", "No phone number on file."));
                continue;
            }
            // Pressing the button twice must not message a patient twice in a day.
            if (item.RemindedVia == ReminderChannel.Whatsapp && item.RemindedOn?.Date == today)
            {
                results.Add(new(item.SourceKind, item.SourceId, item.PatientName, "alreadySent", "Already sent on WhatsApp today."));
                continue;
            }

            outgoing.Add((item, new BatchMessage(Reference(tenant!.Id, item, today), item.PatientPhone!, Build(item, clinic))));
        }

        var answers = outgoing.Count == 0 ? []
            : (await sender.SendBatchAsync(outgoing.Select(o => o.Message).ToList(), ct)).ToDictionary(r => r.Reference);

        var sent = new List<ReminderItem>();
        foreach (var (item, message) in outgoing)
        {
            var answer = answers.GetValueOrDefault(message.Reference);
            if (answer is { Sent: true })
            {
                sent.Add(item);
                results.Add(new(item.SourceKind, item.SourceId, item.PatientName, "sent"));
                logger.LogInformation("WhatsApp reminder ({Kind}, due {Due:yyyy-MM-dd}) to {Phone:l}: {Outcome:l} [{Reference:l}]",
                    item.SourceKind, item.DueOn, ResetLogText.Mask(item.PatientPhone), Transport(answer), message.Reference);
            }
            else
            {
                results.Add(new(item.SourceKind, item.SourceId, item.PatientName, "failed", answer?.Error ?? "Not sent."));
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
    /// The three values of the reminder template, and the same sentence whole
    /// for the log. Public and static so the wording is pinned by a test.
    /// </summary>
    public static OutboundMessage Build(ReminderItem item, string clinic)
    {
        var name = Clean(item.PatientName);
        var doctor = string.IsNullOrWhiteSpace(item.DoctorName) ? null : Doctor(Clean(item.DoctorName));
        var at = string.IsNullOrWhiteSpace(clinic) ? "" : $" at {Clean(clinic)}";

        var day = item.DueOn.ToString("ddd, d MMM yyyy", CultureInfo.InvariantCulture) + ".";
        var (msg1, msg2) = item.SourceKind switch
        {
            ReminderSourceKind.Appointment => ($"appointment{(doctor is null ? "" : $" with {doctor}")}{at}",
                item.DueOn.ToString("ddd, d MMM yyyy 'at' h:mm tt", CultureInfo.InvariantCulture) + "."),
            ReminderSourceKind.VaccineDue => ($"{Clean(item.VaccineName ?? "")} vaccination{at}".TrimStart(), day),
            _ => ($"follow-up visit{(doctor is null ? "" : $" with {doctor}")}{at}", day),
        };

        string[] parameters = [Cap(name), Cap(msg1), Cap(msg2)];
        var text = $"Hello {parameters[0]}, This is regarding your {parameters[1]} for {parameters[2]} Thank you, Sivayaan Technologies.";
        return new OutboundMessage(MessagePurpose.Reminder, text, parameters);
    }

    /// <summary>Doctor names are kept as typed — most already read "Dr Priya
    /// Nair" — and only a bare name gets the title.</summary>
    private static string Doctor(string name) =>
        Regex.IsMatch(name, @"^dr\b", RegexOptions.IgnoreCase) ? name : "Dr. " + name;

    /// <summary>WhatsApp refuses a parameter with a newline, a tab or more than
    /// four spaces in a row.</summary>
    private static string Clean(string? s) => Regex.Replace(s ?? "", @"\s+", " ").Trim();

    private static string Cap(string s) => s.Length <= 200 ? s : s[..199] + "…";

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

    /// <summary>The name on the clinic's printed documents (Settings), or the
    /// name it registered with while Settings still has the default.</summary>
    private async Task<string> ClinicNameAsync(Tenant tenant)
    {
        var profile = await settings.GetClinicAsync();
        return string.IsNullOrWhiteSpace(profile.Name) || profile.Name == new ClinicProfile().Name
            ? tenant.ClinicName
            : profile.Name;
    }
}
