namespace SivayaanHMS.Core;

/// <summary>
/// The OPD token as the desk calls it: the doctor's prefix and that doctor's number for the
/// day - "DRVL-1" for Dr. Vijaya Laxmi's first patient. Each doctor counts from 1 every day,
/// so two doctors' queues never share a number and the patient knows whose queue they are in.
/// </summary>
public static class TokenCodes
{
    public const int MaxPrefixLength = 8;

    /// <summary>"DR" and the initials of the name, any "Dr." title left out:
    /// "Dr. Vijaya Laxmi" → "DRVL", "A. Kumar" → "DRAK".</summary>
    public static string DerivePrefix(string? doctorName)
    {
        var words = (doctorName ?? "")
            .Split([' ', '.', ',', '-', '\t'], StringSplitOptions.RemoveEmptyEntries)
            .Where(w => char.IsLetter(w[0]))
            .ToList();
        if (words.Count > 0 && words[0].Equals("dr", StringComparison.OrdinalIgnoreCase)) words.RemoveAt(0);
        var initials = string.Concat(words.Select(w => char.ToUpperInvariant(w[0])));
        var prefix = "DR" + initials;
        return prefix.Length > MaxPrefixLength ? prefix[..MaxPrefixLength] : prefix;
    }

    /// <summary>A prefix as typed, cleaned up: letters and digits only, in capitals. Null when nothing is left.</summary>
    public static string? Normalise(string? prefix)
    {
        var clean = string.Concat((prefix ?? "").Where(char.IsLetterOrDigit)).ToUpperInvariant();
        if (clean.Length == 0) return null;
        return clean.Length > MaxPrefixLength ? clean[..MaxPrefixLength] : clean;
    }

    /// <summary>The first of <paramref name="wanted"/>, wanted2, wanted3 ... that no other doctor has.</summary>
    public static string MakeUnique(string wanted, IReadOnlyCollection<string> taken)
    {
        var set = new HashSet<string>(taken, StringComparer.OrdinalIgnoreCase);
        if (!set.Contains(wanted)) return wanted;
        for (var n = 2; ; n++)
        {
            var suffix = n.ToString();
            var head = wanted.Length + suffix.Length > MaxPrefixLength ? wanted[..(MaxPrefixLength - suffix.Length)] : wanted;
            if (!set.Contains(head + suffix)) return head + suffix;
        }
    }

    public static string Format(string? prefix, int number)
        => string.IsNullOrWhiteSpace(prefix) ? number.ToString() : $"{prefix}-{number}";
}
