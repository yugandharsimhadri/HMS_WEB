using Microsoft.Extensions.Logging.Abstractions;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Tests;

/// <summary>
/// The same medicine entered twice, which is how a catalogue ends up showing
/// two prices under one name.
///
/// The strict key cannot see it: "syp Seezcold" and "syp seez cold" differ by
/// one spacebar, so they are two different strings and the unique index is
/// satisfied. The loose key exists to *notice* that, and noticing is all it
/// does - the save still goes through if the person says these really are two
/// medicines, because sometimes they are.
/// </summary>
[Trait("Category", TestCategory.QA)]
public class DuplicateMedicineTests
{
    private static readonly Guid Tenant = Guid.NewGuid();

    private static PharmacyService Service(TestDb db) =>
        new(db.CreateFactory(Tenant), new SystemClock(), NullLogger<PharmacyService>.Instance);

    private static Product Row(string name, string? pack = "100 ML") => new()
    {
        Name = name, Manufacturer = "Sivayaan", PackSize = pack,
        UnitsPerPack = 1, HsnCode = "3004", IsActive = true,
        DispensingUnit = DispensingUnit.Bottle,
    };

    [Theory]
    [InlineData("syp Seezcold", "syp seez cold")]   // the pair that prompted this
    [InlineData("Paracetamol 500", "paracetamol-500")]
    [InlineData("Vitamin C", "VITAMINC")]
    [InlineData("Zincovit", "Zinco vit")]
    public void Spelling_variants_land_on_the_same_loose_key(string one, string other)
        => Assert.Equal(
            Product.NearKeyFor(one, "Sivayaan", "100 ML", null),
            Product.NearKeyFor(other, "Sivayaan", "100 ML", null));

    /// <summary>
    /// The loose key must stay loose in one direction only: things that are
    /// genuinely different medicines keep different keys.
    /// </summary>
    [Theory]
    [InlineData("Cetirizine", "Cetirizin")]      // one letter, not one space
    [InlineData("Azithral", "Azithral Forte")]
    public void Genuinely_different_names_keep_different_keys(string one, string other)
        => Assert.NotEqual(
            Product.NearKeyFor(one, "Sivayaan", "100 ML", null),
            Product.NearKeyFor(other, "Sivayaan", "100 ML", null));

    /// <summary>A different pack size is a different record on purpose: a pharmacy
    /// stocks 10s and 15s of one tablet, and warning about that every time would
    /// train everybody to click through the warning.</summary>
    [Fact]
    public void A_different_pack_size_is_not_a_near_duplicate()
        => Assert.NotEqual(
            Product.NearKeyFor("Paracetamol", "Sivayaan", "10 TAB", "500 mg"),
            Product.NearKeyFor("Paracetamol", "Sivayaan", "15 TAB", "500 mg"));

    [Fact]
    public async Task A_spelling_variant_is_questioned_rather_than_saved()
    {
        using var testDb = new TestDb();
        await testDb.MigrateAsync();
        var pharmacy = Service(testDb);

        await pharmacy.SaveProductAsync(Row("syp Seezcold"));

        var ex = await Assert.ThrowsAsync<SimilarMedicineException>(
            () => pharmacy.SaveProductAsync(Row("syp seez cold")));

        Assert.Equal("syp Seezcold", Assert.Single(ex.Similar).Name);
        Assert.Contains("add a batch", ex.Message);
    }

    /// <summary>
    /// The question has to carry how much of the existing medicine is on the
    /// shelf. It read zero for everything once, because the lookup did not load
    /// the batches - and an existing medicine that looks empty is exactly what
    /// talks somebody into entering a second one.
    /// </summary>
    [Fact]
    public async Task The_question_says_how_much_of_the_existing_medicine_is_in_stock()
    {
        using var testDb = new TestDb();
        await testDb.MigrateAsync();
        var pharmacy = Service(testDb);

        var existing = Row("syp Seezcold");
        await pharmacy.SaveProductAsync(existing);
        await pharmacy.QuickAddStockAsync(existing.Id, 23, 111m, "OLD-1");

        var ex = await Assert.ThrowsAsync<SimilarMedicineException>(
            () => pharmacy.SaveProductAsync(Row("syp seez cold")));

        Assert.Equal(23, Assert.Single(ex.Similar).StockOnHand);
    }

    [Fact]
    public async Task Saying_it_is_a_different_medicine_lets_it_through()
    {
        using var testDb = new TestDb();
        await testDb.MigrateAsync();
        var pharmacy = Service(testDb);

        await pharmacy.SaveProductAsync(Row("syp Seezcold"));
        await pharmacy.SaveProductAsync(Row("syp seez cold"), allowSimilar: true);

        Assert.Equal(2, (await pharmacy.SearchProductsAsync("seez")).Count);
    }

    /// <summary>An exact duplicate is a database constraint, not an opinion: no flag opens it.</summary>
    [Fact]
    public async Task An_exact_duplicate_is_still_refused_even_when_similar_is_allowed()
    {
        using var testDb = new TestDb();
        await testDb.MigrateAsync();
        var pharmacy = Service(testDb);

        await pharmacy.SaveProductAsync(Row("Seezcold"));

        await Assert.ThrowsAsync<DuplicateMedicineException>(
            () => pharmacy.SaveProductAsync(Row("Seezcold"), allowSimilar: true));
    }

    [Fact]
    public async Task Editing_a_medicine_is_not_a_duplicate_of_itself()
    {
        using var testDb = new TestDb();
        await testDb.MigrateAsync();
        var pharmacy = Service(testDb);

        var product = Row("Seezcold");
        await pharmacy.SaveProductAsync(product);

        product.RackLocation = "A4";
        await pharmacy.SaveProductAsync(product);

        Assert.Equal("A4", Assert.Single(await pharmacy.SearchProductsAsync("seezcold")).RackLocation);
    }

    [Fact]
    public async Task The_catalogues_existing_duplicates_are_found_and_grouped()
    {
        using var testDb = new TestDb();
        await testDb.MigrateAsync();
        var pharmacy = Service(testDb);

        await pharmacy.SaveProductAsync(Row("syp Seezcold"));
        await pharmacy.SaveProductAsync(Row("syp seez cold"), allowSimilar: true);
        await pharmacy.SaveProductAsync(Row("Cetirizine", "10 TAB"));

        var groups = await pharmacy.FindSimilarGroupsAsync();

        var group = Assert.Single(groups);
        Assert.Equal(2, group.Count);
        Assert.Contains(group, p => p.Name == "syp Seezcold");
        Assert.Contains(group, p => p.Name == "syp seez cold");
    }

    /// <summary>
    /// The merge itself: stock, its batches and the lines of bills already
    /// issued all follow the survivor, and the other record goes.
    /// </summary>
    [Fact]
    public async Task Merging_moves_the_stock_and_removes_the_other_record()
    {
        using var testDb = new TestDb();
        await testDb.MigrateAsync();
        var pharmacy = Service(testDb);

        var keep = Row("syp Seezcold");
        var fold = Row("syp seez cold");
        await pharmacy.SaveProductAsync(keep);
        await pharmacy.SaveProductAsync(fold, allowSimilar: true);

        await pharmacy.QuickAddStockAsync(keep.Id, 15, 199m, "KEEP-1");
        await pharmacy.QuickAddStockAsync(fold.Id, 23, 111m, "FOLD-1");

        var result = await pharmacy.MergeProductsAsync(fold.Id, keep.Id);

        Assert.Equal("syp seez cold", result.FromName);
        Assert.Equal("syp Seezcold", result.IntoName);
        Assert.Equal(1, result.Batches);
        Assert.Equal(23, result.Units);

        var left = Assert.Single(await pharmacy.SearchProductsAsync("seez"));
        Assert.Equal("syp Seezcold", left.Name);
        Assert.Equal(38, left.StockOnHand);

        // Both batches, both prices — which is the point: one medicine may
        // hold stock at two prices, and that was always the right shape.
        var batches = await pharmacy.GetSellableBatchesAsync(keep.Id);
        Assert.Equal(2, batches.Count);
        Assert.Contains(batches, b => b.Mrp == 199m);
        Assert.Contains(batches, b => b.Mrp == 111m);
    }

    [Fact]
    public async Task A_medicine_cannot_be_merged_into_itself()
    {
        using var testDb = new TestDb();
        await testDb.MigrateAsync();
        var pharmacy = Service(testDb);

        var product = Row("Seezcold");
        await pharmacy.SaveProductAsync(product);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => pharmacy.MergeProductsAsync(product.Id, product.Id));
    }

    /// <summary>
    /// After a merge the survivor can take the name that was folded in - the
    /// usual next step, because the spelling kept is often the wrong one. The
    /// partial unique index is filtered on IsDeleted, so the name is free.
    /// </summary>
    [Fact]
    public async Task The_name_that_was_folded_in_can_be_used_by_the_survivor()
    {
        using var testDb = new TestDb();
        await testDb.MigrateAsync();
        var pharmacy = Service(testDb);

        var keep = Row("syp Seezcold");
        var fold = Row("syp seez cold");
        await pharmacy.SaveProductAsync(keep);
        await pharmacy.SaveProductAsync(fold, allowSimilar: true);

        await pharmacy.MergeProductsAsync(fold.Id, keep.Id);

        keep.Name = "syp seez cold";
        await pharmacy.SaveProductAsync(keep, allowSimilar: true);

        Assert.Equal("syp seez cold", Assert.Single(await pharmacy.SearchProductsAsync("seez")).Name);
    }
}
