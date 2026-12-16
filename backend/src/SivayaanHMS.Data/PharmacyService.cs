using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SivayaanHMS.Core;

namespace SivayaanHMS.Data;

/// <summary>A sale line as assembled at the counter, before it is persisted.</summary>
public class SaleLine
{
    public Guid ProductId { get; set; }
    public Guid BatchId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string BatchNo { get; set; } = string.Empty;
    public DateTime ExpiryDate { get; set; }
    public string HsnCode { get; set; } = "3004";
    /// <summary>Base units — 5 tablets, not 5 strips.</summary>
    public int Quantity { get; set; }

    public int UnitsPerPack { get; set; } = 1;
    public string? PackLabel { get; set; }
    public decimal Mrp { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal GstRate { get; set; }
    public DrugSchedule Schedule { get; set; }
}

/// <summary>Raised when a medicine already exists, carrying the one that does.</summary>
public class DuplicateMedicineException(Product existing, string message) : InvalidOperationException(message)
{
    public Product Existing { get; } = existing;
}

/// <summary>
/// Raised when a medicine looks like one already in the catalogue without
/// being identical to it - "syp seez cold" against "syp Seezcold".
///
/// Not a refusal. The two really can be different products, so this is a
/// question for whoever is typing, and <c>allowSimilar</c> is them answering
/// it. What it is for: a price rise entered as a second medicine instead of a
/// second batch, which then splits the stock, the reorder level, the expiry
/// tracking and every report in two, and puts two prices on the counter's
/// screen under one name.
/// </summary>
public class SimilarMedicineException(IReadOnlyList<Product> similar, string message)
    : InvalidOperationException(message)
{
    public IReadOnlyList<Product> Similar { get; } = similar;
}

/// <summary>What re-counting a medicine's existing batches would do.</summary>
public class RepackPreview
{
    public int UnitsPerPack { get; init; }
    public int Batches { get; init; }
    public int QuantityBefore { get; init; }
    public int QuantityAfter { get; init; }

    public bool AnythingToDo => Batches > 0 && QuantityAfter != QuantityBefore;
}

/// <summary>One GST slab's totals, summed in the database. CGST and SGST are
/// split by the caller, so the halving rule lives in exactly one place.</summary>
public class GstSlabTotal
{
    public decimal GstRate { get; init; }
    public decimal Taxable { get; init; }
    public decimal Gst { get; init; }
}

/// <summary>A catalogue row for a picker — everything needed to choose and
/// price a medicine, without its batch history.</summary>
public class CatalogueEntry
{
    public Guid Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string? GenericName { get; init; }
    public string? Manufacturer { get; init; }

    /// <summary>Carried into every picker: strength is what tells five
    /// Cetirizine rows apart, and picking the wrong one is a wrong dose.</summary>
    public string? Strength { get; init; }
    public decimal? StrengthValue { get; init; }

    public string? PackSize { get; init; }
    public int UnitsPerPack { get; init; }
    public bool AllowLooseSale { get; init; }
    public DispensingUnit DispensingUnit { get; init; }
    public decimal GstRate { get; init; }
    public DrugSchedule Schedule { get; init; }
    public int StockOnHand { get; init; }
    public decimal? NextBatchMrp { get; init; }
}

/// <summary>
/// One of the day's OPD visits as the pharmacy counter lists it: who, which token and
/// doctor, how many medicines the doctor wrote, and the bill already raised against it.
/// </summary>
public record CounterVisit(
    Guid VisitId, int TokenNo, string TokenCode, DateTime ScheduledOn, VisitStatus Status,
    Guid PatientId, string PatientNo, string PatientName, string Phone, string AgeText, Gender Gender,
    string DoctorName, int PrescriptionItems, string? BilledNo);

/// <summary>A medicine bill raised against one of a day's OPD visits - for the queue's reprint button.</summary>
public record VisitPharmacyBill(Guid VisitId, Guid SaleId, string BillNo, decimal NetAmount);

public class PharmacyService(IDbContextFactory<AppDbContext> factory, IClock clock, ILogger<PharmacyService> logger)
{
    // ── The counter's patient list ─────────────────────────────────────────

    /// <summary>
    /// The day's OPD visits for the counter's patient box, latest token first. Cancelled
    /// visits are left out. <see cref="CounterVisit.BilledNo"/> is the latest completed
    /// medicine bill raised against the visit, so the counter can say "already billed"
    /// instead of billing the same prescription twice.
    /// </summary>
    public async Task<List<CounterVisit>> GetCounterVisitsAsync(DateTime day)
    {
        await using var db = await factory.CreateDbContextAsync();
        var from = day.Date;
        var to = from.AddDays(1);

        var visits = await db.Visits.AsNoTracking()
            .Where(v => !v.IsDeleted && v.Status != VisitStatus.Cancelled && v.ScheduledOn >= from && v.ScheduledOn < to)
            .OrderByDescending(v => v.CreatedAt).ThenByDescending(v => v.TokenNo)
            .Select(v => new
            {
                v.Id, v.TokenNo, v.TokenCode, v.ScheduledOn, v.Status, v.Patient, DoctorName = v.Doctor.Name,
                Items = v.Prescription.Count(p => !p.IsDeleted)
            })
            .ToListAsync();

        var ids = visits.Select(v => v.Id).ToList();
        var bills = await db.Sales.AsNoTracking()
            .Where(s => s.VisitId != null && ids.Contains(s.VisitId.Value) && !s.IsDeleted && s.Status == SaleStatus.Completed)
            .OrderBy(s => s.BillDate)
            .Select(s => new { VisitId = s.VisitId!.Value, s.BillNo })
            .ToListAsync();
        var billed = bills.GroupBy(b => b.VisitId).ToDictionary(g => g.Key, g => g.Last().BillNo);

        return visits.Select(v => new CounterVisit(
            v.Id, v.TokenNo, v.TokenCode, v.ScheduledOn, v.Status,
            v.Patient.Id, v.Patient.PatientNo, v.Patient.Name, v.Patient.Phone, v.Patient.AgeText, v.Patient.Gender,
            v.DoctorName, v.Items, billed.GetValueOrDefault(v.Id))).ToList();
    }

    /// <summary>
    /// The completed medicine bills raised against the visits booked on a day, oldest
    /// first - so the OPD queue can reprint the pharmacy receipt from a completed token.
    /// Only the bill's number and total: the PDF is fetched on its own when asked for.
    /// </summary>
    public async Task<List<VisitPharmacyBill>> GetVisitBillsAsync(DateTime day)
    {
        await using var db = await factory.CreateDbContextAsync();
        var from = day.Date;
        var to = from.AddDays(1);

        return await db.Sales.AsNoTracking()
            .Where(s => s.VisitId != null && !s.IsDeleted && s.Status == SaleStatus.Completed
                     && s.Visit!.ScheduledOn >= from && s.Visit.ScheduledOn < to)
            .OrderBy(s => s.BillDate)
            .Select(s => new VisitPharmacyBill(s.VisitId!.Value, s.Id, s.BillNo, s.NetAmount))
            .ToListAsync();
    }

    // ── Products ───────────────────────────────────────────────────────────

    public async Task<List<Product>> SearchProductsAsync(string? term, int take = 50)
    {
        await using var db = await factory.CreateDbContextAsync();
        var q = db.Products.AsNoTracking().Include(p => p.Batches).Where(p => !p.IsDeleted);

        if (!string.IsNullOrWhiteSpace(term))
        {
            // Brand, drug, maker or rack — staff search by whichever they know.
            //
            // Case folded on both sides - nobody at a counter types capitals,
            // so "cetirizine" has to find "Cetirizine". See SearchText.
            var pattern = SearchText.Pattern(term);

            q = q.Where(p => EF.Functions.Like(p.Name.ToLower(), pattern)
                          || (p.GenericName != null && EF.Functions.Like(p.GenericName.ToLower(), pattern))
                          || (p.Manufacturer != null && EF.Functions.Like(p.Manufacturer.ToLower(), pattern))
                          || (p.Strength != null && EF.Functions.Like(p.Strength.ToLower(), pattern))
                          || (p.RackLocation != null && EF.Functions.Like(p.RackLocation.ToLower(), pattern)));
        }

        // Name, then strength *numerically*, then pack.
        //
        // Ordering by name alone put "Cetirizine 10mg" above "Cetirizine 5mg",
        // because "1" sorts before "5" — the adult dose at the top of the list
        // a counter picks a child's dose from. StrengthValue is what makes the
        // weaker one come first. Rows with no strength sort last, since a null
        // is not a zero-strength medicine.
        return await q
            .OrderBy(p => p.Name)
            .ThenBy(p => p.StrengthValue == null)
            .ThenBy(p => p.StrengthValue)
            .ThenBy(p => p.PackSize)
            .Take(take)
            .ToListAsync();
    }

    /// <param name="allowSimilar">
    /// The person typing has been shown what this resembles and said it is a
    /// different medicine. Only silences <see cref="SimilarMedicineException"/>;
    /// an exact duplicate is still refused, because that one is a database
    /// constraint and not an opinion.
    /// </param>
    public async Task SaveProductAsync(Product product, bool allowSimilar = false)
    {
        await using var db = await factory.CreateDbContextAsync();

        // Say it in words rather than letting the unique index throw at the user.
        var key = product.BuildKey();

        var clash = await db.Products
            .FirstOrDefaultAsync(p => !p.IsDeleted && p.SearchKey == key && p.Id != product.Id);

        if (clash is not null)
        {
            throw new DuplicateMedicineException(clash,
                $"{clash.Name} ({clash.Manufacturer ?? "no maker"}, {clash.PackSize ?? "no pack"}) " +
                $"is already in the catalogue. Open that one instead of adding it again — " +
                $"two records split the stock and both appear at the counter.");
        }

        var nearKey = product.BuildNearKey();

        if (!allowSimilar)
        {
            // Batches included because the question asked is "is this the same
            // medicine?", and how much of it is on the shelf is most of the
            // answer. Without them StockOnHand reads zero for everything, and
            // an existing medicine that looks empty is precisely what talks
            // somebody into entering a second one.
            var similar = await db.Products.AsNoTracking().Include(p => p.Batches)
                .Where(p => !p.IsDeleted && p.NearKey == nearKey && p.Id != product.Id)
                .OrderBy(p => p.Name)
                .ToListAsync();

            if (similar.Count > 0)
            {
                var names = string.Join(", ", similar.Select(p => $"\"{p.Name}\""));
                throw new SimilarMedicineException(similar,
                    $"{names} {(similar.Count == 1 ? "is" : "are")} already in the catalogue, spelled " +
                    $"differently. If this is the same medicine at a new price, add a batch to it instead - " +
                    $"a second record splits the stock and puts two prices on the counter under one name.");
            }
        }

        product.SearchKey = key;
        product.NearKey = nearKey;

        // Kept in step here rather than computed on read, because the database
        // has to be able to sort by it and SQLite cannot order by a C#
        // expression.
        product.StrengthValue = StrengthParser.Value(product.Strength);

        if (product.Id != Guid.Empty && await db.Products.AnyAsync(p => p.Id == product.Id))
        {
            var existing = await db.Products.FirstAsync(p => p.Id == product.Id);
            existing.SearchKey = key;
            existing.NearKey = nearKey;
            existing.Name = product.Name;
            existing.GenericName = product.GenericName;
            existing.Manufacturer = product.Manufacturer;
            existing.Composition = product.Composition;
            existing.Storage = product.Storage;
            existing.PackSize = product.PackSize;
            existing.Strength = product.Strength;
            existing.StrengthValue = product.StrengthValue;
            existing.HsnCode = product.HsnCode;
            existing.GstRate = product.GstRate;
            existing.Schedule = product.Schedule;
            existing.RackLocation = product.RackLocation;
            existing.ReorderLevel = product.ReorderLevel;
            existing.IsActive = product.IsActive;

            // These four were missing, so editing an existing medicine looked
            // like it worked and quietly changed nothing — and units-per-pack
            // is the one field that decides whether a tablet or a strip is sold.
            existing.UnitsPerPack = Math.Max(1, product.UnitsPerPack);
            existing.AllowLooseSale = product.AllowLooseSale;
            existing.DispensingUnit = product.DispensingUnit;
        }
        else
        {
            db.Products.Add(product);
        }

        await db.SaveChangesAsync();
    }

    /// <summary>What a merge moved, so the screen can say it rather than claim success.</summary>
    public sealed record MergeResult(
        string FromName, string IntoName, int Batches, int Units,
        int StockEntryLines, int SoldLines, int Adjustments, int VendorCodes);

    /// <summary>
    /// Folds one medicine into another: the same drug entered twice.
    ///
    /// Everything that pointed at the first points at the second afterwards -
    /// its batches and their stock, the receiving lines, the adjustments, the
    /// vendor codes, and the lines of bills already issued. The first is then
    /// removed.
    ///
    /// Past bills are untouched in substance: a SaleItem carries its own
    /// ProductName, BatchNo, expiry and MRP, so a reprint shows what was
    /// handed over on the day whatever happens to the catalogue afterwards.
    /// Moving its ProductId only means the stock report stops counting one
    /// medicine as two.
    ///
    /// The surviving record's own fields win - its GST rate, pack size,
    /// schedule and rack. Batches keep the units-per-pack they were received
    /// with, as they always do, so old stock still prices against the pack it
    /// actually came in.
    /// </summary>
    public async Task<MergeResult> MergeProductsAsync(Guid fromId, Guid intoId)
    {
        if (fromId == intoId)
            throw new InvalidOperationException("That is the same medicine on both sides.");

        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();

        var from = await db.Products.FirstOrDefaultAsync(p => p.Id == fromId && !p.IsDeleted)
                   ?? throw new InvalidOperationException("The medicine being merged no longer exists.");
        var into = await db.Products.FirstOrDefaultAsync(p => p.Id == intoId && !p.IsDeleted)
                   ?? throw new InvalidOperationException("The medicine to merge into no longer exists.");

        var batches = await db.Batches.Where(x => x.ProductId == fromId).ToListAsync();
        var entryLines = await db.StockEntryItems.Where(x => x.ProductId == fromId).ToListAsync();
        var soldLines = await db.SaleItems.Where(x => x.ProductId == fromId).ToListAsync();
        var adjustments = await db.StockAdjustments.Where(x => x.ProductId == fromId).ToListAsync();
        var vendorCodes = await db.VendorProductCodes.Where(x => x.ProductId == fromId).ToListAsync();

        foreach (var x in batches) x.ProductId = intoId;
        foreach (var x in entryLines) x.ProductId = intoId;
        foreach (var x in soldLines) x.ProductId = intoId;
        foreach (var x in adjustments) x.ProductId = intoId;
        foreach (var x in vendorCodes) x.ProductId = intoId;

        var units = batches.Where(x => !x.IsDeleted).Sum(x => x.QtyOnHand);

        // Soft-deleted, like everything else here. The unique index on
        // SearchKey is filtered on IsDeleted, so the name it was using is free
        // again straight away - which matters, because the usual next step
        // after a merge is renaming the survivor to the spelling that was kept.
        from.IsDeleted = true;

        await db.SaveChangesAsync();
        await tx.CommitAsync();

        return new MergeResult(from.Name, into.Name, batches.Count, units,
            entryLines.Count, soldLines.Count, adjustments.Count, vendorCodes.Count);
    }

    /// <summary>
    /// Medicines that look like one another - the catalogue's existing
    /// duplicates, which detection at save time cannot help with because they
    /// are already there.
    /// </summary>
    public async Task<List<List<Product>>> FindSimilarGroupsAsync()
    {
        await using var db = await factory.CreateDbContextAsync();

        var all = await db.Products.AsNoTracking().Include(p => p.Batches)
            .Where(p => !p.IsDeleted)
            .OrderBy(p => p.Name)
            .ToListAsync();

        return all.GroupBy(p => string.IsNullOrEmpty(p.NearKey) ? p.BuildNearKey() : p.NearKey)
            .Where(g => g.Count() > 1)
            .OrderBy(g => g.First().Name)
            .Select(g => g.ToList())
            .ToList();
    }

    // ── Stock ──────────────────────────────────────────────────────────────

    /// <summary>Batches with stock left, nearest expiry first — the order stock is dispensed in.</summary>
    public async Task<List<Batch>> GetSellableBatchesAsync(Guid productId)
    {
        await using var db = await factory.CreateDbContextAsync();

        return await db.Batches
            .AsNoTracking()
            .Where(b => !b.IsDeleted && b.ProductId == productId && b.QtyOnHand > 0)
            .OrderBy(b => b.ExpiryDate)
            .ToListAsync();
    }

    /// <summary>How many units of a requested quantity come from which batch.</summary>
    public record Allocation(Batch Batch, int Units);

    /// <summary>
    /// Works out which batches fill a requested quantity, nearest expiry first.
    ///
    /// A request can span batches — asking for 20 tablets when the oldest batch
    /// holds 15 takes those 15 and 5 from the next. Each batch stays a separate
    /// bill line because the batch number and expiry of what was actually handed
    /// over has to appear on the invoice.
    /// </summary>
    /// <param name="preferBatchId">
    /// A batch the counter chose by hand, which goes first; the rest of the
    /// quantity still falls to nearest expiry behind it. Null is the normal
    /// path and nearest expiry throughout.
    ///
    /// Only the order changes. Expired stock is still never dispensed and a
    /// batch with nothing in it still gives nothing, so a stale or invented
    /// id quietly costs nothing - it simply is not in the list to move.
    /// </param>
    public async Task<(List<Allocation> Allocations, int Shortfall)> AllocateAsync(
        Guid productId, int units, Guid? preferBatchId = null)
    {
        var allocations = new List<Allocation>();
        if (units <= 0) return (allocations, 0);

        // Expired stock is never dispensed, whatever else happens.
        var sellable = (await GetSellableBatchesAsync(productId)).Where(b => !b.IsExpired).ToList();

        // The chosen batch to the front, everything else in the order it was
        // read - which GetSellableBatchesAsync already put at nearest expiry.
        if (preferBatchId is { } chosen && sellable.Any(b => b.Id == chosen))
            sellable = sellable.OrderByDescending(b => b.Id == chosen).ToList();

        var taken = new Dictionary<Guid, int>();
        var remaining = units;

        // Pass one: split at a pack boundary where one is available.
        //
        // The whole-pack price guarantee holds per bill line, so a split that
        // leaves a part pack on both lines loses it — 20 of a 15-strip taken as
        // 12 + 8 prices every unit loose and comes to five paise less than taking
        // 15 + 5. Whole packs first, the remainder on the last line.
        foreach (var batch in sellable)
        {
            if (remaining == 0) break;

            var take = Math.Min(remaining, batch.QtyOnHand);
            if (take <= 0) continue;

            var perPack = Math.Max(1, batch.UnitsPerPack);

            // Only when this batch cannot cover the rest. If it can, the whole
            // quantity is one line and there is nothing to protect.
            if (perPack > 1 && take < remaining && take >= perPack)
                take = take / perPack * perPack;

            taken[batch.Id] = take;
            remaining -= take;
        }

        // Pass two: top up from what pass one rounded past. Tidy pricing must
        // never cost a sale — a batch holding 13 of a 10-pack has to give all
        // thirteen when thirteen are needed, not ten.
        foreach (var batch in sellable)
        {
            if (remaining == 0) break;

            var already = taken.GetValueOrDefault(batch.Id);
            var spare = Math.Min(remaining, batch.QtyOnHand - already);

            if (spare <= 0) continue;

            taken[batch.Id] = already + spare;
            remaining -= spare;
        }

        // Nearest expiry first, as they were read.
        foreach (var batch in sellable)
        {
            if (taken.TryGetValue(batch.Id, out var units_) && units_ > 0)
                allocations.Add(new Allocation(batch, units_));
        }

        return (allocations, remaining);
    }

    /// <summary>
    /// Every batch currently on the shelf — the Stock Register's source. Reads the
    /// same Batch.QtyOnHand that Product.StockOnHand, Low Stock and Expiring Soon
    /// already read, so there is only ever one place stock is calculated from.
    /// </summary>
    public async Task<List<Batch>> GetAllBatchesAsync(bool includeZeroStock = false)
    {
        await using var db = await factory.CreateDbContextAsync();

        var q = db.Batches.AsNoTracking().Include(b => b.Product).Where(b => !b.IsDeleted);

        // The stock register can show batches that have run down to nothing;
        // everywhere else only wants what can actually be sold.
        if (!includeZeroStock) q = q.Where(b => b.QtyOnHand > 0);

        return await q.OrderBy(b => b.Product.Name).ThenBy(b => b.ExpiryDate).ToListAsync();
    }

    /// <summary>Receives a supplier consignment. This is the only way stock enters the system.</summary>
    public async Task<StockEntry> ReceiveStockAsync(StockEntry entry, IEnumerable<StockEntryItem> items)
    {
        var received = items.ToList();

        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();

        entry.EntryNo = await NumberService.NextAsync(db, NumberService.StockEntry);
        entry.TotalAmount = 0;
        db.StockEntries.Add(entry);

        foreach (var item in received)
        {
            // A minus anywhere on a goods-inward line is a delivery that takes
            // stock away or a price that pays the shop to sell. Refuse the whole
            // entry rather than receive part of it — the transaction is undone.
            //
            // A positive quantity with a negative free quantity used to pass the
            // "nothing on this line" check below and drain the shelf.
            if (item.Quantity < 0 || item.FreeQuantity < 0)
                throw new InvalidOperationException(
                    $"{item.BatchNo}: quantities cannot be negative " +
                    $"({item.Quantity} received, {item.FreeQuantity} free).");

            if (item.Mrp < 0 || item.PurchaseRate < 0)
                throw new InvalidOperationException(
                    $"{item.BatchNo}: prices cannot be negative " +
                    $"(MRP {item.Mrp:0.00}, rate {item.PurchaseRate:0.00}).");

            if (item.Quantity <= 0 && item.FreeQuantity <= 0)
            {
                logger.LogWarning("{EntryNo}: skipped {BatchNo} — no quantity on the line.", entry.EntryNo, item.BatchNo);
                continue;
            }

            item.StockEntryId = entry.Id;
            db.StockEntryItems.Add(item);
            entry.TotalAmount += item.Quantity * item.PurchaseRate;

            // Receiving the same drug and batch number again ADDS to what is on the
            // shelf — it never replaces it. Whether the quantity was keyed in or
            // read from a vendor file, a second delivery of batch B123 leaves you
            // holding both. Overwriting here would quietly destroy stock.
            var batch = await db.Batches.FirstOrDefaultAsync(
                b => b.ProductId == item.ProductId && b.BatchNo == item.BatchNo && !b.IsDeleted);

            if (batch is null)
            {
                db.Batches.Add(new Batch
                {
                    ProductId = item.ProductId,
                    BatchNo = item.BatchNo,
                    ExpiryDate = item.ExpiryDate,
                    Mrp = item.Mrp,
                    PurchaseRate = item.PurchaseRate,
                    UnitsPerPack = Math.Max(1, item.UnitsPerPack),
                    QtyOnHand = item.UnitsReceived,
                    SupplierName = entry.SupplierName,
                    SupplierInvoiceNo = entry.SupplierInvoiceNo,
                    PacksReceived = item.Quantity,
                    FreePacks = item.FreeQuantity,
                    ReceivedOn = entry.EntryDate
                });
            }
            else
            {
                batch.QtyOnHand += item.UnitsReceived;

                // A second delivery of the same batch adds to what it cost, so the
                // scheme on it stays true rather than being replaced.
                batch.PacksReceived += item.Quantity;
                batch.FreePacks += item.FreeQuantity;
                batch.SupplierInvoiceNo = entry.SupplierInvoiceNo ?? batch.SupplierInvoiceNo;

                // Price and expiry take the newest consignment's values; the pack
                // size does not, because stock already counted in the old units
                // would be silently repriced.
                batch.Mrp = item.Mrp;
                batch.PurchaseRate = item.PurchaseRate;
                batch.ExpiryDate = item.ExpiryDate;
            }
        }

        await db.SaveChangesAsync();
        await tx.CommitAsync();

        logger.LogInformation("Stock entry {EntryNo} received from {Supplier}.", entry.EntryNo, entry.SupplierName ?? "(no supplier)");
        return entry;
    }

    /// <summary>
    /// Corrects what a batch holds and records why. The audit row is written in
    /// the same transaction as the change, so a correction can never happen
    /// without leaving a trail.
    /// </summary>
    public async Task<StockAdjustment> AdjustStockAsync(
        Guid batchId, int newQuantity, AdjustmentReason reason, string? notes = null, string? by = null)
    {
        if (newQuantity < 0)
            throw new InvalidOperationException("A batch cannot hold less than nothing.");

        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();

        var batch = await db.Batches.Include(b => b.Product).FirstOrDefaultAsync(b => b.Id == batchId)
                    ?? throw new InvalidOperationException("That batch no longer exists.");

        if (batch.QtyOnHand == newQuantity)
            throw new InvalidOperationException("That is the quantity already recorded — nothing to correct.");

        var adjustment = new StockAdjustment
        {
            BatchId = batch.Id,
            ProductId = batch.ProductId,
            ProductName = batch.Product.Name,
            BatchNo = batch.BatchNo,
            QuantityBefore = batch.QtyOnHand,
            QuantityAfter = newQuantity,
            Reason = reason,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            AdjustedBy = by
        };

        batch.QtyOnHand = newQuantity;
        db.StockAdjustments.Add(adjustment);

        await db.SaveChangesAsync();
        await tx.CommitAsync();

        logger.LogInformation("Stock corrected: {Product} batch {Batch} {Before} → {After} ({Reason}).",
            adjustment.ProductName, adjustment.BatchNo, adjustment.QuantityBefore, adjustment.QuantityAfter, reason);

        return adjustment;
    }

    /// <summary>
    /// Puts stock on the shelf from the counter, for a medicine that is
    /// physically there but not in the system.
    ///
    /// Only the pack count and the MRP are needed — the MRP because nothing can
    /// be priced without it. A missing batch number gets a traceable one of our
    /// own, and a missing expiry is taken as two years out. Both the entry and
    /// the batch are flagged provisional: purchases will not tie out against
    /// sales until the real supplier bill is reconciled against them, and that
    /// is a deliberate trade for being able to serve the patient in front of you.
    /// </summary>
    public async Task<Batch> QuickAddStockAsync(
        Guid productId, int packs, decimal mrp,
        string? batchNo = null, DateTime? expiry = null,
        decimal purchaseRate = 0m, string? by = null)
    {
        if (packs <= 0) throw new InvalidOperationException("Enter how many packs are on the shelf.");
        if (mrp <= 0) throw new InvalidOperationException("Enter the MRP printed on the pack — nothing can be sold without it.");

        if (purchaseRate < 0)
            throw new InvalidOperationException("The rate paid cannot be negative. Leave it at zero if you do not know it.");

        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();

        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == productId)
                      ?? throw new InvalidOperationException("That medicine no longer exists.");

        var perPack = Math.Max(1, product.UnitsPerPack);
        var today = clock.Now.Date;

        var entry = new StockEntry
        {
            EntryNo = await NumberService.NextAsync(db, NumberService.StockEntry),
            EntryDate = today,
            SupplierName = null,
            IsProvisional = true,
            EnteredBy = by,
            Notes = "Entered at the counter — no supplier bill yet."
        };

        var batch = new Batch
        {
            ProductId = product.Id,
            BatchNo = string.IsNullOrWhiteSpace(batchNo)
                ? $"CTR-{clock.Now:yyMMdd-HHmmss}"
                : batchNo.Trim(),
            ExpiryDate = expiry?.Date ?? today.AddYears(2),
            Mrp = mrp,
            PurchaseRate = purchaseRate,
            QtyOnHand = packs * perPack,
            UnitsPerPack = perPack,
            PacksReceived = packs,
            ReceivedOn = today,
            IsProvisional = true
        };

        entry.Items.Add(new StockEntryItem
        {
            ProductId = product.Id,
            BatchNo = batch.BatchNo,
            ExpiryDate = batch.ExpiryDate,
            Quantity = packs,
            UnitsPerPack = perPack,
            PurchaseRate = purchaseRate,
            Mrp = mrp
        });

        db.StockEntries.Add(entry);
        db.Batches.Add(batch);

        await db.SaveChangesAsync();
        await tx.CommitAsync();

        logger.LogInformation("Counter stock: {Qty} unit(s) of {Product} as batch {Batch} (provisional, by {By}).",
            batch.QtyOnHand, product.Name, batch.BatchNo, by ?? "unknown");

        return batch;
    }

    /// <summary>
    /// Batches holding less than one full pack — the tail ends of opened strips.
    ///
    /// They sit there until they expire unless someone happens to want exactly
    /// that many, so they are worth pushing first or writing off deliberately
    /// rather than quietly.
    /// </summary>
    public async Task<List<Batch>> GetPartPacksAsync()
    {
        await using var db = await factory.CreateDbContextAsync();

        return await db.Batches
            .AsNoTracking()
            .Include(b => b.Product)
            .Where(b => !b.IsDeleted && b.QtyOnHand > 0 && b.UnitsPerPack > 1 && b.QtyOnHand < b.UnitsPerPack)
            .OrderBy(b => b.ExpiryDate)
            .ToListAsync();
    }

    /// <summary>
    /// Everything put on the shelf at the counter and not yet matched to a
    /// supplier bill. This is the list to work through when reconciling.
    /// </summary>
    public async Task<List<Batch>> GetProvisionalBatchesAsync()
    {
        await using var db = await factory.CreateDbContextAsync();

        return await db.Batches
            .AsNoTracking()
            .Include(b => b.Product)
            .Where(b => !b.IsDeleted && b.IsProvisional)
            .OrderByDescending(b => b.ReceivedOn)
            .ToListAsync();
    }

    /// <summary>
    /// How many batches of this medicine were received under a different
    /// units-per-pack than it now says, and what re-counting them would do.
    ///
    /// This is the shape of the "9 tablets took 9 strips" fault: a batch keeps
    /// the pack size it arrived with, so correcting the medicine alone leaves
    /// the stock on the shelf still being sold by the strip.
    /// </summary>
    public async Task<RepackPreview> PreviewRepackAsync(Guid productId, int unitsPerPack)
    {
        await using var db = await factory.CreateDbContextAsync();

        var perPack = Math.Max(1, unitsPerPack);

        var batches = await db.Batches
            .Where(b => b.ProductId == productId && b.QtyOnHand > 0 && b.UnitsPerPack != perPack)
            .ToListAsync();

        return new RepackPreview
        {
            UnitsPerPack = perPack,
            Batches = batches.Count,
            QuantityBefore = batches.Sum(b => b.QtyOnHand),
            QuantityAfter = batches.Sum(b => b.QtyOnHand / Math.Max(1, b.UnitsPerPack) * perPack)
        };
    }

    /// <summary>
    /// Re-counts every batch of a medicine that was received under the wrong
    /// units-per-pack: 59 packs recorded as 59 units becomes 885 tablets.
    ///
    /// The packs on the shelf do not change — only what the software believes
    /// one of them holds. Each batch still gets its own audit row, because the
    /// numbers move and nobody should have to guess why later.
    /// </summary>
    public async Task<int> RepackAsync(Guid productId, int unitsPerPack, string? by = null)
    {
        var perPack = Math.Max(1, unitsPerPack);

        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();

        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == productId)
                      ?? throw new InvalidOperationException("That medicine no longer exists.");

        var batches = await db.Batches
            .Where(b => b.ProductId == productId && b.UnitsPerPack != perPack)
            .ToListAsync();

        foreach (var batch in batches)
        {
            var packs = batch.QtyOnHand / Math.Max(1, batch.UnitsPerPack);
            var after = packs * perPack;

            if (batch.QtyOnHand != after)
            {
                db.StockAdjustments.Add(new StockAdjustment
                {
                    BatchId = batch.Id,
                    ProductId = product.Id,
                    ProductName = product.Name,
                    BatchNo = batch.BatchNo,
                    QuantityBefore = batch.QtyOnHand,
                    QuantityAfter = after,
                    Reason = AdjustmentReason.EntryError,
                    Notes = $"Pack size corrected: {packs} pack(s) recounted at " +
                            $"{batch.UnitsPerPack} → {perPack} per pack.",
                    AdjustedBy = by
                });
            }

            batch.UnitsPerPack = perPack;
            batch.QtyOnHand = after;
        }

        product.UnitsPerPack = perPack;

        await db.SaveChangesAsync();
        await tx.CommitAsync();

        logger.LogInformation("Repacked {Product}: {Count} batch(es) recounted at {PerPack} per pack.",
            product.Name, batches.Count, perPack);

        return batches.Count;
    }

    /// <summary>The correction trail, newest first.</summary>
    public async Task<List<StockAdjustment>> GetAdjustmentsAsync(int take = 200)
    {
        await using var db = await factory.CreateDbContextAsync();

        return await db.StockAdjustments
            .AsNoTracking()
            .OrderByDescending(a => a.AdjustedOn)
            .Take(take)
            .ToListAsync();
    }

    // ── Sales ──────────────────────────────────────────────────────────────

    /// <summary>
    /// Saves a bill: validates stock, computes GST out of the MRP, deducts the
    /// batches and records any Schedule H1 lines. All or nothing.
    ///
    /// Retries on <see cref="DbUpdateConcurrencyException"/>
    /// (SAAS_MIGRATION.md finding 2 — two counters selling the last strip of a
    /// batch at once). The desktop version read QtyOnHand, checked it, and
    /// wrote the reduced figure with nothing stopping two callers from doing
    /// that against the same starting value and driving stock negative. Now
    /// every Batch carries a concurrency token (see AppDbContext), so the
    /// second writer's SaveChangesAsync throws instead of succeeding wrongly;
    /// retrying re-reads QtyOnHand fresh and re-validates against it, which is
    /// a live re-check against current stock rather than a blind repeat.
    /// </summary>
    /// <param name="concession">The counter's concession in rupees, checked against the limit in
    /// Settings and spread over the lines, so each line's GST is on what was actually charged.
    /// It replaces any per-line discount. Null keeps the lines' own discount percentages -
    /// for callers inside the server only.</param>
    public async Task<Sale> SaveSaleAsync(Sale sale, IReadOnlyList<SaleLine> lines, ConcessionGrant? concession = null)
    {
        if (lines.Count == 0) throw new InvalidOperationException("Add at least one medicine to the bill.");

        // A bill raised from a visit belongs to that visit's patient: the counter may send
        // the visit alone, and must not pair one patient's visit with another's name.
        if (sale.VisitId is { } visitId)
        {
            await using var db = await factory.CreateDbContextAsync();
            var visitPatient = await db.Visits.AsNoTracking().Where(v => v.Id == visitId && !v.IsDeleted)
                .Select(v => (Guid?)v.PatientId).FirstOrDefaultAsync()
                ?? throw new InvalidOperationException("That OPD visit no longer exists. Choose the patient again.");
            if (sale.PatientId is { } p && p != visitPatient)
                throw new InvalidOperationException("The OPD visit belongs to a different patient. Choose the patient again.");
            sale.PatientId = visitPatient;
        }

        IReadOnlyList<decimal>? shares = null;
        if (concession is not null)
        {
            var gross = lines.Select(l => PackMath.Gross(l.Mrp, l.UnitsPerPack, Math.Max(0, l.Quantity))).ToList();
            var approved = ConcessionRules.Check(concession, gross.Sum());
            shares = GstCalculator.Spread(approved.Amount, gross);
            sale.ConcessionReason = approved.Reason;
            sale.ConcessionBy = approved.By;
        }

        // Ten attempts with jittered backoff, not three immediate ones.
        //
        // Under SQLite one writer ran at a time, so a conflict meant the
        // other caller had just finished and the retry was near-certain to
        // win — three was plenty. SQL Server lets every caller run at once,
        // so several genuinely collide on the same batch row, and retrying
        // instantly means the same crowd colliding again a microsecond
        // later. The jitter is what breaks up the herd; the higher count is
        // what covers a busy counter.
        //
        // This is optimistic concurrency doing its job — nothing is
        // oversold either way. The durable fix is to take an update lock on
        // the batch row while a sale reads it, the way NumberService locks a
        // counter, so callers queue instead of colliding. That is a change
        // to the sale path and deserves its own pass; see
        // docs/SQL_SERVER_MIGRATION.md §1.1 (the reasoning outlived the provider).
        const int maxAttempts = 10;

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await SaveSaleAttemptAsync(sale, lines, shares);
            }
            catch (DbUpdateConcurrencyException) when (attempt < maxAttempts)
            {
                logger.LogWarning(
                    "Sale save hit a stock concurrency conflict, retrying (attempt {Attempt} of {Max}).",
                    attempt, maxAttempts);

                await Task.Delay(Random.Shared.Next(15, 60) * attempt);
            }
        }
    }

    private async Task<Sale> SaveSaleAttemptAsync(Sale sale, IReadOnlyList<SaleLine> lines, IReadOnlyList<decimal>? shares)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();

        var computed = new List<LineAmounts>(lines.Count);

        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];
            var batch = await db.Batches.FirstOrDefaultAsync(b => b.Id == line.BatchId)
                        ?? throw new InvalidOperationException($"Batch not found for {line.ProductName}.");

            if (line.Quantity <= 0)
                throw new InvalidOperationException($"Quantity must be at least 1 for {line.ProductName}.");

            // A negative price hands money over with the medicine; a negative
            // discount is a surcharge nobody agreed to. Neither reaches a bill.
            if (line.Mrp < 0)
                throw new InvalidOperationException($"The price of {line.ProductName} cannot be negative.");

            if (line.DiscountPercent < 0 || line.DiscountPercent > 100)
                throw new InvalidOperationException(
                    $"The discount on {line.ProductName} must be between 0 and 100 percent.");

            if (line.GstRate < 0)
                throw new InvalidOperationException($"The GST rate on {line.ProductName} cannot be negative.");

            if (batch.QtyOnHand < line.Quantity)
                throw new InvalidOperationException(
                    $"Only {PackMath.Describe(batch.QtyOnHand, batch.UnitsPerPack, line.PackLabel)} " +
                    $"left of {line.ProductName} (batch {batch.BatchNo}).");

            var amounts = shares is null
                ? GstCalculator.Line(line.Mrp, line.UnitsPerPack, line.Quantity, line.DiscountPercent, line.GstRate)
                : GstCalculator.LineWithDiscount(line.Mrp, line.UnitsPerPack, line.Quantity, shares[index], line.GstRate);
            computed.Add(amounts);

            batch.QtyOnHand -= line.Quantity;

            db.SaleItems.Add(new SaleItem
            {
                SaleId = sale.Id,
                ProductId = line.ProductId,
                BatchId = line.BatchId,
                ProductName = line.ProductName,
                BatchNo = line.BatchNo,
                ExpiryDate = line.ExpiryDate,
                HsnCode = line.HsnCode,
                Quantity = line.Quantity,
                UnitsPerPack = line.UnitsPerPack,
                PackLabel = line.PackLabel,
                Mrp = line.Mrp,
                DiscountPercent = shares is null ? line.DiscountPercent
                    : amounts.Gross == 0 ? 0 : Math.Round(amounts.Discount * 100m / amounts.Gross, 2),
                GstRate = line.GstRate,
                TaxableAmount = amounts.Taxable,
                GstAmount = amounts.Gst,
                LineTotal = amounts.Net
            });

            if (line.Schedule == DrugSchedule.H1)
            {
                db.H1Register.Add(new H1RegisterEntry
                {
                    SoldOn = sale.BillDate,
                    BillNo = sale.BillNo,
                    ProductName = line.ProductName,
                    BatchNo = line.BatchNo,
                    Quantity = line.Quantity,
                    PatientName = sale.CustomerName,
                    DoctorName = sale.DoctorName
                });
            }
        }

        var bill = GstCalculator.Bill(computed);
        sale.GrossAmount = bill.Gross;
        sale.DiscountAmount = bill.Discount;
        sale.TaxableAmount = bill.Taxable;
        sale.CgstAmount = bill.Cgst;
        sale.SgstAmount = bill.Sgst;
        sale.RoundOff = bill.RoundOff;
        sale.NetAmount = bill.Net;
        sale.BillNo = await NumberService.NextAsync(db, NumberService.Bill);

        // The H1 rows were staged before the number existed — backfill them.
        foreach (var h1 in db.ChangeTracker.Entries<H1RegisterEntry>()
                             .Where(e => e.State == EntityState.Added))
        {
            h1.Entity.BillNo = sale.BillNo;
        }

        db.Sales.Add(sale);
        await db.SaveChangesAsync();
        await tx.CommitAsync();

        logger.LogInformation("Bill {BillNo} saved: {Lines} line(s), net {Net:0.00}, {PaymentMode}.",
            sale.BillNo, lines.Count, sale.NetAmount, sale.PaymentMode);

        return sale;
    }

    /// <param name="withPatient">Loads the patient record too — the printed bill
    /// shows their phone. Off for the API, which returns the sale as it is.</param>
    public async Task<Sale?> GetSaleAsync(Guid id, bool withPatient = false)
    {
        await using var db = await factory.CreateDbContextAsync();
        var sales = db.Sales.Include(s => s.Items).AsQueryable();
        if (withPatient) sales = sales.Include(s => s.Patient);
        return await sales.FirstOrDefaultAsync(s => s.Id == id);
    }

    /// <summary>Every medicine bill for a patient, newest first, regardless of date.</summary>
    public async Task<List<Sale>> GetSalesByPatientAsync(Guid patientId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Sales.AsNoTracking().Include(s => s.Items)
            .Where(s => s.PatientId == patientId)
            .OrderByDescending(s => s.BillDate)
            .ToListAsync();
    }

    /// <summary>
    /// Finds a bill by number or customer across all dates. A walk-in sale has no
    /// patient record, so the bill number and the name on it are the only handles
    /// anyone has when they come back asking for a copy.
    /// </summary>
    public async Task<List<Sale>> SearchSalesAsync(string? term, int take = 100)
    {
        await using var db = await factory.CreateDbContextAsync();
        var q = db.Sales.AsNoTracking().Include(s => s.Items).AsQueryable();

        if (!string.IsNullOrWhiteSpace(term))
        {
            term = term.Trim();
            var pattern = SearchText.Pattern(term);

            q = q.Where(s => EF.Functions.Like(s.BillNo.ToLower(), pattern)
                          || EF.Functions.Like(s.CustomerName.ToLower(), pattern));
        }

        return await q.OrderByDescending(s => s.BillDate).Take(take).ToListAsync();
    }

    public Task<List<Sale>> GetSalesAsync(DateTime date, bool withItems = true) => GetSalesAsync(date, date, withItems);

    /// <summary>Sales whose bill date falls within [from, to], both dates inclusive.</summary>
    /// <param name="withItems">False when only the bills' totals are wanted (collections,
    /// the day book's cards, the dashboard): a month's bills with their lines is several
    /// times the rows, read for nothing.</param>
    public async Task<List<Sale>> GetSalesAsync(DateTime from, DateTime to, bool withItems = true)
    {
        await using var db = await factory.CreateDbContextAsync();
        var start = from.Date;
        var end = to.Date.AddDays(1);

        var sales = db.Sales.AsNoTracking().Where(s => s.BillDate >= start && s.BillDate < end);
        if (withItems) sales = sales.Include(s => s.Items);
        return await sales.OrderByDescending(s => s.BillDate).ToListAsync();
    }

    /// <summary>How many lines each bill of a date range has, counted by the database - for the
    /// day book, which shows the count but nothing else of the lines (a month is thousands).</summary>
    public async Task<Dictionary<Guid, int>> GetSaleLineCountsAsync(DateTime from, DateTime to)
    {
        await using var db = await factory.CreateDbContextAsync();
        var start = from.Date;
        var end = to.Date.AddDays(1);

        // From the bills (clinic + date index), each counted through the lines' SaleId index -
        // never the other way round, which can scan every clinic's lines.
        return await db.Sales.AsNoTracking()
            .Where(s => s.BillDate >= start && s.BillDate < end)
            .Select(s => new { s.Id, Lines = s.Items.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Lines);
    }

    /// <summary>One product with its batches. The counter needs a single
    /// product by id often enough that fetching the catalogue and searching
    /// it client-side was, at three hundred products, downloading nearly two
    /// megabytes to answer a question about one row.</summary>
    public async Task<Product?> GetProductAsync(Guid id)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Products.AsNoTracking().Include(p => p.Batches)
            .FirstOrDefaultAsync(p => p.Id == id && !p.IsDeleted);
    }

    /// <summary>
    /// Every medicine a prescription's lines could mean: the one picked from the catalogue, or,
    /// for one written by hand ("Dolo 650 mg"), what a search finds for it as written and by its
    /// first word - the strength is a field of its own here. Which of them a hand-written line
    /// means is the counter's rule; these are the candidates, in line order, each once.
    /// </summary>
    public async Task<List<Product>> MatchProductsAsync(IReadOnlyList<(Guid? ProductId, string MedicineName)> lines)
    {
        var ids = lines.Select(l => l.ProductId).OfType<Guid>().Distinct().ToList();
        Dictionary<Guid, Product> byId = [];
        if (ids.Count > 0)
        {
            await using var db = await factory.CreateDbContextAsync();
            byId = await db.Products.AsNoTracking().Include(p => p.Batches)
                .Where(p => ids.Contains(p.Id) && !p.IsDeleted).ToDictionaryAsync(p => p.Id);
        }

        var found = new List<Product>();
        var seen = new HashSet<Guid>();
        var searched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (productId, name) in lines)
        {
            if (productId is { } id)
            {
                if (byId.TryGetValue(id, out var picked) && seen.Add(id)) found.Add(picked);
                continue;
            }
            foreach (var term in new[] { name.Trim(), name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "" })
            {
                if (term.Length == 0 || !searched.Add(term)) continue;
                found.AddRange((await SearchProductsAsync(term, 10)).Where(p => seen.Add(p.Id)));
            }
        }
        return found;
    }

    /// <summary>
    /// The catalogue as a picker needs it: what a medicine is called and how
    /// it is dispensed, with the price of the batch that would actually go
    /// out — and **not** every batch of every product.
    ///
    /// The full product list carries its batches because the counter prices
    /// from them. A name picker does not, and shipping them anyway meant a
    /// consultation screen downloading 1.7 MB to populate a dropdown.
    /// </summary>
    public async Task<List<CatalogueEntry>> GetCatalogueAsync()
    {
        await using var db = await factory.CreateDbContextAsync();

        return await db.Products.AsNoTracking()
            .Where(p => !p.IsDeleted && p.IsActive)
            // Same ordering as the counter search, and for the same reason:
            // 5 mg has to come before 10 mg wherever a dose is picked.
            .OrderBy(p => p.Name)
            .ThenBy(p => p.StrengthValue == null)
            .ThenBy(p => p.StrengthValue)
            .ThenBy(p => p.PackSize)
            .Select(p => new CatalogueEntry
            {
                Id = p.Id,
                Name = p.Name,
                GenericName = p.GenericName,
                Manufacturer = p.Manufacturer,
                Strength = p.Strength,
                StrengthValue = p.StrengthValue,
                PackSize = p.PackSize,
                UnitsPerPack = p.UnitsPerPack,
                AllowLooseSale = p.AllowLooseSale,
                DispensingUnit = p.DispensingUnit,
                GstRate = p.GstRate,
                Schedule = p.Schedule,
                StockOnHand = p.Batches.Where(b => !b.IsDeleted).Sum(b => b.QtyOnHand),
                NextBatchMrp = p.Batches
                    .Where(b => !b.IsDeleted && b.QtyOnHand > 0)
                    .OrderBy(b => b.ExpiryDate)
                    .Select(b => (decimal?)b.Mrp)
                    .FirstOrDefault()
            })
            .ToListAsync();
    }

    /// <summary>
    /// Net revenue per day over [from, to] inclusive, Completed sales only —
    /// summed in the database. The dashboard's trend needs fourteen numbers,
    /// not fourteen days of bills.
    ///
    /// A bill put on an IP bill took no money at the counter, so it is left out: that
    /// money arrives later as IP payments, and counting it here as well would count it twice.
    /// </summary>
    public async Task<Dictionary<DateTime, decimal>> GetDailyNetAsync(DateTime from, DateTime to)
    {
        await using var db = await factory.CreateDbContextAsync();
        var start = from.Date;
        var end = to.Date.AddDays(1);

        var rows = await db.Sales.AsNoTracking()
            .Where(s => !s.IsDeleted && s.Status == SaleStatus.Completed
                     && s.BillDate >= start && s.BillDate < end)
            .Where(s => s.AdmissionId == null)
            .GroupBy(s => s.BillDate.Date)
            .Select(g => new { Day = g.Key, Net = g.Sum(s => s.NetAmount) })
            .ToListAsync();

        return rows.ToDictionary(r => r.Day, r => r.Net);
    }

    /// <summary>
    /// GST totalled per slab, over [from, to] inclusive — aggregated in the
    /// database rather than by loading the period's sales.
    ///
    /// The obvious version pulls every Sale with its Items and groups them
    /// in memory. Over a financial year that is five thousand bills and
    /// nineteen thousand lines materialised as objects to produce five rows
    /// of output, and it is the slowest thing in the application by an order
    /// of magnitude. The database can do the grouping; the network only has
    /// to carry the answer.
    ///
    /// Only Completed sales count — a returned or cancelled bill is not a
    /// taxable supply.
    /// </summary>
    public async Task<List<GstSlabTotal>> GetGstTotalsAsync(DateTime from, DateTime to)
    {
        await using var db = await factory.CreateDbContextAsync();
        var start = from.Date;
        var end = to.Date.AddDays(1);

        return await db.SaleItems.AsNoTracking()
            .Where(i => !i.IsDeleted
                     && i.Sale.Status == SaleStatus.Completed
                     && i.Sale.BillDate >= start && i.Sale.BillDate < end)
            .GroupBy(i => i.GstRate)
            .Select(g => new GstSlabTotal
            {
                GstRate = g.Key,
                Taxable = g.Sum(i => i.TaxableAmount),
                Gst = g.Sum(i => i.GstAmount)
            })
            .OrderBy(g => g.GstRate)
            .ToListAsync();
    }

    /// <summary>Schedule H1 statutory register entries within [from, to], both dates inclusive.</summary>
    public async Task<List<H1RegisterEntry>> GetH1RegisterAsync(DateTime from, DateTime to)
    {
        await using var db = await factory.CreateDbContextAsync();
        var start = from.Date;
        var end = to.Date.AddDays(1);

        return await db.H1Register
            .AsNoTracking()
            .Where(h => h.SoldOn >= start && h.SoldOn < end)
            .OrderBy(h => h.SoldOn)
            .ToListAsync();
    }

    // ── Alerts ─────────────────────────────────────────────────────────────

    public async Task<List<Batch>> GetExpiringAsync(int withinDays = 90)
    {
        await using var db = await factory.CreateDbContextAsync();
        var cutoff = clock.Now.Date.AddDays(withinDays);

        return await db.Batches.AsNoTracking().Include(b => b.Product)
            .Where(b => !b.IsDeleted && b.QtyOnHand > 0 && b.ExpiryDate <= cutoff)
            .OrderBy(b => b.ExpiryDate)
            .ToListAsync();
    }

    /// <summary>
    /// Products at or below their reorder level.
    ///
    /// The comparison happens in the database. Written the obvious way —
    /// load every active product with its batches, then filter on the
    /// computed <see cref="Product.StockOnHand"/> — it materialised 231
    /// products and 1,677 batches to find the 5 that were actually low, and
    /// it did that on every dashboard load. The correlated sum below is the
    /// same arithmetic <see cref="Product.StockOnHand"/> does, expressed
    /// where the rows already are.
    ///
    /// Batches are still included on what comes back: callers read
    /// StockOnHand off the result, and it is only a handful of rows by then.
    /// </summary>
    public async Task<List<Product>> GetLowStockAsync()
    {
        await using var db = await factory.CreateDbContextAsync();

        return await db.Products.AsNoTracking().Include(p => p.Batches)
            .Where(p => !p.IsDeleted && p.IsActive && p.ReorderLevel > 0)
            .Where(p => p.Batches.Where(b => !b.IsDeleted).Sum(b => b.QtyOnHand) <= p.ReorderLevel)
            .OrderBy(p => p.Name)
            .ToListAsync();
    }
}
