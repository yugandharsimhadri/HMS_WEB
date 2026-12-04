using System.Net.Http.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace SivayaanHMS.Data.Messaging;

/// <summary>
/// Sends through Meta's WhatsApp Cloud API.
///
/// Everything this application sends is business-initiated — a welcome after
/// signup, a code somebody asked for — and WhatsApp only allows free-form
/// text inside a 24-hour window that the *customer* opens by messaging the
/// business first. So every message here is a **template** message, approved
/// by Meta in advance, with the variable parts sent as parameters. That is
/// why OutboundMessage carries its pieces as well as its sentence, and why a
/// new kind of message means a new approved template rather than new text.
/// </summary>
public sealed class WhatsAppCloudMessageSender(
    HttpClient http,
    IOptions<WhatsAppOptions> options,
    ILogger<WhatsAppCloudMessageSender> logger) : IMessageSender
{
    private readonly WhatsAppOptions _options = options.Value;

    public async Task<bool> SendAsync(string phone, OutboundMessage message, CancellationToken ct = default)
    {
        if (!TryNormalise(phone, out var to))
        {
            // Logged, not thrown: one staff member's malformed number must
            // not break the flow for everybody else, and the caller is
            // forbidden from behaving differently anyway.
            logger.LogWarning(
                "Not sending a {Purpose} message: '{Phone}' is not a number WhatsApp can use. " +
                "It needs a country code, typed in or set as WhatsApp:DefaultCountryCode.",
                message.Purpose, phone);
            return false;
        }

        var template = _options.TemplateFor(message.Purpose);

        var components = new List<object>();

        // A bill or prescription: the PDF goes to WhatsApp's media store first
        // and the template's document header names it by id - never a public
        // link to a patient's document.
        if (message.Document is { } document)
        {
            var mediaId = await UploadAsync(message, document, ct);
            if (mediaId is null) return false;
            components.Add(new
            {
                type = "header",
                parameters = new object[] { new { type = "document", document = new { id = mediaId, filename = document.FileName } } },
            });
        }

        components.Add(new { type = "body", parameters = BodyParameters(message) });

        var payload = new
        {
            messaging_product = "whatsapp",
            to,
            type = "template",
            template = new
            {
                name = template,
                language = new { code = _options.LanguageCode },
                components,
            },
        };

        var url = $"https://graph.facebook.com/{_options.ApiVersion}/{_options.PhoneNumberId}/messages";

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = JsonContent.Create(payload),
            };
            request.Headers.Authorization = new("Bearer", _options.AccessToken);

            using var response = await http.SendAsync(request, ct);
            var body = await response.Content.ReadAsStringAsync(ct);

            if (!response.IsSuccessStatusCode)
            {
                // Meta's errors are specific and worth keeping verbatim. The
                // three that actually happen: an expired token (the
                // dashboard's first token lasts 24 hours), a template name or
                // language that does not match an approved one, and a number
                // that has never used WhatsApp.
                logger.LogError(
                    "WhatsApp refused a {Purpose} message ({Status}). Response: {Body}",
                    message.Purpose, (int)response.StatusCode, Truncate(body));
                return false;
            }

            // The message id is worth keeping: it is what a delivery webhook
            // reports against later, and the only way to answer "was it
            // delivered?" rather than "did we hand it over?".
            logger.LogInformation(
                "WhatsApp accepted a {Purpose} message. Response: {Body}",
                message.Purpose, Truncate(body));
            return true;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not reach WhatsApp to send a {Purpose} message.", message.Purpose);
            return false;
        }
    }

    /// <summary>
    /// Digits only, with a country code: WhatsApp wants "919876543210" — no
    /// plus, no spaces.
    ///
    /// A bare national number gets a country code only when one is
    /// configured. Otherwise it is refused, because guessing would send a
    /// clinic's reset codes to whoever in another country happens to hold
    /// those digits.
    /// </summary>
    /// <remarks>Public so it can be tested directly: this is the step that
    /// decides which handset a reset code reaches, and it is worth pinning
    /// separately from any call to Meta.</remarks>
    public bool TryNormalise(string? phone, out string normalised)
    {
        normalised = new string((phone ?? "").Where(char.IsDigit).ToArray());

        // 00 is the other way of writing +, and some clinics type it.
        if (normalised.StartsWith("00")) normalised = normalised[2..];
        // A single leading 0 is the trunk prefix dialled inside the country
        // ("09876543210"), not part of the number.
        else if (normalised.StartsWith('0') && normalised.Length <= 11) normalised = normalised[1..];

        var cc = new string((_options.DefaultCountryCode ?? "").Where(char.IsDigit).ToArray());

        // Ten digits or fewer is a national number, whatever it starts with:
        // "9160494929" is an Indian mobile, not +91 60494929. (This once
        // skipped numbers that happened to begin with the country code's
        // digits, and such a number then went out without one.)
        if (normalised.Length <= 10 && cc.Length > 0)
            normalised = cc + normalised;

        // Eleven or more: a country code and a national number. A bare
        // ten-digit number with no default configured is refused, not sent -
        // "9876543210" would otherwise go to +98.
        return normalised.Length is >= 11 and <= 15;
    }

    /// <summary>POST /{phone-number-id}/media. Null, logged, when WhatsApp refuses or cannot be reached.</summary>
    private async Task<string?> UploadAsync(OutboundMessage message, MessageDocument document, CancellationToken ct)
    {
        var url = $"https://graph.facebook.com/{_options.ApiVersion}/{_options.PhoneNumberId}/media";
        try
        {
            using var form = new MultipartFormDataContent
            {
                { new StringContent("whatsapp"), "messaging_product" },
                { new StringContent("application/pdf"), "type" },
            };
            var file = new ByteArrayContent(document.Content);
            file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
            form.Add(file, "file", document.FileName);

            using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = form };
            request.Headers.Authorization = new("Bearer", _options.AccessToken);
            using var response = await http.SendAsync(request, ct);
            var body = await response.Content.ReadAsStringAsync(ct);

            if (response.IsSuccessStatusCode)
            {
                using var json = System.Text.Json.JsonDocument.Parse(body);
                if (json.RootElement.TryGetProperty("id", out var id) && id.GetString() is { Length: > 0 } mediaId) return mediaId;
            }

            logger.LogError("WhatsApp refused the PDF for a {Purpose} message ({Status}). Response: {Body}",
                message.Purpose, (int)response.StatusCode, Truncate(body));
            return null;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not upload the PDF for a {Purpose} message to WhatsApp.", message.Purpose);
            return null;
        }
    }

    /// <summary>Numbered unless this purpose's template has named placeholders
    /// (reminder, bill, prescription), in which case each value travels with its name.</summary>
    public object[] BodyParameters(OutboundMessage message)
    {
        var names = _options.NamesFor(message.Purpose);
        return names.Count == message.Parameters.Count && names.Count > 0
            ? message.Parameters.Select((p, i) => (object)new { type = "text", parameter_name = names[i], text = p }).ToArray()
            : message.Parameters.Select(p => (object)new { type = "text", text = p }).ToArray();
    }

    private static string Truncate(string s) => s.Length <= 400 ? s : s[..400] + "…";
}
