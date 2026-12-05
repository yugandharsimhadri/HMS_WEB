using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;

namespace SivayaanHMS.Data;

/// <summary>One concession given on one bill, for the Concessions report.</summary>
/// <param name="BillAmount">The bill the concession was taken off, before it.</param>
public sealed record ConcessionEntry(
    DateTime On, ConcessionBill Bill, string BillNo, string Patient,
    decimal BillAmount, decimal Concession, string? Reason, string? By)
{
    public decimal Percent => BillAmount <= 0 ? 0 : Math.Round(Concession * 100m / BillAmount, 1);
}

/// <summary>
/// Every concession given in a date range, across every kind of bill - what the clinic
/// gave away, why, and who gave it. Cancelled or deleted bills are left out: nothing
/// was given on them. A dental case is dated by when it started, since its concession
/// is on the whole case.
/// </summary>
public class ConcessionLedger(IDbContextFactory<AppDbContext> factory)
{
    public async Task<List<ConcessionEntry>> GetAsync(DateTime from, DateTime to)
    {
        var start = from.Date;
        var end = to.Date.AddDays(1);
        await using var db = await factory.CreateDbContextAsync();
        var rows = new List<ConcessionEntry>();

        rows.AddRange((await db.Visits.AsNoTracking()
            .Where(v => v.FeePaid && v.FeeConcession > 0 && v.FeePaidOn >= start && v.FeePaidOn < end)
            .Select(v => new { On = v.FeePaidOn!.Value, v.FeeReceiptNo, v.Patient.Name, v.Fee, v.FeeConcession, v.FeeConcessionReason, v.FeeConcessionBy })
            .ToListAsync())
            .Select(v => new ConcessionEntry(v.On, ConcessionBill.Opd, v.FeeReceiptNo ?? "", v.Name, v.Fee, v.FeeConcession, v.FeeConcessionReason, v.FeeConcessionBy)));

        rows.AddRange((await db.Sales.AsNoTracking()
            .Where(s => s.DiscountAmount > 0 && s.Status == SaleStatus.Completed && s.BillDate >= start && s.BillDate < end)
            .Select(s => new { s.BillDate, s.BillNo, s.CustomerName, s.GrossAmount, s.DiscountAmount, s.ConcessionReason, s.ConcessionBy })
            .ToListAsync())
            .Select(s => new ConcessionEntry(s.BillDate, ConcessionBill.Pharmacy, s.BillNo, s.CustomerName, s.GrossAmount, s.DiscountAmount, s.ConcessionReason, s.ConcessionBy)));

        rows.AddRange((await db.DiagnosticBills.AsNoTracking()
            .Where(b => b.Discount > 0 && b.BillDate >= start && b.BillDate < end)
            .Select(b => new { b.BillDate, b.BillNo, b.PatientName, b.TotalAmount, b.Discount, b.ConcessionReason, b.ConcessionBy })
            .ToListAsync())
            .Select(b => new ConcessionEntry(b.BillDate, ConcessionBill.Diagnostics, b.BillNo, b.PatientName, b.TotalAmount, b.Discount, b.ConcessionReason, b.ConcessionBy)));

        rows.AddRange((await db.LabOrders.AsNoTracking()
            .Where(o => o.Concession > 0 && o.OrderDate >= start && o.OrderDate < end)
            .Select(o => new { o.OrderDate, o.OrderNo, o.PatientName, Bill = o.TotalAmount - o.Discount, o.Concession, o.ConcessionReason, o.ConcessionBy })
            .ToListAsync())
            .Select(o => new ConcessionEntry(o.OrderDate, ConcessionBill.Lab, o.OrderNo, o.PatientName, o.Bill, o.Concession, o.ConcessionReason, o.ConcessionBy)));

        rows.AddRange((await db.ProcedureBills.AsNoTracking()
            .Where(b => b.Discount > 0 && b.BillDate >= start && b.BillDate < end)
            .Select(b => new { b.BillDate, b.BillNo, b.PatientName, b.TotalAmount, b.Discount, b.ConcessionReason, b.ConcessionBy })
            .ToListAsync())
            .Select(b => new ConcessionEntry(b.BillDate, ConcessionBill.Procedures, b.BillNo, b.PatientName, b.TotalAmount, b.Discount, b.ConcessionReason, b.ConcessionBy)));

        var dental = await db.DentalCases.AsNoTracking().AsSplitQuery()
            .Include(c => c.Sittings).Include(c => c.Replacements)
            .Where(c => c.Concession > 0 && c.Status != DentalCaseStatus.Cancelled && c.StartedOn >= start && c.StartedOn < end)
            .ToListAsync();
        rows.AddRange(dental.Select(c => new ConcessionEntry(c.StartedOn, ConcessionBill.Dental,
            c.ProcedureName ?? c.PackageName ?? "Dental case", c.PatientName, c.GrossCost, c.Concession, c.ConcessionReason, c.ConcessionBy)));

        rows.AddRange((await db.IpBills.AsNoTracking()
            .Where(b => b.Discount > 0 && b.Status == IpBillStatus.Final && b.BilledOn >= start && b.BilledOn < end)
            .Select(b => new { b.BilledOn, b.BillNo, b.Admission.Patient.Name, Bill = b.Gross + b.Gst, b.Discount, b.DiscountReason, b.ConcessionBy })
            .ToListAsync())
            .Select(b => new ConcessionEntry(b.BilledOn, ConcessionBill.Inpatient, b.BillNo, b.Name, b.Bill, b.Discount, b.DiscountReason, b.ConcessionBy)));

        return rows.OrderBy(r => r.On).ToList();
    }
}
