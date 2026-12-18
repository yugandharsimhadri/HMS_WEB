using SivayaanHMS.Printing;

namespace SivayaanHMS.Tests;

/// <summary>
/// The barcode printed above a Format B report.
///
/// A wrong digit anywhere in the 107-symbol pattern table produces bars that
/// look perfectly convincing on paper and read as nothing at the scanner -
/// a fault nobody finds until a counter is standing there with a patient
/// waiting. None of it can be proof-read by eye, so it is checked by the
/// properties every Code 128 symbol obeys instead.
/// </summary>
[Trait("Category", TestCategory.Dev)]
public sealed class Code128Tests
{
    [Fact]
    public void The_pattern_table_obeys_the_symbology()
    {
        // 107 symbols; eleven modules each but for the stop, which has
        // thirteen and a seventh run; bars always summing to an even number
        // of modules; and no two symbols alike.
        Assert.True(Code128.TableIsWellFormed());
    }

    [Fact]
    public void A_symbol_starts_with_a_start_code_and_ends_with_the_stop_pattern()
    {
        var widths = Code128.Widths("LAB00002");

        // Start B, then one symbol per character, then the check character,
        // then stop - which contributes seven runs rather than six.
        Assert.Equal((1 + 8 + 1) * 6 + 7, widths.Count);
        Assert.Equal([2, 1, 1, 2, 1, 4], widths.Take(6));
        Assert.Equal([2, 3, 3, 1, 1, 1, 2], widths.TakeLast(7));
    }

    [Fact]
    public void The_check_character_weights_each_position()
    {
        // Two characters swapping places has to change the check character,
        // or the barcode would happily scan as the wrong order number. A
        // plain total would not catch it; the position weight is the point.
        Assert.NotEqual(Code128.Widths("LAB00012"), Code128.Widths("LAB00021"));
        Assert.NotEqual(Code128.Widths("AB"), Code128.Widths("BA"));
    }

    [Fact]
    public void The_same_text_always_encodes_the_same_way()
    {
        Assert.Equal(Code128.Widths("LAB00002"), Code128.Widths("LAB00002"));
    }

    [Fact]
    public void Every_width_is_a_bar_of_one_to_four_modules()
    {
        var widths = Code128.Widths("LAB00002/2026");

        Assert.All(widths, w => Assert.InRange(w, 1, 4));
    }

    [Fact]
    public void An_order_number_this_product_generates_encodes_without_loss()
    {
        // Subset B covers space through DEL, which is every character an
        // order number here can contain.
        foreach (var text in new[] { "LAB00001", "LAB99999", "lab-7/A", "M4733" })
            Assert.Equal((1 + text.Length + 1) * 6 + 7, Code128.Widths(text).Count);
    }

    [Fact]
    public void An_empty_order_number_still_produces_a_valid_symbol()
    {
        // Start, check, stop. Nothing to scan, but nothing that throws either.
        Assert.Equal(2 * 6 + 7, Code128.Widths("").Count);
        Assert.Equal(2 * 6 + 7, Code128.Widths(null).Count);
    }

    [Fact]
    public void A_character_outside_the_subset_is_dropped_rather_than_thrown()
    {
        // Losing a character off the barcode is survivable; losing the whole
        // report over one stray glyph in an order number is not.
        var widths = Code128.Widths("LAB€02");

        Assert.Equal((1 + 6 + 1) * 6 + 7, widths.Count);
    }

    [Fact]
    public void The_module_count_is_what_a_caller_divides_its_width_by()
    {
        var text = "LAB00002";

        Assert.Equal(Code128.Widths(text).Sum(), Code128.ModuleCount(text));

        // Eleven modules per symbol, thirteen for the stop.
        Assert.Equal((1 + 8 + 1) * 11 + 13, Code128.ModuleCount(text));
    }
}
