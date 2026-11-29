using SivayaanHMS.Core;

namespace SivayaanHMS.Data.Messaging;

/// <summary>
/// Who may receive WhatsApp messages (welcome, password-reset codes), in two layers:
///
///   * the solution: <see cref="WhatsAppEnabled"/>, on by default. Off stops every
///     WhatsApp message from this installation, whatever each clinic is set to;
///   * the clinic: <see cref="Tenant.WhatsAppEnabled"/>, switched per clinic by platform
///     support (EnterpriseAdmin) in the platform console. A clinic's own admin cannot
///     change it - WhatsApp messages cost money per message, so who gets them is
///     the platform's decision.
///
/// A message goes out only when both are on. Which way it goes (SivaCom, WhatsApp
/// directly, or the log) is a separate choice - see SivaCom:Enabled and WhatsApp.
/// </summary>
public sealed class MessagingOptions
{
    public const string SectionName = "Messaging";

    /// <summary>The solution-wide switch. True by default.</summary>
    public bool WhatsAppEnabled { get; set; } = true;

    /// <summary>What a newly registered clinic starts with. False by default: platform
    /// support turns WhatsApp on for a clinic in the console.</summary>
    public bool NewClinicsWhatsApp { get; set; }

    /// <summary>Whether this clinic may be sent WhatsApp messages now.</summary>
    public bool AllowsWhatsApp(Tenant tenant) => WhatsAppEnabled && tenant.WhatsAppEnabled;

    /// <summary>Why this clinic may not be sent WhatsApp messages, for the log; null when it may.</summary>
    public string? WhyNoWhatsApp(Tenant tenant) =>
        !WhatsAppEnabled ? "WhatsApp messaging is switched off for the whole solution (Messaging:WhatsAppEnabled)"
        : !tenant.WhatsAppEnabled ? $"WhatsApp messaging is not enabled for clinic {tenant.Slug} (platform console)"
        : null;
}
