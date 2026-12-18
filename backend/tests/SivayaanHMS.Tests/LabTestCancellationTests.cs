using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Tests;

/// <summary>
/// A test the lab cannot report - a haemolysed sample, a failed run - is
/// cancelled with a reason rather than left silent. The ordered line is kept
/// so the printed report can account for it, its charge comes off the order,
/// and the cancellation audit entry is written in the same save.
/// </summary>
[Trait("Category", TestCategory.QA)]
public sealed class LabTestCancellationTests : IAsyncLifetime
{
    private readonly TestDb _db = new();
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly PackageClock _clock = new(DateTime.Today.AddHours(10));
    private readonly Guid _patient = Guid.NewGuid();
    private readonly Guid _cbc = Guid.NewGuid();
    private readonly Guid _lft = Guid.NewGuid();
    private readonly Guid _haemoglobin = Guid.NewGuid();
    private PathologyLabService _lab = null!;

    public async Task InitializeAsync()
    {
        await _db.MigrateAsync();
        _lab = new PathologyLabService(_db.CreateFactory(_tenant), _clock);

        await using var db = _db.CreateContext(_tenant);
        db.Patients.Add(new Patient { Id = _patient, PatientNo = "L00001", Name = "Ravi Kumar", Phone = "9876543210", Age = 52 });
        db.LabAnalytes.Add(new LabAnalyte
        {
            Id = _haemoglobin, Name = "Hemoglobin", Category = "Hematology", Units = "g/dL",
            ResultType = LabResultType.Numeric, Active = true,
        });
        db.LabReports.Add(new LabReport { Id = _cbc, Name = "Complete Blood Count", Category = "Hematology", Price = 400m });
        db.LabReports.Add(new LabReport { Id = _lft, Name = "Liver Function Test", Category = "Biochemistry", Price = 700m });
        db.LabReportAnalytes.Add(new LabReportAnalyte { ReportId = _cbc, AnalyteId = _haemoglobin, SequenceOrder = 1 });
        await db.SaveChangesAsync();
    }

    public Task DisposeAsync()
    {
        _db.Dispose();
        return Task.CompletedTask;
    }

    private Task<LabOrder> OrderAsync() =>
        _lab.SaveOrderAsync(new LabOrder
        {
            PatientId = _patient, PatientName = "Ravi Kumar", PatientNo = "L00001", OrderDate = _clock.Now,
        },
        [
            new LabOrderLine { ReportId = _cbc, ReportName = "Complete Blood Count", Price = 400m },
            new LabOrderLine { ReportId = _lft, ReportName = "Liver Function Test", Price = 700m },
        ]);

    private async Task<LabOrder> ReloadAsync(Guid orderId)
    {
        await using var db = _db.CreateContext(_tenant);
        return await db.LabOrders.AsNoTracking().AsSplitQuery()
            .Include(o => o.Reports).ThenInclude(r => r.Results)
            .FirstAsync(o => o.Id == orderId);
    }

    private Guid LineId(LabOrder order, string name) => order.Reports.First(r => r.ReportName == name).Id;

    [Fact]
    public async Task Cancelling_a_test_keeps_its_line_takes_the_charge_off_and_writes_the_audit_entry()
    {
        var order = await OrderAsync();
        Assert.Equal(1100m, order.FinalAmount);

        var cameOff = await _lab.CancelOrderReportAsync(
            LineId(order, "Liver Function Test"), "Sample haemolysed, could not be run", "counter@clinic");

        Assert.Equal(700m, cameOff);

        var after = await ReloadAsync(order.Id);
        Assert.Equal(400m, after.FinalAmount);
        Assert.Equal(400m, after.TotalAmount);

        // The line is kept, not deleted: the report has to account for it.
        var line = after.Reports.First(r => r.ReportName == "Liver Function Test");
        Assert.True(line.IsCancelled);
        Assert.False(line.IsDeleted);
        Assert.Equal("Sample haemolysed, could not be run", line.CancelReason);
        Assert.Equal("counter@clinic", line.CancelledBy);
        Assert.Equal(_clock.Now, line.CancelledOn);

        await using var db = _db.CreateContext(_tenant);
        var audit = await db.AuditLog.SingleAsync();
        Assert.Equal("Pathology Lab", audit.Module);
        Assert.Equal("Lab test cancelled", audit.Action);
        Assert.Equal(700m, audit.Amount);
        Assert.Equal("Sample haemolysed, could not be run", audit.Reason);
        Assert.Equal("counter@clinic", audit.By);
        Assert.Equal(_patient, audit.PatientId);
        Assert.Contains("Liver Function Test", audit.Reference);
    }

    [Fact]
    public async Task A_cancellation_without_a_reason_is_refused()
    {
        var order = await OrderAsync();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _lab.CancelOrderReportAsync(LineId(order, "Complete Blood Count"), "   ", "counter@clinic"));
        Assert.StartsWith("Say why", error.Message);

        // Nothing moved: no charge came off and no audit entry was written.
        var after = await ReloadAsync(order.Id);
        Assert.Equal(1100m, after.FinalAmount);
        Assert.False(after.Reports.Any(r => r.IsCancelled));
        await using var db = _db.CreateContext(_tenant);
        Assert.Equal(0, await db.AuditLog.CountAsync());
    }

    [Fact]
    public async Task A_test_that_already_has_results_is_not_cancelled_until_they_are_cleared()
    {
        var order = await OrderAsync();
        await _lab.SaveResultAsync(LineId(order, "Complete Blood Count"), _haemoglobin, "Hemoglobin", "g/dL",
            "15.9", LabResultType.Numeric, "tech@clinic");

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _lab.CancelOrderReportAsync(LineId(order, "Complete Blood Count"), "Changed my mind", "counter@clinic"));
        Assert.Contains("Clear them", error.Message);

        var after = await ReloadAsync(order.Id);
        Assert.Equal(1100m, after.FinalAmount);
    }

    [Fact]
    public async Task The_same_test_is_not_cancelled_twice()
    {
        var order = await OrderAsync();
        var line = LineId(order, "Liver Function Test");
        await _lab.CancelOrderReportAsync(line, "Sample insufficient", "counter@clinic");

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _lab.CancelOrderReportAsync(line, "Sample insufficient", "counter@clinic"));
        Assert.Contains("already cancelled", error.Message);

        // The charge came off once, not twice.
        Assert.Equal(400m, (await ReloadAsync(order.Id)).FinalAmount);
    }

    [Fact]
    public async Task A_verified_order_no_longer_takes_a_cancellation()
    {
        var order = await OrderAsync();
        await _lab.SaveResultAsync(LineId(order, "Complete Blood Count"), _haemoglobin, "Hemoglobin", "g/dL",
            "15.9", LabResultType.Numeric, "tech@clinic");
        await _lab.CancelOrderReportAsync(LineId(order, "Liver Function Test"), "Sample insufficient", "counter@clinic");
        await _lab.VerifyOrderAsync(order.Id, "doctor@clinic");

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _lab.CancelOrderReportAsync(LineId(order, "Complete Blood Count"), "Too late", "counter@clinic"));
        Assert.Contains("released", error.Message);
    }

    [Fact]
    public async Task An_order_is_not_verified_while_a_test_is_neither_reported_nor_cancelled()
    {
        var order = await OrderAsync();
        await _lab.SaveResultAsync(LineId(order, "Complete Blood Count"), _haemoglobin, "Hemoglobin", "g/dL",
            "15.9", LabResultType.Numeric, "tech@clinic");

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _lab.VerifyOrderAsync(order.Id, "doctor@clinic"));
        Assert.Contains("Liver Function Test", error.Message);
        Assert.Contains("cancel it with a reason", error.Message);

        // Cancelling it is what lets the report out.
        await _lab.CancelOrderReportAsync(LineId(order, "Liver Function Test"), "Sample insufficient", "counter@clinic");
        await _lab.VerifyOrderAsync(order.Id, "doctor@clinic");
        Assert.Equal(LabOrderStatus.Verified, (await ReloadAsync(order.Id)).Status);
    }

    [Fact]
    public async Task A_dentists_order_is_still_cancelled_on_the_dental_case_not_here()
    {
        var order = await OrderAsync();
        await using (var db = _db.CreateContext(_tenant))
        {
            var dentist = new Doctor { Name = "Dr Anand Rao", ConsultationFee = 300m };
            var dentalCase = new DentalCase
            {
                PatientId = _patient, PatientName = "Ravi Kumar", DoctorId = dentist.Id,
                ProcedureName = "Root canal", StartedOn = DateTime.Today,
            };
            db.Doctors.Add(dentist);
            db.DentalCases.Add(dentalCase);

            var tracked = await db.LabOrders.FirstAsync(o => o.Id == order.Id);
            tracked.DentalCaseId = dentalCase.Id;
            await db.SaveChangesAsync();
        }

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _lab.CancelOrderReportAsync(LineId(order, "Complete Blood Count"), "Not needed", "counter@clinic"));
        Assert.Contains("Dentist screen", error.Message);
    }
}
