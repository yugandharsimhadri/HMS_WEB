namespace SivayaanHMS.Printing;

/// <summary>
/// The patient's phone number as a bill prints it. A ten-digit mobile number is
/// split 5 + 5 ("98480 12345"), the way it is read aloud at the counter; anything
/// else (a landline with its STD code, a +91 prefix, two numbers) prints exactly as
/// it was typed, because reformatting a number we don't recognise risks printing
/// it wrong. Null when there is no number, so the bill can decide what to show.
/// </summary>
public static class PhoneText
{
    public static string? Format(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;

        var typed = phone.Trim();
        return typed.Length == 10 && typed.All(char.IsAsciiDigit)
            ? $"{typed[..5]} {typed[5..]}"
            : typed;
    }
}
