using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;

namespace SivayaanHMS.Data;

/// <summary>
/// The consultation that comes with a health package (sold on a Diagnostics bill) or a lab package
/// (sold on a lab order), and the OPD visit that uses it.
///
/// It is used by the one visit, not cancelled, that points at the bill or order - so cancelling
/// that visit gives the consultation back. Three modules ask about it; this is the one answer.
/// </summary>
public static class PackageCover
{
    /// <summary>The visit that used the package on a Diagnostics bill, or nulls while it is unused.</summary>
    public static Task<(string? VisitNo, DateTime? On)> UsedForBillAsync(AppDbContext db, Guid billId)
        => FirstAsync(db.Visits.AsNoTracking().Where(v => v.PackageBillId == billId && v.Status != VisitStatus.Cancelled));

    /// <summary>The visit that used the package on a lab order, or nulls while it is unused.</summary>
    public static Task<(string? VisitNo, DateTime? On)> UsedForLabOrderAsync(AppDbContext db, Guid orderId)
        => FirstAsync(db.Visits.AsNoTracking().Where(v => v.PackageLabOrderId == orderId && v.Status != VisitStatus.Cancelled));

    private static async Task<(string?, DateTime?)> FirstAsync(IQueryable<Visit> visits)
    {
        var visit = await visits.Select(v => new { v.VisitNo, v.ScheduledOn }).FirstOrDefaultAsync();
        return (visit?.VisitNo, visit?.ScheduledOn);
    }

    /// <summary>A package of this patient's whose consultation is unused, with this doctor and still
    /// in date on the day. The oldest first: the one closest to running out is used first.</summary>
    public static async Task<PackageConsultationCover?> FindUnusedAsync(AppDbContext db, Guid patientId, Guid doctorId, DateTime onDate)
    {
        var day = onDate.Date;
        var next = day.AddDays(1);

        var live = db.Visits.Where(v => v.Status != VisitStatus.Cancelled);
        var usedBills = live.Where(v => v.PackageBillId != null).Select(v => v.PackageBillId!.Value);
        var usedOrders = live.Where(v => v.PackageLabOrderId != null).Select(v => v.PackageLabOrderId!.Value);

        var bill = await db.DiagnosticBills.AsNoTracking()
            .Where(b => b.PatientId == patientId
                        && b.PackageId != null
                        && b.PackageIncludesConsultation
                        && (b.PackageDoctorId == null || b.PackageDoctorId == doctorId)
                        && b.BillDate < next
                        && (b.PackageValidUntil == null || b.PackageValidUntil >= day)
                        && !usedBills.Contains(b.Id))
            .OrderBy(b => b.BillDate)
            .Select(b => new PackageConsultationCover(b.Id, false, b.BillNo, b.PackageName ?? "Health package", b.BillDate, b.PackageValidUntil))
            .FirstOrDefaultAsync();

        var order = await db.LabOrders.AsNoTracking()
            .Where(o => o.PatientId == patientId
                        && o.PackageId != null
                        && o.PackageIncludesConsultation
                        && (o.PackageDoctorId == null || o.PackageDoctorId == doctorId)
                        && o.OrderDate < next
                        && (o.PackageValidUntil == null || o.PackageValidUntil >= day)
                        && !usedOrders.Contains(o.Id))
            .OrderBy(o => o.OrderDate)
            .Select(o => new PackageConsultationCover(o.Id, true, o.OrderNo, o.PackageName ?? "Lab package", o.OrderDate, o.PackageValidUntil))
            .FirstOrDefaultAsync();

        if (bill is null) return order;
        if (order is null) return bill;
        return order.BillDate < bill.BillDate ? order : bill;
    }
}
