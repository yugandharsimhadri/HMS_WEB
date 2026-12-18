using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SivayaanHMS.Api.Controllers;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Tests;

/// <summary>
/// Health packages: "Diabetes package, six tests and one consultation, ₹1999".
/// These pin that the bill charges the package price once (plus anything billed
/// on its own), that the consultation is found when the patient is booked into
/// OPD and charged nothing, that it can be used once, and that what was sold
/// stays as sold.
/// </summary>
[Trait("Category", TestCategory.Integration)]
public sealed class HealthPackageTests : IAsyncLifetime
{
    private readonly TestDb _db = new();
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly PackageClock _clock = new(DateTime.Today.AddHours(9));
    private readonly Guid _patient = Guid.NewGuid();
    private readonly Guid _doctor = Guid.NewGuid();
    private readonly Guid _otherDoctor = Guid.NewGuid();
    private readonly Guid _sugar = Guid.NewGuid();
    private readonly Guid _hba1c = Guid.NewGuid();
    private readonly Guid _lipid = Guid.NewGuid();
    private DiagnosticsService _diagnostics = null!;
    private OpdService _opd = null!;

    public async Task InitializeAsync()
    {
        await _db.MigrateAsync();
        var factory = _db.CreateFactory(_tenant);
        _diagnostics = new DiagnosticsService(factory);
        _opd = new OpdService(factory, _clock, NullLogger<OpdService>.Instance);

        await using var db = _db.CreateContext(_tenant);
        db.Patients.Add(new Patient { Id = _patient, PatientNo = "P00001", Name = "Ravi Kumar", Phone = "9876543210", Age = 52 });
        db.Doctors.Add(new Doctor { Id = _doctor, Name = "Dr Priya Nair", ConsultationFee = 400m });
        db.Doctors.Add(new Doctor { Id = _otherDoctor, Name = "Dr Anand Rao", ConsultationFee = 300m });
        db.DiagnosticTests.Add(new DiagnosticTest { Id = _sugar, Name = "Blood sugar (fasting)", Category = "Biochemistry", Price = 150m });
        db.DiagnosticTests.Add(new DiagnosticTest { Id = _hba1c, Name = "HbA1c", Category = "Biochemistry", Price = 600m });
        db.DiagnosticTests.Add(new DiagnosticTest { Id = _lipid, Name = "Lipid profile", Category = "Biochemistry", Price = 800m });
        await db.SaveChangesAsync();
    }

    public Task DisposeAsync()
    {
        _db.Dispose();
        return Task.CompletedTask;
    }

    private Task<HealthPackage> PackageAsync(Guid? doctorId = null, int validDays = 30, bool consultation = true) =>
        _diagnostics.SavePackageAsync(new HealthPackage
        {
            Name = "Diabetes package", Price = 1999m, IncludesConsultation = consultation,
            ConsultationDoctorId = doctorId, ValidDays = validDays, Active = true,
        }, [_sugar, _hba1c]);

    private Task<DiagnosticBill> SellAsync(Guid packageId, params DiagnosticBillLine[] extra) =>
        _diagnostics.SaveBillAsync(new DiagnosticBill
        {
            PatientId = _patient, PatientName = "Ravi Kumar", PatientNo = "P00001", BillDate = _clock.Now,
        }, extra, packageId);

    [Fact]
    public async Task The_bill_charges_the_package_once_and_lists_its_tests_as_included()
    {
        var package = await PackageAsync();
        Assert.Equal(["Blood sugar (fasting)", "HbA1c"], package.Tests.Select(t => t.TestName));

        // The package, an extra test billed on its own, and one of the package's
        // own tests sent again by mistake, which is not charged twice.
        var bill = await SellAsync(package.Id,
            new DiagnosticBillLine { TestId = _lipid, TestName = "Lipid profile", Price = 800m },
            new DiagnosticBillLine { TestId = _hba1c, TestName = "HbA1c", Price = 600m });

        Assert.Equal(1999m + 800m, bill.TotalAmount);
        Assert.Equal(2799m, bill.FinalAmount);
        Assert.Equal("Diabetes package", bill.PackageName);
        Assert.Equal(_clock.Now.Date.AddDays(30), bill.PackageValidUntil);

        var saved = (await _diagnostics.GetBillAsync(bill.Id))!;
        Assert.Equal(3, saved.Items.Count);
        Assert.All(saved.Items.Where(i => i.InPackage), i => Assert.Equal(0m, i.Amount));
        Assert.Equal(150m, saved.Items.Single(i => i.TestId == _sugar).Price);   // list price, for reference
        Assert.Equal(800m, saved.Items.Single(i => !i.InPackage).Amount);
    }

    [Fact]
    public async Task A_package_sold_stays_as_sold_when_the_package_changes()
    {
        var package = await PackageAsync();
        var bill = await SellAsync(package.Id);

        await _diagnostics.SavePackageAsync(new HealthPackage
        {
            Id = package.Id, Name = "Diabetes package", Price = 2499m, IncludesConsultation = true, ValidDays = 30, Active = true,
        }, [_sugar, _hba1c, _lipid]);

        // Saved again (a discount added) with the same package: price and tests as sold.
        var again = await _diagnostics.SaveBillAsync(new DiagnosticBill
        {
            Id = bill.Id, PatientId = _patient, PatientName = "Ravi Kumar", PatientNo = "P00001", Discount = 99m,
        }, [], package.Id);

        Assert.Equal(1999m, again.PackagePrice);
        Assert.Equal(1900m, again.FinalAmount);
        Assert.Equal(2, (await _diagnostics.GetBillAsync(bill.Id))!.Items.Count(i => i.InPackage));
    }

    [Fact]
    public async Task The_consultation_is_found_at_booking_charged_nothing_and_used_once()
    {
        var bill = await SellAsync((await PackageAsync()).Id);

        var cover = await _opd.FindPackageCoverAsync(_patient, _doctor, DateTime.Today);
        Assert.Equal(bill.Id, cover!.Id);

        var visit = await _opd.BookVisitAsync(_patient, _doctor, _clock.Now, "Diabetes review", 400m, package: cover);
        Assert.Equal(0m, visit.Fee);
        Assert.True(visit.IsPackageConsultation);
        Assert.True(visit.FeeSettled);
        Assert.Equal("Package · no fee", visit.FeeBadge);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _opd.CollectFeeAsync(visit.Id));

        // Used: the next visit pays, and the bill cannot be deleted or lose its package.
        Assert.Null(await _opd.FindPackageCoverAsync(_patient, _doctor, DateTime.Today));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => _diagnostics.DeleteBillAsync(bill.Id));
        Assert.Contains(visit.VisitNo, ex.Message);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _diagnostics.SaveBillAsync(new DiagnosticBill
        {
            Id = bill.Id, PatientId = _patient, PatientName = "Ravi Kumar", PatientNo = "P00001",
        }, [new DiagnosticBillLine { TestId = _lipid, TestName = "Lipid profile", Price = 800m }]));

        // Cancelling that visit gives the consultation back.
        await _opd.SetStatusAsync(visit.Id, VisitStatus.Cancelled, "Patient left");
        Assert.Equal(bill.Id, (await _opd.FindPackageCoverAsync(_patient, _doctor, DateTime.Today))!.Id);
    }

    [Fact]
    public async Task The_consultation_is_with_the_packages_doctor_and_runs_out()
    {
        await SellAsync((await PackageAsync(doctorId: _doctor, validDays: 10)).Id);

        Assert.Null(await _opd.FindPackageCoverAsync(_patient, _otherDoctor, DateTime.Today));
        Assert.NotNull(await _opd.FindPackageCoverAsync(_patient, _doctor, DateTime.Today.AddDays(10)));
        Assert.Null(await _opd.FindPackageCoverAsync(_patient, _doctor, DateTime.Today.AddDays(11)));
        // Not before it was bought.
        Assert.Null(await _opd.FindPackageCoverAsync(_patient, _doctor, DateTime.Today.AddDays(-1)));
    }

    [Fact]
    public async Task A_package_without_a_consultation_covers_no_visit()
    {
        await SellAsync((await PackageAsync(consultation: false)).Id);
        Assert.Null(await _opd.FindPackageCoverAsync(_patient, _doctor, DateTime.Today));
    }

    [Fact]
    public async Task A_sold_package_cannot_be_deleted_and_an_inactive_one_cannot_be_sold()
    {
        var package = await PackageAsync();
        await SellAsync(package.Id);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _diagnostics.DeletePackageAsync(package.Id));

        await _diagnostics.SetPackageActiveAsync(package.Id, false);
        await Assert.ThrowsAsync<InvalidOperationException>(() => SellAsync(package.Id));
        Assert.Empty(await _diagnostics.GetPackagesAsync(activeOnly: true));

        // A test in a package cannot be deleted from the master out from under it.
        await Assert.ThrowsAsync<InvalidOperationException>(() => _diagnostics.DeleteTestAsync(_sugar));
    }

    [Fact]
    public async Task A_package_needs_a_name_and_something_in_it()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _diagnostics.SavePackageAsync(new HealthPackage { Name = " ", Price = 100m }, [_sugar]));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _diagnostics.SavePackageAsync(new HealthPackage { Name = "Empty", Price = 100m }, []));
        await PackageAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => PackageAsync());   // same name again
    }
}

/// <summary>
/// Editing a patient reaches their appointments and the Reminders list: a
/// corrected name or a new number is what the day list, the slip and the
/// WhatsApp reminder use from then on.
/// </summary>
[Trait("Category", TestCategory.Integration)]
public sealed class PatientEditReachesAppointmentsTests : IAsyncLifetime
{
    private readonly TestDb _db = new();
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly PackageClock _clock = new(DateTime.Today.AddHours(9));
    private readonly Guid _patient = Guid.NewGuid();
    private readonly Guid _appointment = Guid.NewGuid();

    public async Task InitializeAsync()
    {
        await _db.MigrateAsync();
        await using var db = _db.CreateContext(_tenant);
        db.Patients.Add(new Patient { Id = _patient, PatientNo = "P00001", Name = "Ravi K", Phone = "90000 00000", Age = 40 });
        var doctor = new Doctor { Name = "Dr Priya Nair", ConsultationFee = 300m };
        db.Doctors.Add(doctor);
        db.Appointments.Add(new Appointment
        {
            Id = _appointment, AppointmentNo = "AP0001", PatientId = _patient, PatientName = "Ravi K", PatientPhone = "90000 00000",
            DoctorId = doctor.Id, DoctorName = doctor.Name, ScheduledOn = DateTime.Today.AddDays(1).AddHours(10),
        });
        await db.SaveChangesAsync();
    }

    public Task DisposeAsync()
    {
        _db.Dispose();
        return Task.CompletedTask;
    }

    private AppointmentsService Appointments()
    {
        var factory = _db.CreateFactory(_tenant);
        return new AppointmentsService(factory, new SettingsService(factory), _clock);
    }

    [Fact]
    public async Task The_day_list_and_reminders_read_the_patient_as_on_file_even_for_an_old_booking()
    {
        // Edited behind the appointment's back, as before this was fixed.
        await using (var db = _db.CreateContext(_tenant))
            await db.Patients.Where(p => p.Id == _patient)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.Name, "Ravi Kumar").SetProperty(p => p.Phone, "98765 43210"));

        var day = await Appointments().GetForDateAsync(DateTime.Today.AddDays(1));
        Assert.Equal("Ravi Kumar", Assert.Single(day).PatientName);
        Assert.Equal("98765 43210", day[0].PatientPhone);

        var reminder = Assert.Single(await Appointments().GetDueRemindersAsync(3));
        Assert.Equal("Ravi Kumar", reminder.PatientName);
        Assert.Equal("98765 43210", reminder.PatientPhone);
    }

    [Fact]
    public async Task Saving_the_patient_updates_their_appointments()
    {
        var factory = _db.CreateFactory(_tenant);
        var controller = new PatientsController(new OpdService(factory, _clock, NullLogger<OpdService>.Instance), factory);

        var result = await controller.Save(new SavePatientRequest(_patient, "Ravi Kumar", "98765 43210", 40, null, null, null, Gender.Male, null, null));
        Assert.IsType<OkObjectResult>(result.Result);

        await using var db = _db.CreateContext(_tenant);
        var appointment = await db.Appointments.SingleAsync(a => a.Id == _appointment);
        Assert.Equal("Ravi Kumar", appointment.PatientName);
        Assert.Equal("98765 43210", appointment.PatientPhone);
    }
}

internal sealed class PackageClock(DateTime now) : IClock
{
    public DateTime Now { get; set; } = now;
}
