using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Tests;

/// <summary>
/// A pathology lab package with a doctor consultation: the package is paid for
/// at the lab first, and the consultation is used later at the OPD desk, free,
/// once - the same rules as a health package on a diagnostic bill.
/// </summary>
[Trait("Category", TestCategory.Integration)]
public sealed class LabPackageConsultationTests : IAsyncLifetime
{
    private readonly TestDb _db = new();
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly PackageClock _clock = new(DateTime.Today.AddHours(9));
    private readonly Guid _patient = Guid.NewGuid();
    private readonly Guid _doctor = Guid.NewGuid();
    private readonly Guid _otherDoctor = Guid.NewGuid();
    private readonly Guid _cbc = Guid.NewGuid();
    private readonly Guid _lft = Guid.NewGuid();
    private PathologyLabService _lab = null!;
    private OpdService _opd = null!;

    public async Task InitializeAsync()
    {
        await _db.MigrateAsync();
        var factory = _db.CreateFactory(_tenant);
        _lab = new PathologyLabService(factory, _clock);
        _opd = new OpdService(factory, _clock, NullLogger<OpdService>.Instance);

        await using var db = _db.CreateContext(_tenant);
        db.Patients.Add(new Patient { Id = _patient, PatientNo = "L00001", Name = "Ravi Kumar", Phone = "9876543210", Age = 52 });
        db.Doctors.Add(new Doctor { Id = _doctor, Name = "Dr Priya Nair", ConsultationFee = 400m });
        db.Doctors.Add(new Doctor { Id = _otherDoctor, Name = "Dr Anand Rao", ConsultationFee = 300m });
        db.LabReports.Add(new LabReport { Id = _cbc, Name = "Complete Blood Count", Category = "Haematology", Price = 400m });
        db.LabReports.Add(new LabReport { Id = _lft, Name = "Liver Function Test", Category = "Biochemistry", Price = 700m });
        await db.SaveChangesAsync();
    }

    public Task DisposeAsync()
    {
        _db.Dispose();
        return Task.CompletedTask;
    }

    private Task<LabPackageMaster> PackageAsync(bool consultation = true, Guid? doctorId = null, int validDays = 30) =>
        _lab.SavePackageAsync(new LabPackageMaster
        {
            Name = "Full body checkup", PackagePrice = 999m, Active = true,
            IncludesConsultation = consultation, ConsultationDoctorId = doctorId, ValidDays = validDays,
        }, [_cbc, _lft]);

    private Task<LabOrder> OrderAsync(Guid? packageId, Guid? id = null) =>
        _lab.SaveOrderAsync(new LabOrder
        {
            Id = id ?? Guid.Empty, PatientId = _patient, PatientName = "Ravi Kumar", PatientNo = "L00001",
            OrderDate = _clock.Now, PackageId = packageId, Discount = packageId is null ? 0 : 101m,
        },
        [
            new LabOrderLine { ReportId = _cbc, ReportName = "Complete Blood Count", Price = 400m },
            new LabOrderLine { ReportId = _lft, ReportName = "Liver Function Test", Price = 700m },
        ]);

    [Fact]
    public async Task The_package_is_paid_at_the_lab_and_its_consultation_used_once_at_opd()
    {
        var order = await OrderAsync((await PackageAsync()).Id);
        Assert.Equal("Full body checkup", order.PackageName);
        Assert.True(order.PackageIncludesConsultation);
        Assert.Equal(DateTime.Today.AddDays(30), order.PackageValidUntil);

        var cover = await _opd.FindPackageCoverAsync(_patient, _doctor, DateTime.Today);
        Assert.NotNull(cover);
        Assert.True(cover.FromLabOrder);
        Assert.Equal(order.Id, cover.Id);
        Assert.Equal(order.OrderNo, cover.BillNo);

        var visit = await _opd.BookVisitAsync(_patient, _doctor, _clock.Now, "Report review", 400m, package: cover);
        Assert.Equal(0m, visit.Fee);
        Assert.Equal(order.Id, visit.PackageLabOrderId);
        Assert.Null(visit.PackageBillId);
        Assert.True(visit.IsPackageConsultation);
        Assert.Equal("Package · no fee", visit.FeeBadge);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _opd.CollectFeeAsync(visit.Id));
        Assert.Equal((visit.VisitNo, (DateTime?)visit.ScheduledOn), await _lab.PackageConsultationAsync(order.Id));

        // Used: the next visit pays, and the package cannot come off the order.
        Assert.Null(await _opd.FindPackageCoverAsync(_patient, _doctor, DateTime.Today));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => OrderAsync(null, order.Id));
        Assert.Contains(visit.VisitNo, ex.Message);
        // Saving the order again with the same package is fine.
        await OrderAsync(order.PackageId, order.Id);

        // Cancelling the visit gives the consultation back.
        await _opd.SetStatusAsync(visit.Id, VisitStatus.Cancelled, "Patient left");
        Assert.Equal(order.Id, (await _opd.FindPackageCoverAsync(_patient, _doctor, DateTime.Today))!.Id);
    }

    [Fact]
    public async Task The_consultation_is_with_the_packages_doctor_and_runs_out()
    {
        await OrderAsync((await PackageAsync(doctorId: _doctor, validDays: 10)).Id);

        Assert.Null(await _opd.FindPackageCoverAsync(_patient, _otherDoctor, DateTime.Today));
        Assert.NotNull(await _opd.FindPackageCoverAsync(_patient, _doctor, DateTime.Today.AddDays(10)));
        Assert.Null(await _opd.FindPackageCoverAsync(_patient, _doctor, DateTime.Today.AddDays(11)));
        Assert.Null(await _opd.FindPackageCoverAsync(_patient, _doctor, DateTime.Today.AddDays(-1)));
    }

    [Fact]
    public async Task A_package_without_a_consultation_or_an_order_without_a_package_covers_no_visit()
    {
        await OrderAsync((await PackageAsync(consultation: false)).Id);
        await OrderAsync(null);
        Assert.Null(await _opd.FindPackageCoverAsync(_patient, _doctor, DateTime.Today));
    }

    [Fact]
    public async Task What_was_sold_stays_as_sold_when_the_package_changes()
    {
        var package = await PackageAsync(doctorId: _doctor);
        var order = await OrderAsync(package.Id);

        package.ConsultationDoctorId = _otherDoctor;
        package.IncludesConsultation = false;
        await _lab.SavePackageAsync(package, [_cbc, _lft]);

        // Saved again with the same package: the consultation sold is kept.
        var again = await OrderAsync(package.Id, order.Id);
        Assert.True(again.PackageIncludesConsultation);
        Assert.Equal(_doctor, again.PackageDoctorId);

        // A package with a doctor no longer on the list is refused.
        await Assert.ThrowsAsync<InvalidOperationException>(() => _lab.SavePackageAsync(new LabPackageMaster
        {
            Name = "X", IncludesConsultation = true, ConsultationDoctorId = Guid.NewGuid(),
        }, [_cbc]));
    }

    [Fact]
    public async Task The_older_package_is_used_first_across_lab_and_diagnostics()
    {
        var order = await OrderAsync((await PackageAsync()).Id);

        _clock.Now = _clock.Now.AddHours(1);
        var test = Guid.NewGuid();
        await using (var db = _db.CreateContext(_tenant))
        {
            db.DiagnosticTests.Add(new DiagnosticTest { Id = test, Name = "X-ray chest", Category = "Radiology", Price = 500m });
            await db.SaveChangesAsync();
        }
        var diagnostics = new DiagnosticsService(_db.CreateFactory(_tenant));
        var health = await diagnostics.SavePackageAsync(new HealthPackage
        {
            Name = "Chest package", Price = 800m, IncludesConsultation = true, ValidDays = 30, Active = true,
        }, [test]);
        var bill = await diagnostics.SaveBillAsync(new DiagnosticBill
        {
            PatientId = _patient, PatientName = "Ravi Kumar", PatientNo = "L00001", BillDate = _clock.Now,
        }, [], health.Id);

        var first = (await _opd.FindPackageCoverAsync(_patient, _doctor, DateTime.Today))!;
        Assert.Equal(order.Id, first.Id);
        await _opd.BookVisitAsync(_patient, _doctor, _clock.Now, null, 0m, package: first);

        var second = (await _opd.FindPackageCoverAsync(_patient, _doctor, DateTime.Today))!;
        Assert.False(second.FromLabOrder);
        Assert.Equal(bill.Id, second.Id);
        var visit = await _opd.BookVisitAsync(_patient, _doctor, _clock.Now, null, 0m, package: second);
        Assert.Equal(bill.Id, visit.PackageBillId);
        Assert.Null(visit.PackageLabOrderId);

        await using var check = _db.CreateContext(_tenant);
        Assert.Equal(2, await check.Visits.CountAsync(v => v.Fee == 0));
    }
}
