using System.Globalization;
using System.Text.RegularExpressions;

namespace SivayaanHMS.Data.Messaging;

/// <summary>Who the message is from: the name and phone the hms_* templates
/// put in {{hospital_name}} and {{phone_number}}.</summary>
public sealed record ClinicContact(string Name, string Phone)
{
    /// <summary>The clinic as its printed documents name it (Settings > Clinic), or
    /// the name it registered with while Settings still has the default.</summary>
    public static async Task<ClinicContact> ForClinicAsync(SettingsService settings, string registeredName)
    {
        var p = await settings.GetClinicAsync();
        return new(IsDefault(p.Name) ? registeredName : p.Name, p.Phone);
    }

    /// <summary>A pharmacy bill comes from the pharmacy (Settings > Pharmacy), falling
    /// back to the clinic for whatever the pharmacy has not filled in.</summary>
    public static async Task<ClinicContact> ForPharmacyAsync(SettingsService settings, string registeredName)
    {
        var clinic = await ForClinicAsync(settings, registeredName);
        var p = await settings.GetPharmacyAsync();
        return new(IsDefault(p.Name) ? clinic.Name : p.Name, string.IsNullOrWhiteSpace(p.Phone) ? clinic.Phone : p.Phone);
    }

    private static bool IsDefault(string? name) => string.IsNullOrWhiteSpace(name) || name == new ClinicProfile().Name;
}

/// <summary>
/// How a value is written into an hms_* WhatsApp template - one place, so a
/// bill, a prescription and a reminder read the same way. Every value is
/// non-empty and on one line: WhatsApp (and SivaCom) refuse a blank value, a
/// newline, a tab or more than four spaces in a row, and 200 characters is the
/// most one value may carry.
/// </summary>
public static class TemplateValues
{
    public const int MaxLength = 200;

    /// <summary>When the clinic has not filled in its name or phone in Settings, the
    /// sentence still reads: "...call our clinic number for help."</summary>
    public const string NoPhone = "our clinic number";
    public const string NoClinic = "our clinic";

    public static string Text(string? s, string fallback = "-")
    {
        var v = Regex.Replace(s ?? "", @"\s+", " ").Trim();
        if (v.Length == 0) v = fallback;
        return v.Length <= MaxLength ? v : v[..(MaxLength - 1)] + "…";
    }

    public static string Hospital(ClinicContact c) => Text(c.Name, NoClinic);
    public static string Phone(ClinicContact c) => Text(c.Phone, NoPhone);

    /// <summary>Doctor names are kept as typed — most already read "Dr Priya
    /// Nair" — and only a bare name gets the title.</summary>
    public static string Doctor(string? name)
    {
        var v = Text(name, "");
        if (v.Length == 0) return "the doctor";
        return Regex.IsMatch(v, @"^dr\b", RegexOptions.IgnoreCase) ? v : "Dr. " + v;
    }

    /// <summary>"6 Dec 2026" - a bill or visit date.</summary>
    public static string Date(DateTime d) => d.ToString("d MMM yyyy", CultureInfo.InvariantCulture);

    /// <summary>"Sun, 6 Dec 2026" - a day to come in.</summary>
    public static string Day(DateTime d) => d.ToString("ddd, d MMM yyyy", CultureInfo.InvariantCulture);

    /// <summary>"10:30 AM".</summary>
    public static string Time(DateTime d) => d.ToString("h:mm tt", CultureInfo.InvariantCulture);

    /// <summary>"1,23,450.00" - rupees as an Indian bill writes them, after "Rs.".</summary>
    public static string Amount(decimal amount) => amount.ToString("N2", CultureInfo.GetCultureInfo("en-IN"));
}
