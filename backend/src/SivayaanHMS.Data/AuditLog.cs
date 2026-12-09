using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;

namespace SivayaanHMS.Data;

/// <summary>
/// The cancellation audit log: every cancel in the clinic writes one <see cref="AuditEntry"/>
/// in the same save as the cancellation, so there is never a cancellation without its entry
/// or an entry for something that did not happen.
/// </summary>
public static class AuditLog
{
    /// <summary>The reason, trimmed - refused when blank: every cancellation says why.</summary>
    public static string RequireReason(string? reason, string what)
        => string.IsNullOrWhiteSpace(reason) ? throw new InvalidOperationException($"Say why {what}.") : reason.Trim();

    public static void Cancelled(AppDbContext db, DateTime at, string? by, string module, string action,
        Guid recordId, string reference, Guid? patientId, string? patientName, decimal amount, string reason)
        => db.AuditLog.Add(new AuditEntry
        {
            At = at, By = string.IsNullOrWhiteSpace(by) ? "-" : by.Trim(), Module = module, Action = action,
            RecordId = recordId, Reference = reference, PatientId = patientId, PatientName = patientName ?? "",
            Amount = amount, Reason = reason,
        });
}

/// <summary>Reads the cancellation audit log for the Reports screen.</summary>
public class AuditService(IDbContextFactory<AppDbContext> factory)
{
    public async Task<List<AuditEntry>> GetAsync(DateTime from, DateTime to)
    {
        await using var db = await factory.CreateDbContextAsync();
        var end = to.Date.AddDays(1);
        return await db.AuditLog.AsNoTracking()
            .Where(a => a.At >= from.Date && a.At < end)
            .OrderByDescending(a => a.At)
            .ToListAsync();
    }
}
