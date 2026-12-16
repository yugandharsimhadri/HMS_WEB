using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;

namespace SivayaanHMS.Data;

/// <summary>How a module other than the pharmacy moves stock. Runs on the caller's context, so the
/// count and whatever it was for are saved together or not at all.</summary>
public static class Stock
{
    /// <summary>Takes units out of one batch, the way a pharmacy sale would. The batch's row
    /// version makes two people taking the last one at once a conflict, not a minus.</summary>
    /// <param name="what">The medicine, for the message when there is none left.</param>
    /// <param name="purpose">What it is for, finishing "No stock left of X (batch B) to ...".</param>
    public static async Task TakeFromBatchAsync(AppDbContext db, Guid batchId, int units, string? what, string purpose)
    {
        var batch = await db.Batches.FirstOrDefaultAsync(b => b.Id == batchId)
                    ?? throw new InvalidOperationException($"Batch not found for {what}.");

        if (batch.QtyOnHand < units)
            throw new InvalidOperationException($"No stock left of {what} (batch {batch.BatchNo}) to {purpose}.");

        batch.QtyOnHand -= units;
    }
}
