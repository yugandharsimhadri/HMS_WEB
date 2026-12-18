using Microsoft.Extensions.Logging.Abstractions;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Tests;

/// <summary>
/// Choosing which batch a sale comes off.
///
/// The counter's default is nearest expiry, and that default is not a
/// convenience — it is what stops a shelf quietly expiring. So the thing
/// worth pinning is that choosing a batch by hand changes the *order* stock
/// is taken in and nothing else: expired stock is still refused, a quantity
/// larger than the chosen batch still falls to the rest in expiry order, and
/// an id that no longer means anything is ignored rather than obeyed.
///
/// Why anyone would choose: MRP is printed on the pack and differs between
/// consignments, so two batches of one medicine are two prices, and which
/// box is handed over decides what the customer pays.
/// </summary>
[Trait("Category", TestCategory.QA)]
public class BatchChoiceTests
{
    private static readonly Guid Tenant = Guid.NewGuid();

    private static PharmacyService Service(TestDb db) =>
        new(db.CreateFactory(Tenant), new SystemClock(), NullLogger<PharmacyService>.Instance);

    /// <summary>A medicine with two batches on the shelf: the older and cheaper, the newer and dearer.</summary>
    private static async Task<(PharmacyService Pharmacy, Guid ProductId, Batch Older, Batch Newer)> Shelf(TestDb testDb)
    {
        await testDb.MigrateAsync();
        var pharmacy = Service(testDb);

        var product = new Product
        {
            Name = "Seezcold", GenericName = "Chlorpheniramine", Manufacturer = "Sivayaan",
            PackSize = "10 TAB", Strength = "5 mg", UnitsPerPack = 10,
            HsnCode = "3004", IsActive = true, AllowLooseSale = true,
        };
        await pharmacy.SaveProductAsync(product);

        // Two packs at the old price, three at the new one.
        var older = await pharmacy.QuickAddStockAsync(product.Id, 2, 100m, "OLD-1", DateTime.Today.AddMonths(6));
        var newer = await pharmacy.QuickAddStockAsync(product.Id, 3, 150m, "NEW-1", DateTime.Today.AddMonths(18));

        return (pharmacy, product.Id, older, newer);
    }

    [Fact]
    public async Task Without_a_choice_the_nearest_expiry_is_taken()
    {
        using var testDb = new TestDb();
        var (pharmacy, productId, older, _) = await Shelf(testDb);

        var (allocations, shortfall) = await pharmacy.AllocateAsync(productId, 5);

        Assert.Equal(0, shortfall);
        var only = Assert.Single(allocations);
        Assert.Equal(older.Id, only.Batch.Id);
        Assert.Equal(5, only.Units);
        Assert.Equal(100m, only.Batch.Mrp);
    }

    [Fact]
    public async Task A_chosen_batch_is_taken_first_even_though_it_expires_later()
    {
        using var testDb = new TestDb();
        var (pharmacy, productId, _, newer) = await Shelf(testDb);

        var (allocations, shortfall) = await pharmacy.AllocateAsync(productId, 5, newer.Id);

        Assert.Equal(0, shortfall);
        var only = Assert.Single(allocations);
        Assert.Equal(newer.Id, only.Batch.Id);
        Assert.Equal(150m, only.Batch.Mrp);
    }

    /// <summary>
    /// The half of the feature that is easy to get wrong: choosing a batch
    /// must not turn into selling only that batch. Thirty-five when the
    /// chosen batch holds thirty is thirty from it and five from the rest,
    /// on two lines at two prices - which is what the bill has to show.
    /// </summary>
    [Fact]
    public async Task More_than_the_chosen_batch_holds_falls_to_the_rest_in_expiry_order()
    {
        using var testDb = new TestDb();
        var (pharmacy, productId, older, newer) = await Shelf(testDb);

        var (allocations, shortfall) = await pharmacy.AllocateAsync(productId, 35, newer.Id);

        Assert.Equal(0, shortfall);
        Assert.Equal(2, allocations.Count);

        Assert.Equal(newer.Id, allocations[0].Batch.Id);
        Assert.Equal(30, allocations[0].Units);

        Assert.Equal(older.Id, allocations[1].Batch.Id);
        Assert.Equal(5, allocations[1].Units);
    }

    [Fact]
    public async Task An_id_that_means_nothing_here_is_ignored_rather_than_obeyed()
    {
        using var testDb = new TestDb();
        var (pharmacy, productId, older, _) = await Shelf(testDb);

        var (allocations, _) = await pharmacy.AllocateAsync(productId, 5, Guid.NewGuid());

        Assert.Equal(older.Id, Assert.Single(allocations).Batch.Id);
    }

    /// <summary>The one that must never bend: expired stock is not dispensed because somebody picked it.</summary>
    [Fact]
    public async Task Expired_stock_is_still_refused_when_it_is_the_batch_that_was_chosen()
    {
        using var testDb = new TestDb();
        var (pharmacy, productId, older, _) = await Shelf(testDb);

        var expired = await pharmacy.QuickAddStockAsync(productId, 5, 60m, "GONE-1", DateTime.Today.AddMonths(-1));

        var (allocations, shortfall) = await pharmacy.AllocateAsync(productId, 5, expired.Id);

        Assert.Equal(0, shortfall);
        var only = Assert.Single(allocations);
        Assert.NotEqual(expired.Id, only.Batch.Id);
        Assert.Equal(older.Id, only.Batch.Id);
    }
}
