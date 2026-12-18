using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Tests;

/// <summary>
/// Tests billed at the Diagnostics desk, run by the clinic's own Pathology Lab: the bill keeps
/// one lab order in step with it, the patient pays once (on the bill), and the lab's work is
/// never undone by a change at the desk.
/// </summary>
[Trait("Category", TestCategory.Integration)]
public sealed class DiagnosticsLabLinkTests : IAsyncLifetime
{
    private readonly TestDb _db = new();
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly PackageClock _clock = new(DateTime.Today.AddHours(10));
    private readonly Guid _patient = Guid.NewGuid();

    // Lab reports.
    private readonly Guid _cbcReport = Guid.NewGuid();
    private readonly Guid _lftReport = Guid.NewGuid();
    private readonly Guid _haemoglobin = Guid.NewGuid();

    // Diagnostics tests: one linked in the master, one matching a report by name, one the lab does not run.
    private readonly Guid _cbcTest = Guid.NewGuid();
    private readonly Guid _lftTest = Guid.NewGuid();
    private readonly Guid _xrayTest = Guid.NewGuid();

    private DiagnosticsService _diagnostics = null!;
    private PathologyLabService _lab = null!;

    public async Task InitializeAsync()
    {
        await _db.MigrateAsync();
        _diagnostics = new DiagnosticsService(_db.CreateFactory(_tenant));
        _lab = new PathologyLabService(_db.CreateFactory(_tenant), _clock);

        await using var db = _db.CreateContext(_tenant);
        db.Patients.Add(new Patient { Id = _patient, PatientNo = "D00001", Name = "Sita Devi", Phone = "9876500001", Age = 41 });
        db.LabAnalytes.Add(new LabAnalyte
        {
            Id = _haemoglobin, Name = "Hemoglobin", Category = "Hematology", Units = "g/dL",
            ResultType = LabResultType.Numeric, Active = true,
        });
        db.LabReports.Add(new LabReport { Id = _cbcReport, Name = "Complete Blood Picture (CBC)", Category = "Hematology", Price = 300m, Active = true });
        db.LabReports.Add(new LabReport { Id = _lftReport, Name = "Liver Function Test", Category = "Biochemistry", Price = 600m, Active = true });
        db.LabReportAnalytes.Add(new LabReportAnalyte { ReportId = _cbcReport, AnalyteId = _haemoglobin, SequenceOrder = 1 });

        // A different name at the desk, linked in the Test Master.
        db.DiagnosticTests.Add(new DiagnosticTest { Id = _cbcTest, Name = "CBP / CBC", Category = "Hematology", Price = 350m, LabReportId = _cbcReport });
        // Not linked, but the same name as a lab report.
        db.DiagnosticTests.Add(new DiagnosticTest { Id = _lftTest, Name = "liver function test", Category = "Biochemistry", Price = 650m });
        // Not a lab test.
        db.DiagnosticTests.Add(new DiagnosticTest { Id = _xrayTest, Name = "X-Ray Chest", Category = "Radiology", Price = 500m });
        await db.SaveChangesAsync();
    }

    public Task DisposeAsync()
    {
        _db.Dispose();
        return Task.CompletedTask;
    }

    private static DiagnosticBillLine Line(Guid id, string name, decimal price) =>
        new() { TestId = id, TestName = name, Price = price, Quantity = 1 };

    private DiagnosticBillLine Cbc => Line(_cbcTest, "CBP / CBC", 350m);
    private DiagnosticBillLine Lft => Line(_lftTest, "liver function test", 650m);
    private DiagnosticBillLine Xray => Line(_xrayTest, "X-Ray Chest", 500m);

    private Task<DiagnosticBill> BillAsync(Guid? id, bool sendToLab, params DiagnosticBillLine[] lines) =>
        _diagnostics.SaveBillAsync(new DiagnosticBill
        {
            Id = id ?? Guid.Empty, PatientId = _patient, PatientName = "Sita Devi", PatientNo = "D00001",
            BillDate = _clock.Now, PaymentMode = PaymentMode.Upi, ReferredBy = "Dr. Rao",
        }, lines, sendToLab: sendToLab);

    private async Task<LabOrder?> OrderOfAsync(Guid billId)
    {
        await using var db = _db.CreateContext(_tenant);
        return await db.LabOrders.AsNoTracking().AsSplitQuery()
            .Include(o => o.Reports).ThenInclude(r => r.Results)
            .FirstOrDefaultAsync(o => o.DiagnosticBillId == billId);
    }

    private async Task<DiagnosticBill> ReloadBillAsync(Guid billId)
    {
        await using var db = _db.CreateContext(_tenant);
        return await db.DiagnosticBills.AsNoTracking().FirstAsync(b => b.Id == billId);
    }

    [Fact]
    public async Task A_bill_puts_its_lab_tests_on_the_lab_worklist_paid_on_the_bill()
    {
        var bill = await BillAsync(null, sendToLab: true, Cbc, Lft, Xray);

        var order = await OrderOfAsync(bill.Id);
        Assert.NotNull(order);
        Assert.Equal(bill.BillNo, order.DiagnosticBillNo);
        Assert.Equal(LabOrderStatus.Ordered, order.Status);
        Assert.Equal(_patient, order.PatientId);
        Assert.Equal("Dr. Rao", order.ReferredBy);
        Assert.Equal(PaymentMode.Upi, order.PaymentMode);

        // The linked test as its lab report; the same-named test matched by name; the X-ray stays at the desk.
        Assert.Equal(["Complete Blood Picture (CBC)", "Liver Function Test"], order.Reports.Select(r => r.ReportName).Order().ToArray());
        Assert.Equal(350m, order.Reports.Single(r => r.ReportId == _cbcReport).Amount);
        Assert.Equal(1000m, order.FinalAmount);
        Assert.Equal(0m, order.Concession);

        var worklist = await _lab.GetRequestedOrdersAsync();
        Assert.Contains(worklist, o => o.Id == order.Id);
    }

    [Fact]
    public async Task Without_the_lab_switched_on_nothing_is_sent()
    {
        var bill = await BillAsync(null, sendToLab: false, Cbc, Lft);
        Assert.Null(await OrderOfAsync(bill.Id));
    }

    [Fact]
    public async Task A_bill_of_no_lab_tests_makes_no_order()
    {
        var bill = await BillAsync(null, sendToLab: true, Xray);
        Assert.Null(await OrderOfAsync(bill.Id));
    }

    [Fact]
    public async Task Changes_at_the_desk_follow_while_the_lab_has_not_started()
    {
        var bill = await BillAsync(null, sendToLab: true, Cbc);
        var first = await OrderOfAsync(bill.Id);

        // Swap CBC for LFT: the same order, its tests follow.
        await BillAsync(bill.Id, sendToLab: true, Lft, Xray);
        var after = await OrderOfAsync(bill.Id);
        Assert.NotNull(after);
        Assert.Equal(first!.Id, after.Id);
        Assert.Equal(["Liver Function Test"], after.Reports.Select(r => r.ReportName).ToArray());
        Assert.Equal(650m, after.FinalAmount);

        // No lab test left: the order goes.
        await BillAsync(bill.Id, sendToLab: true, Xray);
        Assert.Null(await OrderOfAsync(bill.Id));
    }

    [Fact]
    public async Task A_test_the_lab_has_started_cannot_come_off_the_bill_until_the_lab_says_it_is_not_reported()
    {
        var bill = await BillAsync(null, sendToLab: true, Cbc, Lft);
        var order = (await OrderOfAsync(bill.Id))!;
        await _lab.UpdateOrderStatusAsync(order.Id, LabOrderStatus.SampleCollected);

        // The desk sees the lab's progress on the bill.
        Assert.Equal(DiagnosticBillStatus.SampleCollected, (await ReloadBillAsync(bill.Id)).Status);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => BillAsync(bill.Id, sendToLab: true, Cbc));
        Assert.Contains("Liver Function Test", refused.Message);
        Assert.Contains("not reported", refused.Message);

        // Adding a test is still fine.
        await BillAsync(bill.Id, sendToLab: true, Cbc, Lft, Xray);

        // The lab marks LFT not reported: no money comes off at the lab (it is on the bill)...
        var lft = order.Reports.Single(r => r.ReportId == _lftReport).Id;
        Assert.Equal(0m, await _lab.CancelOrderReportAsync(lft, "Sample haemolysed", "lab@clinic"));

        // ...and now the desk can take it off the bill. The lab keeps the line, as not reported.
        var saved = await BillAsync(bill.Id, sendToLab: true, Cbc, Xray);
        Assert.Equal(850m, saved.FinalAmount);
        var after = (await OrderOfAsync(bill.Id))!;
        Assert.True(after.Reports.Single(r => r.ReportId == _lftReport).IsCancelled);
        Assert.Equal(350m, after.FinalAmount);
    }

    [Fact]
    public async Task Deleting_the_bill_takes_the_order_away_only_while_the_lab_has_not_started()
    {
        var unstarted = await BillAsync(null, sendToLab: true, Cbc);
        await _diagnostics.DeleteBillAsync(unstarted.Id);
        await using (var db = _db.CreateContext(_tenant))
            Assert.False(await db.LabOrders.AnyAsync(o => o.DiagnosticBillNo == unstarted.BillNo));

        var started = await BillAsync(null, sendToLab: true, Cbc);
        var order = (await OrderOfAsync(started.Id))!;
        await _lab.SaveResultAsync(order.Reports.Single().Id, _haemoglobin, "Hemoglobin", "g/dL", "13.2", LabResultType.Numeric, "lab@clinic");

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => _diagnostics.DeleteBillAsync(started.Id));
        Assert.Contains("already started", refused.Message);
        Assert.NotNull(await OrderOfAsync(started.Id));
    }

    [Fact]
    public async Task The_lab_counter_cannot_rebill_the_order_and_verifying_marks_the_results_ready_on_the_bill()
    {
        var bill = await BillAsync(null, sendToLab: true, Cbc);
        var order = (await OrderOfAsync(bill.Id))!;

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => _lab.SaveOrderAsync(
            new LabOrder { Id = order.Id, PatientId = _patient, PatientName = "Sita Devi", PatientNo = "D00001" },
            [new LabOrderLine { ReportId = _cbcReport, ReportName = "Complete Blood Picture (CBC)", Price = 1m }]));
        Assert.Contains(bill.BillNo, refused.Message);

        await _lab.SaveResultAsync(order.Reports.Single().Id, _haemoglobin, "Hemoglobin", "g/dL", "13.2", LabResultType.Numeric, "lab@clinic");
        await _lab.VerifyOrderAsync(order.Id, "pathologist@clinic");

        Assert.Equal(DiagnosticBillStatus.ResultReceived, (await ReloadBillAsync(bill.Id)).Status);
        Assert.DoesNotContain(await _lab.GetRequestedOrdersAsync(), o => o.Id == order.Id);
    }
}
