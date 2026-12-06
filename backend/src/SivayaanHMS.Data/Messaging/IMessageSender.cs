using Microsoft.Extensions.Logging;

namespace SivayaanHMS.Data.Messaging;

/// <summary>What a message is for. The transport cares: WhatsApp requires a
/// pre-approved template per purpose, and Indian SMS requires a
/// DLT-registered template per purpose — so the purpose travels with the
/// message rather than being guessed from its text.</summary>
public enum MessagePurpose
{
    Welcome,
    PasswordResetCode,

    /// <summary>A follow-up, revisit or vaccine-due reminder from the Reminders screen:
    /// hms_followup_reminder (patient_name, hospital_name, followup_date, phone_number).</summary>
    Reminder,

    /// <summary>A general message typed by staff: the "common" template, name and message.</summary>
    Common,

    /// <summary>A bill or receipt PDF in the document header of hms_bill_generated
    /// (patient_name, bill_number, bill_date, hospital_name, amount, phone_number).</summary>
    Bill,

    /// <summary>A prescription PDF in the document header of hms_prescription_ready
    /// (patient_name, hospital_name, visit_date, doctor_name, phone_number).</summary>
    Prescription,

    /// <summary>An appointment reminder from the Reminders screen: hms_appointment_reminder
    /// (patient_name, hospital_name, doctor_name, appointment_date, appointment_time, phone_number).</summary>
    AppointmentReminder,
}

/// <summary>A PDF for a template's document header.</summary>
public sealed record MessageDocument(string FileName, byte[] Content);

/// <summary>One message of a batch. <paramref name="Reference"/> is the caller's
/// idempotency key: the same reference sent twice is one message.</summary>
public sealed record BatchMessage(string Reference, string Phone, OutboundMessage Message);

/// <param name="Sent">Handed to the transport, not necessarily delivered.</param>
/// <param name="Error">Why not, worded for the person who pressed the button.</param>
/// <param name="MessageId">SivaCom's id for the message, when it went through SivaCom - the id to look
/// for in SivaCom's messages log and dashboard, which say whether WhatsApp delivered it.</param>
public sealed record BatchMessageResult(string Reference, bool Sent, string? Error = null, string? MessageId = null);

/// <summary>
/// One message to one phone, in both the forms a transport might want it.
///
/// <paramref name="Text"/> is the whole sentence, for anything that sends
/// free-form text (an SMS provider, or the log).
///
/// <paramref name="Parameters"/> is the same content in pieces, in the order
/// an approved template declares its {{1}}, {{2}} placeholders. WhatsApp
/// cannot send free-form text to somebody who has not messaged the business
/// in the last 24 hours, and every message here is business-initiated, so on
/// that transport the pieces are what actually gets sent and the sentence is
/// only for the log.
///
/// Both are built by the caller, deliberately. The first version of this had
/// the WhatsApp sender pull the values back out of the finished sentence by
/// looking for ":" and a run of digits — which works until somebody rewords
/// the message and the reset code silently becomes the clinic's phone
/// number.
/// </summary>
public record OutboundMessage(MessagePurpose Purpose, string Text, IReadOnlyList<string> Parameters)
{
    /// <summary>Set for a bill or prescription: the PDF the template's header carries.</summary>
    public MessageDocument? Document { get; init; }
}

/// <summary>
/// Sends a message to a phone. One method, because everything above it only
/// ever wants to say one thing to one number.
///
/// An interface with a logging implementation, so the password-reset flow is
/// testable long before a paid account and a template approval exist.
/// </summary>
public interface IMessageSender
{
    /// <param name="phone">As the user typed it. The transport normalises.</param>
    /// <returns>
    /// Whether it was handed to the transport — not whether it arrived.
    /// Nothing upstream may branch on this in a way an anonymous caller can
    /// observe: telling them a message failed tells them the account exists.
    /// </returns>
    Task<bool> SendAsync(string phone, OutboundMessage message, CancellationToken ct = default);

    /// <summary>
    /// Several messages at once, each with its own result. By default one
    /// <see cref="SendAsync"/> per message; SivaCom takes the whole batch in
    /// one request. Unlike a reset code, the result is shown to the signed-in
    /// staff member who sent it, so it may say what went wrong.
    /// </summary>
    async Task<IReadOnlyList<BatchMessageResult>> SendBatchAsync(IReadOnlyList<BatchMessage> messages, CancellationToken ct = default)
    {
        var results = new List<BatchMessageResult>(messages.Count);
        foreach (var m in messages)
        {
            var sent = await SendAsync(m.Phone, m.Message, ct);
            results.Add(new(m.Reference, sent, sent ? null : "WhatsApp did not accept it (the messages log says why)."));
        }
        return results;
    }
}

/// <summary>
/// The development sender: writes the message to the application log instead
/// of sending it.
///
/// This is what makes "forgot password" usable on a laptop with no provider
/// account — the code appears in the API's own console, so the whole flow
/// can be walked through end to end. It is also why Program.cs warns at
/// startup if this is still in use outside Development: a real clinic would
/// generate reset codes nobody receives, each one sitting in the log for
/// whoever can read it.
/// </summary>
public sealed class LoggingMessageSender(ILogger<LoggingMessageSender> logger) : IMessageSender
{
    public Task<bool> SendAsync(string phone, OutboundMessage message, CancellationToken ct = default)
    {
        logger.LogWarning(
            "No SMS/WhatsApp provider is configured, so this message was NOT sent.\n" +
            "  To      : {Phone}\n  Purpose : {Purpose}\n  Message : {Message}\n  Document: {Document}",
            phone, message.Purpose, message.Text,
            message.Document is { } d ? $"{d.FileName} ({d.Content.Length / 1024} KB)" : "none");

        return Task.FromResult(true);
    }
}
