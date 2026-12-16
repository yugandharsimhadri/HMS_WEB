namespace SivayaanHMS.Core;

/// <summary>Small rules about typed text, kept once. Used with <c>using static</c>.</summary>
public static class TextRules
{
    /// <summary>What was typed, trimmed - or null when it was nothing but spaces, so an empty box
    /// is stored as "not given" rather than as an empty string.</summary>
    public static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
