using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;

namespace SivayaanHMS.Data;

/// <summary>
/// How a department other than the laboratory asks for tests, follows them and takes them back.
/// (A Diagnostics bill's tests follow the bill instead: <see cref="DiagnosticsLabLink"/>.)
///
/// Runs on the caller's context and leaves the saving to it, so the order and the charge the
/// department makes for it are one transaction - never free tests, or a charge with no test.
/// </summary>
public static class LabOrdering
{
    /// <summary>
    /// A new order for a patient: single tests, a package, or both, at the laboratory's prices and
    /// less the package's saving. Added to the context, not saved.
    /// </summary>
    public static async Task<LabOrder> AddOrderAsync(
        AppDbContext db, DateTime now, Patient patient, Doctor? doctor,
        IReadOnlyList<Guid> reportIds, Guid? packageId, string? remarks)
    {
        LabPackageMaster? package = null;
        List<Guid> inPackage = [];
        var wanted = reportIds.Distinct().ToList();
        if (packageId is { } pid)
        {
            package = await db.LabPackageMasters.AsNoTracking().FirstOrDefaultAsync(p => p.Id == pid && p.Active)
                ?? throw new InvalidOperationException("That test panel is no longer on the list.");
            inPackage = await db.LabPackageReports.AsNoTracking().Where(r => r.PackageId == pid).Select(r => r.ReportId).ToListAsync();
            wanted = inPackage.Union(wanted).ToList();
        }
        if (wanted.Count == 0) throw new InvalidOperationException("Choose at least one test.");

        var reports = await db.LabReports.AsNoTracking().Where(r => wanted.Contains(r.Id) && r.Active).ToListAsync();
        if (reports.Count != wanted.Count) throw new InvalidOperationException("A test chosen is no longer on the lab's list. Choose again.");
        reports = reports.OrderBy(r => wanted.IndexOf(r.Id)).ToList();

        var total = reports.Sum(r => r.Price);
        var discount = package is null ? 0m
            : Math.Min(total, Math.Max(0, reports.Where(r => inPackage.Contains(r.Id)).Sum(r => r.Price) - package.PackagePrice));

        var order = new LabOrder
        {
            Id = Guid.NewGuid(),
            OrderNo = await NumberService.NextAsync(db, NumberService.LabOrder),
            OrderDate = now,
            PatientId = patient.Id, PatientName = patient.Name, PatientNo = patient.PatientNo,
            PackageId = package?.Id, PackageName = package?.Name,
            ReferredBy = doctor?.Name,
            RequestedByDoctorId = doctor?.Id,
            TotalAmount = total, Discount = discount, FinalAmount = total - discount,
            Status = LabOrderStatus.Ordered,
            Remarks = TextRules.NullIfBlank(remarks),
        };
        foreach (var r in reports)
            order.Reports.Add(new LabOrderReport { OrderId = order.Id, ReportId = r.Id, ReportName = r.Name, Price = r.Price, Amount = r.Price });

        db.LabOrders.Add(order);
        return order;
    }

    /// <summary>The order, to change - or the reason it is not there.</summary>
    public static async Task<LabOrder> GetOrderAsync(AppDbContext db, Guid orderId)
        => await db.LabOrders.FirstOrDefaultAsync(o => o.Id == orderId)
           ?? throw new InvalidOperationException("That lab order no longer exists.");

    /// <summary>A dental case's orders the lab has not yet taken a sample for.</summary>
    public static Task<List<LabOrder>> PendingForCaseAsync(AppDbContext db, Guid dentalCaseId)
        => db.LabOrders.Where(o => o.DentalCaseId == dentalCaseId && o.Status == LabOrderStatus.Ordered).ToListAsync();

    /// <summary>Takes an order back, with its reason in the audit log. Whether it still may be is
    /// for the caller to have checked; its charge is the caller's to take off.</summary>
    public static void Cancel(AppDbContext db, LabOrder order, string module, string why, string? by, DateTime now)
    {
        order.IsDeleted = true;
        order.CancelReason = why;
        AuditLog.Cancelled(db, now, by, module, "Lab tests cancelled", order.Id, order.OrderNo,
            order.PatientId, order.PatientName, order.FinalAmount, why);
    }
}
