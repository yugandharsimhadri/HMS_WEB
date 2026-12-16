using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;

namespace SivayaanHMS.Data;

public sealed record PatientLabValue(string Analyte, string Value, string Units, string Range, LabResultFlag Flag);

/// <summary>One test on an order. <paramref name="Results"/> and <paramref name="Summary"/> are
/// empty until the lab has verified the order; <paramref name="NotReported"/> is a test the lab
/// could not report.</summary>
public sealed record PatientLabTest(
    Guid Id, string Name, bool NotReported, IReadOnlyList<PatientLabValue> Results, string? Summary);

public sealed record PatientLabOrder(
    Guid Id, string OrderNo, DateTime OrderDate, string? PackageName, string? ReferredBy,
    LabOrderStatus Status, bool Released, IReadOnlyList<PatientLabTest> Tests, Guid? VisitId = null);

/// <summary>
/// A patient's lab tests as any department sees them: what was asked for, how far the lab has
/// got, and the values once they are verified. Read-only - ordering, entering and verifying stay
/// with the screens that own them.
///
/// The values of an unverified order are never read from the database here, so no screen built on
/// this can show one by mistake (<see cref="LabRelease"/>).
/// </summary>
public class LabResultsService(IDbContextFactory<AppDbContext> factory)
{
    public const int MaxOrders = 50;

    /// <summary>Where each value stands on its test's report, so a screen lists them as the paper
    /// does: the test's own sequence, and anything since taken off the test after it.</summary>
    public static async Task<Func<Guid?, Guid?, int>> PrintOrderAsync(AppDbContext db, IEnumerable<Guid?> reportIds)
    {
        var ids = reportIds.OfType<Guid>().Distinct().ToList();
        var sequence = ids.Count == 0 ? [] : (await db.LabReportAnalytes.AsNoTracking()
                .Where(a => ids.Contains(a.ReportId))
                .Select(a => new { a.ReportId, a.AnalyteId, a.SequenceOrder })
                .ToListAsync())
            .GroupBy(a => (a.ReportId, a.AnalyteId))
            .ToDictionary(g => g.Key, g => g.Min(a => a.SequenceOrder));
        return (reportId, analyteId) =>
            reportId is { } r && analyteId is { } a && sequence.TryGetValue((r, a), out var at) ? at : int.MaxValue;
    }

    /// <summary>Newest first.</summary>
    /// <param name="from">Only orders from this day on, or all of them.</param>
    public async Task<List<PatientLabOrder>> GetForPatientAsync(Guid patientId, DateTime? from = null, int take = MaxOrders)
    {
        await using var db = await factory.CreateDbContextAsync();

        var orders = db.LabOrders.AsNoTracking().Where(o => o.PatientId == patientId);
        if (from is { } day) orders = orders.Where(o => o.OrderDate >= day.Date);

        var rows = await orders
            .OrderByDescending(o => o.OrderDate)
            .Take(Math.Clamp(take, 1, MaxOrders))
            .Select(o => new { o.Id, o.OrderNo, o.OrderDate, o.PackageName, o.ReferredBy, o.Status, o.VisitId })
            .ToListAsync();
        if (rows.Count == 0) return [];

        var orderIds = rows.Select(o => o.Id).ToList();
        var releasedIds = rows.Where(o => o.Status.IsReleased()).Select(o => o.Id).ToList();

        var tests = await db.LabOrderReports.AsNoTracking()
            .Where(r => orderIds.Contains(r.OrderId))
            .OrderBy(r => r.CreatedAt).ThenBy(r => r.ReportName)
            .Select(r => new { r.Id, r.OrderId, r.ReportId, r.ReportName, r.CancelledOn, Summary = r.Notes })
            .ToListAsync();

        var readable = tests.Where(t => t.CancelledOn is null && releasedIds.Contains(t.OrderId)).ToList();
        var readableIds = readable.Select(t => t.Id).ToList();
        var values = readableIds.Count == 0 ? [] : await db.LabResults.AsNoTracking()
            .Where(x => readableIds.Contains(x.OrderReportId) && x.ResultValue != "")
            .Select(x => new { x.OrderReportId, x.AnalyteId, x.AnalyteName, x.ResultValue, x.Units, x.ReferenceRangeDisplay, x.Flag })
            .ToListAsync();

        var place = await PrintOrderAsync(db, readable.Select(t => t.ReportId));
        var byTest = values.ToLookup(v => v.OrderReportId);

        return rows.Select(o =>
        {
            var released = o.Status.IsReleased();
            return new PatientLabOrder(
                o.Id, o.OrderNo, o.OrderDate, o.PackageName, o.ReferredBy, o.Status, released,
                tests.Where(t => t.OrderId == o.Id).Select(t => new PatientLabTest(
                    t.Id, t.ReportName, t.CancelledOn is not null,
                    byTest[t.Id]
                        .OrderBy(v => place(t.ReportId, v.AnalyteId))
                        .ThenBy(v => v.AnalyteName)
                        .Select(v => new PatientLabValue(v.AnalyteName, v.ResultValue, v.Units, v.ReferenceRangeDisplay, v.Flag))
                        .ToList(),
                    released && t.CancelledOn is null ? t.Summary : null)).ToList(),
                o.VisitId);
        }).ToList();
    }
}
