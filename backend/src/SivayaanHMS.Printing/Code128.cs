namespace SivayaanHMS.Printing;

/// <summary>
/// Code 128 subset B, enough to put an order number above a lab report the
/// way a reference lab does. The counter scans the sheet in front of it
/// rather than typing "LAB00002" off the page, which is where the wrong
/// patient's report gets pulled up.
///
/// Subset B alone covers every printable ASCII character from space to DEL,
/// so every order number this product generates encodes without switching
/// code sets. Subset C would pack digit pairs into single symbols and make
/// the bars narrower, which matters on a courier label and not at all here.
///
/// The result is a run of widths in modules, starting with a bar and
/// alternating bar/space - the shape QuestPDF draws directly.
/// </summary>
public static class Code128
{
    /// <summary>The first character subset B can represent.</summary>
    private const char FirstPrintable = ' ';

    /// <summary>The last character subset B can represent.</summary>
    private const char LastPrintable = '\u007F';

    /// <summary>Start code for subset B, as a value in the pattern table.</summary>
    private const int StartB = 104;

    /// <summary>Stop. Its pattern is the one symbol with a seventh run.</summary>
    private const int Stop = 106;

    /// <summary>Every symbol is this wide, stop excepted.</summary>
    private const int ModulesPerSymbol = 11;

    /// <summary>
    /// The bar/space widths of the 107 symbols, one digit per run. Straight
    /// from the Code 128 symbology: a lookup table, not a formula, and the
    /// only sensible way to hold it is literally.
    ///
    /// Values 0-105 are six runs and eleven modules. Value 106, stop, is
    /// seven runs and thirteen - the extra bar is what tells a scanner the
    /// symbol has ended, and leaving it off produces a barcode that looks
    /// right on paper and reads as nothing.
    ///
    /// <see cref="TableIsWellFormed"/> states the properties that hold across
    /// the whole table, and a test asserts them; that is what catches a digit
    /// mistyped into this block, which no amount of reading it will.
    /// </summary>
    private static readonly string[] Patterns =
    [
        "212222", "222122", "222221", "121223", "121322", "131222", "122213", "122312", "132212", "221213",
        "221312", "231212", "112232", "122132", "122231", "113222", "123122", "123221", "223211", "221132",
        "221231", "213212", "223112", "312131", "311222", "321122", "321221", "312212", "322112", "322211",
        "212123", "212321", "232121", "111323", "131123", "131321", "112313", "132113", "132311", "211313",
        "231113", "231311", "112133", "112331", "132131", "113123", "113321", "133121", "313121", "211331",
        "231131", "213113", "213311", "213131", "311123", "311321", "331121", "312113", "312311", "332111",
        "314111", "221411", "431111", "111224", "111422", "121124", "121421", "141122", "141221", "112214",
        "112412", "122114", "122411", "142112", "142211", "241211", "221114", "413111", "241112", "134111",
        "111242", "121142", "121241", "114212", "124112", "124211", "411212", "421112", "421211", "212141",
        "214121", "412121", "111143", "111341", "131141", "114113", "114311", "411113", "411311", "113141",
        "114131", "311141", "411131", "211412", "211214", "211232", "2331112"
    ];

    /// <summary>
    /// The structural rules every Code 128 symbol obeys, checked across the
    /// table rather than trusted. A table of 107 six-digit strings cannot be
    /// proof-read reliably by eye, and a wrong digit anywhere in it prints a
    /// barcode that simply will not scan - a fault nobody notices until a
    /// counter is standing at a scanner with a patient waiting.
    /// </summary>
    public static bool TableIsWellFormed()
    {
        if (Patterns.Length != 107) return false;

        for (var value = 0; value < Patterns.Length; value++)
        {
            var pattern = Patterns[value];
            var expectedRuns = value == Stop ? 7 : 6;
            var expectedModules = value == Stop ? 13 : ModulesPerSymbol;

            if (pattern.Length != expectedRuns) return false;
            if (pattern.Sum(c => c - '0') != expectedModules) return false;

            // Bars sit at the even positions, and their widths always total an
            // even number of modules. It is this parity that lets a scanner
            // tell a symbol read backwards from one read forwards.
            if ((pattern[0] - '0' + (pattern[2] - '0') + (pattern[4] - '0')) % 2 != 0) return false;
        }

        return Patterns.Distinct().Count() == Patterns.Length;
    }

    /// <summary>
    /// The widths, in modules, of the bars and spaces for <paramref name="text"/>,
    /// beginning with a bar. A character subset B cannot carry is encoded as a
    /// space rather than throwing: a barcode missing one character still
    /// prints and still scans, while an exception loses the whole report over
    /// a stray glyph in an order number.
    /// </summary>
    public static IReadOnlyList<int> Widths(string? text)
    {
        var values = new List<int> { StartB };

        foreach (var ch in text ?? "")
            values.Add(ch is >= FirstPrintable and <= LastPrintable ? ch - FirstPrintable : 0);

        // The check character is a position-weighted sum: the start code counts
        // once, then each payload symbol counts by how far along it sits. Two
        // characters swapping places is exactly what this catches, which is why
        // the weight has to be the 1-based position and not a plain total.
        var checksum = StartB;
        for (var i = 1; i < values.Count; i++)
            checksum += values[i] * i;

        values.Add(checksum % 103);
        values.Add(Stop);

        var widths = new List<int>();
        foreach (var value in values)
            foreach (var run in Patterns[value])
                widths.Add(run - '0');

        return widths;
    }

    /// <summary>
    /// How many modules wide the whole symbol is, quiet zones excluded - what
    /// a caller divides its available width by to size one module.
    /// </summary>
    public static int ModuleCount(string? text) => Widths(text).Sum();
}
