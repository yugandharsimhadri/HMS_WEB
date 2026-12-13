using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;

namespace SivayaanHMS.Data;

/// <summary>
/// Tests billed at the Diagnostics desk, run by the clinic's own Pathology Lab. With the lab
/// switched on, saving a Diagnostics bill keeps one lab order in step with it
/// (<see cref="LabOrder.DiagnosticBillId"/>): each test that is a lab report goes on the lab's
/// worklist for the sample and results.
///
/// Money rule: the patient pays on the Diagnostics bill. The lab order carries the same
/// amounts for the receipt and the report, but is never counted in the lab's takings -
/// counted once, on the bill (the same as a dentist's lab tests, counted on the case).
///
/// The bill is changed only at Diagnostics. A change follows to the order while the lab has
/// not started on a test; once a sample is collected or a result entered, the test cannot come
/// off the bill unless the lab first marks it not reported.
/// </summary>
public static class DiagnosticsLabLink
{
    /// <summary>One bill line as the lab will run it.</summary>
    private sealed record Wanted(Guid ReportId, string ReportName, decimal Price, decimal Amount);

    /// <summary>
    /// Brings the bill's lab order in line with the bill's tests: creates it, adds and takes
    /// off tests, or removes it when no lab test is left. Runs inside the bill's save.
    /// </summary>
    /// <param name="sendToLab">The Pathology Lab is switched on. When it is off, an order
    /// already made is still kept in step, but no new one is started.</param>
    /// <returns>The lab order, or null when none of the bill's tests goes to the lab.</returns>
    public static async Task<LabOrder?> SyncAsync(
        AppDbContext db, DiagnosticBill bill, IReadOnlyList<DiagnosticBillItem> items, bool sendToLab)
    {
        var order = await db.LabOrders.AsSplitQuery()
            .Include(o => o.Reports).ThenInclude(r => r.Results)
            .FirstOrDefaultAsync(o => o.DiagnosticBillId == bill.Id);
        if (order is null && !sendToLab) return null;

        var wanted = await LabTestsOfAsync(db, items);

        if (order is null)
        {
            if (wanted.Count == 0) return null;
            order = new LabOrder
            {
                Id = Guid.NewGuid(),
                OrderNo = await NumberService.NextAsync(db, NumberService.LabOrder),
                OrderDate = bill.BillDate,
                Status = LabOrderStatus.Ordered,
                DiagnosticBillId = bill.Id,
            };
            db.LabOrders.Add(order);
        }

        // Tests that came off the bill. One the lab has started on cannot quietly vanish from
        // its worklist - unless the lab has already said it will not be reported.
        var keep = wanted.Select(w => w.ReportId).ToHashSet();
        foreach (var line in order.Reports.Where(r => !r.IsCancelled && (r.ReportId is not { } id || !keep.Contains(id))).ToList())
        {
            if (Started(order, line))
                throw new InvalidOperationException(
                    $"The lab has already started on {line.ReportName} ({order.OrderNo}), so it cannot come off this bill. " +
                    "Ask the lab to mark it not reported first.");
            db.LabOrderReports.Remove(line);
            order.Reports.Remove(line);
        }

        // Tests added to the bill, and the price of each kept one as the bill now has it.
        foreach (var w in wanted)
        {
            var line = order.Reports.FirstOrDefault(r => r.ReportId == w.ReportId && !r.IsCancelled);
            if (line is null)
            {
                // Added to the table (its id is already set, so through the order alone it would
                // be taken for an existing row); EF usually puts it in the order's list as well.
                line = new LabOrderReport { OrderId = order.Id, ReportId = w.ReportId, ReportName = w.ReportName };
                db.LabOrderReports.Add(line);
                if (!order.Reports.Contains(line)) order.Reports.Add(line);
            }
            line.Price = w.Price;
            line.Amount = w.Amount;
        }

        // Nothing left for the lab: the order goes, unless the lab has done something on it.
        if (!order.Reports.Any(r => !r.IsCancelled))
        {
            if (order.Reports.Count == 0 || order.Status == LabOrderStatus.Ordered && order.Reports.All(r => !HasResults(r)))
            {
                if (db.Entry(order).State == EntityState.Added) db.LabOrders.Remove(order);
                else
                {
                    order.IsDeleted = true;
                    order.CancelReason = $"No lab test left on Diagnostics bill {bill.BillNo}.";
                }
                return null;
            }
        }

        order.PatientId = bill.PatientId;
        order.PatientName = bill.PatientName;
        order.PatientNo = bill.PatientNo;
        order.VisitId = bill.VisitId;
        order.ReferredBy = bill.ReferredBy ?? await ReferringDoctorAsync(db, bill.VisitId);
        order.DiagnosticBillNo = bill.BillNo;
        order.PaymentMode = bill.PaymentMode;
        order.TransactionNo = bill.TransactionNo;
        order.Remarks = bill.Remarks;
        order.TotalAmount = order.Reports.Where(r => !r.IsCancelled).Sum(r => r.Amount);
        order.Discount = 0;
        order.Concession = 0;
        order.FinalAmount = order.TotalAmount;
        return order;
    }

    /// <summary>
    /// The bill is being deleted: its lab order goes with it while the lab has not started.
    /// Refused once a sample is collected or a result entered - the lab's work stays on record.
    /// </summary>
    public static async Task ReleaseAsync(AppDbContext db, DiagnosticBill bill)
    {
        var order = await db.LabOrders.AsSplitQuery()
            .Include(o => o.Reports).ThenInclude(r => r.Results)
            .FirstOrDefaultAsync(o => o.DiagnosticBillId == bill.Id);
        if (order is null) return;

        if (order.Status != LabOrderStatus.Ordered || order.Reports.Any(HasResults))
            throw new InvalidOperationException(
                $"The lab has already started on this bill's tests ({order.OrderNo}, {order.Status}), so the bill can no longer be deleted.");

        order.IsDeleted = true;
        order.CancelReason = $"Diagnostics bill {bill.BillNo} deleted.";
    }

    /// <summary>
    /// The lab's progress, shown on the Diagnostics bill: sample collected, then results ready.
    /// Only ever moves the bill forward, and never to Completed - the desk completes the bill
    /// (it may carry tests the lab does not run).
    /// </summary>
    public static async Task AdvanceBillAsync(AppDbContext db, LabOrder order)
    {
        if (order.DiagnosticBillId is not { } billId) return;
        var bill = await db.DiagnosticBills.FirstOrDefaultAsync(b => b.Id == billId);
        if (bill is null) return;

        var reached = order.Status switch
        {
            LabOrderStatus.Verified or LabOrderStatus.Completed => DiagnosticBillStatus.ResultReceived,
            LabOrderStatus.SampleCollected or LabOrderStatus.ResultEntered => DiagnosticBillStatus.SampleCollected,
            _ => DiagnosticBillStatus.Ordered,
        };
        if (reached > bill.Status && bill.Status != DiagnosticBillStatus.Completed) bill.Status = reached;
    }

    /// <summary>
    /// The bill's tests the lab runs, each as its lab report: the report the test is linked to
    /// in the Test Master, else the active report of exactly the same name.
    /// </summary>
    private static async Task<List<Wanted>> LabTestsOfAsync(AppDbContext db, IReadOnlyList<DiagnosticBillItem> items)
    {
        var testIds = items.Where(i => i.TestId is not null).Select(i => i.TestId!.Value).Distinct().ToList();
        var linked = await db.DiagnosticTests.AsNoTracking()
            .Where(t => testIds.Contains(t.Id) && t.LabReportId != null)
            .ToDictionaryAsync(t => t.Id, t => t.LabReportId!.Value);

        var names = items.Select(i => i.TestName.Trim().ToLower()).Distinct().ToList();
        var linkedIds = linked.Values.Distinct().ToList();
        var reports = await db.LabReports.AsNoTracking()
            .Where(r => linkedIds.Contains(r.Id) || (r.Active && names.Contains(r.Name.ToLower())))
            .Select(r => new { r.Id, r.Name, r.Active })
            .ToListAsync();

        var wanted = new List<Wanted>();
        foreach (var item in items)
        {
            var report = item.TestId is { } tid && linked.TryGetValue(tid, out var rid)
                ? reports.FirstOrDefault(r => r.Id == rid)
                : reports.FirstOrDefault(r => r.Active && string.Equals(r.Name, item.TestName.Trim(), StringComparison.OrdinalIgnoreCase));
            if (report is null) continue;

            // Two bill lines run as the same report go to the lab once, at their combined amount.
            var i = wanted.FindIndex(w => w.ReportId == report.Id);
            if (i >= 0) wanted[i] = wanted[i] with { Amount = wanted[i].Amount + item.Amount };
            else wanted.Add(new Wanted(report.Id, report.Name, item.Price, item.Amount));
        }
        return wanted;
    }

    private static bool HasResults(LabOrderReport line) =>
        line.Results.Any(r => !r.IsDeleted && !string.IsNullOrWhiteSpace(r.ResultValue));

    private static bool Started(LabOrder order, LabOrderReport line) =>
        order.Status != LabOrderStatus.Ordered || HasResults(line);

    /// <summary>A bill raised from our own OPD visit names no referrer; the lab sees the visit's doctor.</summary>
    private static async Task<string?> ReferringDoctorAsync(AppDbContext db, Guid? visitId) =>
        visitId is { } id
            ? await db.Visits.AsNoTracking().Where(v => v.Id == id).Select(v => v.Doctor.Name).FirstOrDefaultAsync()
            : null;
}
