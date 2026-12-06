using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace SivayaanHMS.Data.Messaging;

/// <summary>
/// OTPs through SivaCom. SivaCom generates, sends and verifies the code;
/// this application still owns the user, the phone on file, the reset
/// transaction and — only ever here — the password.
///
/// The verification grant SivaCom returns is kept on the reset transaction
/// encrypted (AES-GCM, with a key derived from our SivaCom secret), so a
/// read of this application's database alone does not yield a usable grant.
/// </summary>
public sealed class SivaComOtpGateway(SivaComClient client, IOptions<SivaComOptions> options, ILogger<SivaComOtpGateway> logger) : IOtpGateway
{
    public const string ProviderName = "SivaCom";
    public string Name => ProviderName;

    private readonly byte[] _grantKey = HKDF.DeriveKey(
        HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(options.Value.Secret), 32, info: "hms/grant-handle/v1"u8.ToArray());

    public async Task<OtpSendResult> SendAsync(OtpSendRequest request, CancellationToken ct)
    {
        var r = await client.PostAsync("/api/v1/otp/challenges", new
        {
            resetReference = request.ResetReference,
            userReference = request.UserReference,
            phone = request.Phone,
            purpose = "PASSWORD_RESET",
        }, ct);

        return new(Map(r.Status), r.Str("challengeId"));
    }

    public async Task<OtpSendResult> ResendAsync(string challengeId, OtpSendRequest request, CancellationToken ct)
    {
        var r = await client.PostAsync($"/api/v1/otp/challenges/{Uri.EscapeDataString(challengeId)}/resend",
            new { resetReference = request.ResetReference }, ct);
        return new(Map(r.Status), challengeId);
    }

    public async Task<OtpVerifyResult> VerifyAsync(
        string challengeId, string resetReference, Guid tenantId, Guid userId, string code, CancellationToken ct)
    {
        var r = await client.PostAsync($"/api/v1/otp/challenges/{Uri.EscapeDataString(challengeId)}/verify",
            new { resetReference, otp = code }, ct);

        var status = Map(r.Status);
        if (status != OtpStatus.Verified) return new(status, r.Int("remainingAttempts"));

        // Belt and braces: a VERIFIED without a grant, or for another
        // transaction, is not something to act on.
        var grant = r.Str("verificationGrant");
        if (string.IsNullOrEmpty(grant) || r.Str("resetReference") != resetReference)
        {
            logger.LogError("SivaCom reported VERIFIED without a usable grant for {ResetReference}.", resetReference);
            return new(OtpStatus.TemporaryError);
        }

        return new(OtpStatus.Verified, GrantHandle: Protect(grant));
    }

    public async Task<OtpStatus> ConsumeAsync(string grantHandle, string resetReference, string userReference, CancellationToken ct)
    {
        string grant;
        try { grant = Unprotect(grantHandle); }
        catch (CryptographicException)
        {
            // The secret was rotated mid-reset. The person starts again.
            logger.LogWarning("A stored grant for {ResetReference} could not be decrypted (key rotated?).", resetReference);
            return OtpStatus.Expired;
        }

        // The reset reference doubles as the idempotency key: a retry of the
        // same reset after a lost response is "consumed" again, anything else
        // is a replay.
        var r = await client.PostAsync("/api/v1/grants/consume", new { grant, resetReference }, ct, idempotencyKey: resetReference);
        var status = Map(r.Status);

        if (status == OtpStatus.Consumed && (r.Str("resetReference") != resetReference || r.Str("userReference") != userReference))
        {
            logger.LogError("SivaCom consumed a grant bound to a different reset or user than {ResetReference}.", resetReference);
            return OtpStatus.NotFound;
        }

        return status;
    }

    public async Task ReportCompletedAsync(string challengeId, string resetReference, CancellationToken ct)
    {
        var r = await client.PostAsync($"/api/v1/otp/challenges/{Uri.EscapeDataString(challengeId)}/completion",
            new { resetReference, outcome = "PASSWORD_CHANGED" }, ct);
        if (r.Status != "COMPLETED")
            logger.LogWarning("SivaCom did not record completion of {ResetReference}: {Status}.", resetReference, r.Status);
    }

    private static OtpStatus Map(string status) => status switch
    {
        "QUEUED" => OtpStatus.Queued,
        "VERIFIED" => OtpStatus.Verified,
        "CONSUMED" => OtpStatus.Consumed,
        "INVALID_OTP" => OtpStatus.InvalidOtp,
        "EXPIRED" => OtpStatus.Expired,
        "ATTEMPTS_EXCEEDED" => OtpStatus.AttemptsExceeded,
        "ALREADY_USED" => OtpStatus.AlreadyUsed,
        "CANCELLED" => OtpStatus.Cancelled,
        "RATE_LIMITED" => OtpStatus.RateLimited,
        "CHALLENGE_NOT_FOUND" or "GRANT_NOT_FOUND" => OtpStatus.NotFound,

        // INVALID_REQUEST, CONFLICT, UNAUTHORIZED and anything new: not a
        // success, and not the person's fault.
        _ => OtpStatus.TemporaryError,
    };

    private string Protect(string grant)
    {
        var plain = Encoding.UTF8.GetBytes(grant);
        var blob = new byte[12 + 16 + plain.Length];
        RandomNumberGenerator.Fill(blob.AsSpan(0, 12));
        using var aes = new AesGcm(_grantKey, 16);
        aes.Encrypt(blob.AsSpan(0, 12), plain, blob.AsSpan(28), blob.AsSpan(12, 16));
        return Convert.ToBase64String(blob);
    }

    private string Unprotect(string handle)
    {
        byte[] blob;
        try { blob = Convert.FromBase64String(handle); }
        catch (FormatException) { throw new CryptographicException("Not a grant handle."); }
        if (blob.Length < 28) throw new CryptographicException("Not a grant handle.");

        var plain = new byte[blob.Length - 28];
        using var aes = new AesGcm(_grantKey, 16);
        aes.Decrypt(blob.AsSpan(0, 12), blob.AsSpan(28), blob.AsSpan(12, 16), plain);
        return Encoding.UTF8.GetString(plain);
    }
}

/// <summary>
/// Welcome messages through SivaCom, so they appear in its dashboard with
/// everything else. Reset codes never come through here in SivaCom mode —
/// those go through <see cref="SivaComOtpGateway"/>.
/// </summary>
public sealed class SivaComMessageSender(SivaComClient client, ILogger<SivaComMessageSender> logger) : IMessageSender
{
    /// <summary>SivaCom's limit per request on <c>/api/v1/messages/reminders</c>.</summary>
    public const int ReminderBatchSize = 100;

    /// <summary>Reminders go in batches; the purpose picks SivaCom's template for the batch.</summary>
    private static bool IsReminder(MessagePurpose p) => p is MessagePurpose.Reminder or MessagePurpose.AppointmentReminder;

    public async Task<bool> SendAsync(string phone, OutboundMessage message, CancellationToken ct = default)
    {
        if (IsReminder(message.Purpose))
        {
            var reminderRef = "reminder-" + Convert.ToHexStringLower(
                SHA256.HashData(Encoding.UTF8.GetBytes(phone + "\n" + string.Join("\n", message.Parameters))))[..32];
            return (await SendBatchAsync([new BatchMessage(reminderRef, phone, message)], ct))[0].Sent;
        }

        // Derived from the content, so a retried registration does not send
        // the same welcome twice.
        var reference = message.Purpose.ToString().ToLowerInvariant() + "-" + Convert.ToHexStringLower(
            SHA256.HashData(Encoding.UTF8.GetBytes(phone + "\n" + string.Join("\n", message.Parameters))))[..32];

        return (await SendOneAsync(new BatchMessage(reference, phone, message), ct)).Sent;
    }

    /// <summary>
    /// One welcome, general message, bill or prescription - each to its own
    /// SivaCom endpoint, with SivaCom's reason when it is not queued. A bill
    /// or prescription carries its PDF (base64) to /messages/documents.
    /// </summary>
    private async Task<BatchMessageResult> SendOneAsync(BatchMessage m, CancellationToken ct)
    {
        var (path, body) = m.Message.Purpose switch
        {
            MessagePurpose.Welcome => ("/api/v1/messages/welcome",
                (object)new { clientReference = m.Reference, phone = m.Phone, parameters = m.Message.Parameters }),
            MessagePurpose.Common => ("/api/v1/messages/common",
                new { clientReference = m.Reference, phone = m.Phone, parameters = m.Message.Parameters }),
            MessagePurpose.Bill or MessagePurpose.Prescription when m.Message.Document is { } d => ("/api/v1/messages/documents",
                new
                {
                    purpose = m.Message.Purpose.ToString(), clientReference = m.Reference, phone = m.Phone,
                    parameters = m.Message.Parameters, fileName = d.FileName, contentBase64 = Convert.ToBase64String(d.Content),
                }),
            _ => ((string?)null, (object?)null),
        };

        if (path is null)
        {
            logger.LogError("SivaComMessageSender cannot send a {Purpose} this way (a bill or prescription needs its PDF).", m.Message.Purpose);
            return new(m.Reference, false, "This message cannot be sent through SivaCom.");
        }

        var r = await client.PostAsync(path, body!, ct);
        if (r.Status == "QUEUED") return new(m.Reference, true, null, r.Str("messageId"));

        var why = Why(r);
        logger.LogWarning("SivaCom did not queue a {Purpose} message: {Status} - {Why}", m.Message.Purpose, r.Status, why);
        return new(m.Reference, false, why);
    }

    private static string Why(SivaComResponse r) => r.Status switch
    {
        "RATE_LIMITED" => "SivaCom is busy - try again in a minute.",
        "TEMPORARY_ERROR" => "SivaCom could not be reached - try again shortly.",
        _ => r.Str("message") ?? $"SivaCom refused it ({r.Status}).",
    };

    /// <summary>
    /// Reminders go to SivaCom 100 to a request, which it counts once against
    /// its per-minute limit; anything else falls back to one call each. Each
    /// item's reference is its idempotency key at SivaCom, so pressing the
    /// button again after a timeout sends nothing twice.
    /// </summary>
    public async Task<IReadOnlyList<BatchMessageResult>> SendBatchAsync(IReadOnlyList<BatchMessage> messages, CancellationToken ct = default)
    {
        var results = new List<BatchMessageResult>(messages.Count);

        foreach (var other in messages.Where(m => !IsReminder(m.Message.Purpose)))
            results.Add(await SendOneAsync(other, ct));

        // Follow-up reminders and appointment reminders are different templates
        // at SivaCom, so each batch is one purpose.
        foreach (var chunk in messages.Where(m => IsReminder(m.Message.Purpose))
                     .GroupBy(m => m.Message.Purpose)
                     .SelectMany(g => g.Chunk(ReminderBatchSize)))
        {
            var r = await client.PostAsync("/api/v1/messages/reminders", new
            {
                purpose = chunk[0].Message.Purpose.ToString(),
                items = chunk.Select(m => new { clientReference = m.Reference, phone = m.Phone, parameters = m.Message.Parameters }).ToArray(),
            }, ct);

            if (r.Status != "QUEUED")
            {
                var why = Why(r);
                logger.LogWarning("SivaCom did not take a batch of {Count} reminder(s): {Status} - {Why}", chunk.Length, r.Status, why);
                results.AddRange(chunk.Select(m => new BatchMessageResult(m.Reference, false, why)));
                continue;
            }

            var answers = new Dictionary<string, (bool Success, string? Message, string? MessageId)>();
            if (r.Body.ValueKind == JsonValueKind.Object && r.Body.TryGetProperty("results", out var list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in list.EnumerateArray())
                {
                    var reference = item.TryGetProperty("clientReference", out var c) ? c.GetString() ?? "" : "";
                    var success = item.TryGetProperty("success", out var s) && s.ValueKind == JsonValueKind.True;
                    var message = item.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : null;
                    var id = item.TryGetProperty("messageId", out var mid) && mid.ValueKind == JsonValueKind.String ? mid.GetString() : null;
                    answers[reference] = (success, message, id);
                }
            }

            foreach (var m in chunk)
            {
                var (success, message, id) = answers.TryGetValue(m.Reference, out var a) ? a : (false, "SivaCom gave no answer for this one.", null);
                results.Add(new(m.Reference, success, success ? null : message, id));
            }

            logger.LogInformation("SivaCom queued {Queued} of {Count} reminder(s).",
                chunk.Count(m => answers.TryGetValue(m.Reference, out var a) && a.Success), chunk.Length);
        }

        // In the order asked, whatever order the purposes were handled in.
        var byReference = results.ToDictionary(r => r.Reference);
        return messages.Select(m => byReference[m.Reference]).ToList();
    }
}
