using Microsoft.Extensions.Logging.Abstractions;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Tests;

/// <summary>
/// The pharmacy counter's patient box: today's OPD visits with what the doctor wrote and
/// whether a bill was already raised, and a bill raised from a visit always belonging to
/// that visit's patient.
/// </summary>
[Trait("Category", TestCategory.QA)]
public sealed class PharmacyCounterPatientTests : IAsyncLifetime
{
    private readonly TestDb _db = new();
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly Guid _otherTenant = Guid.NewGuid();
    private readonly Guid _sita = Guid.NewGuid();
    private readonly Guid _ravi = Guid.NewGuid();
    private readonly Guid _doctor = Guid.NewGuid();
    private readonly Guid _product = Guid.NewGuid();
    private readonly Guid _batch = Guid.NewGuid();
    private readonly PackageClock _clock = new(DateTime.Today.AddHours(10));

    // Today: Sita token 1 with two medicines, Ravi token 2 with none, a cancelled token 3.
    // Yesterday: Sita again. Another clinic: one visit today.
    private readonly Guid _sitaToday = Guid.NewGuid();
    private readonly Guid _raviToday = Guid.NewGuid();
    private readonly Guid _cancelled = Guid.NewGuid();
    private readonly Guid _sitaYesterday = Guid.NewGuid();

    public async Task InitializeAsync()
    {
        await _db.MigrateAsync();
        var today = DateTime.Today;
        await using (var db = _db.CreateContext(_tenant))
        {
            db.Patients.Add(new Patient { Id = _sita, PatientNo = "P00001", Name = "Sita Devi", Phone = "98765 40000", Age = 35, Gender = Gender.Female });
            db.Patients.Add(new Patient { Id = _ravi, PatientNo = "P00002", Name = "Ravi Kumar", Phone = "", Age = 40, Gender = Gender.Male });
            db.Doctors.Add(new Doctor { Id = _doctor, Name = "Dr. A. Kumar", ConsultationFee = 300m });
            db.Visits.Add(new Visit { Id = _sitaToday, VisitNo = "V00001", TokenNo = 1, ScheduledOn = today.AddHours(9), PatientId = _sita, DoctorId = _doctor, Status = VisitStatus.Completed });
            db.Visits.Add(new Visit { Id = _raviToday, VisitNo = "V00002", TokenNo = 2, ScheduledOn = today.AddHours(9.5), PatientId = _ravi, DoctorId = _doctor, Status = VisitStatus.Waiting });
            db.Visits.Add(new Visit { Id = _cancelled, VisitNo = "V00003", TokenNo = 3, ScheduledOn = today.AddHours(9.7), PatientId = _ravi, DoctorId = _doctor, Status = VisitStatus.Cancelled });
            db.Visits.Add(new Visit { Id = _sitaYesterday, VisitNo = "V00000", TokenNo = 1, ScheduledOn = today.AddDays(-1).AddHours(9), PatientId = _sita, DoctorId = _doctor, Status = VisitStatus.Completed });
            db.PrescriptionItems.Add(new PrescriptionItem { VisitId = _sitaToday, MedicineName = "Para", Quantity = 10 });
            db.PrescriptionItems.Add(new PrescriptionItem { VisitId = _sitaToday, MedicineName = "Cough syrup", Quantity = 1 });
            db.Products.Add(new Product { Id = _product, Name = "Para", PackSize = "10 TAB", UnitsPerPack = 10, SearchKey = "para" });
            db.Batches.Add(new Batch { Id = _batch, ProductId = _product, BatchNo = "A1", ExpiryDate = today.AddYears(1), Mrp = 30m, UnitsPerPack = 10, QtyOnHand = 100 });
            await db.SaveChangesAsync();
        }
        await using (var other = _db.CreateContext(_otherTenant))
        {
            var p = new Patient { PatientNo = "P00001", Name = "Other Clinic Patient", Age = 30 };
            var d = new Doctor { Name = "Dr. Other" };
            other.Patients.Add(p);
            other.Doctors.Add(d);
            other.Visits.Add(new Visit { VisitNo = "V00001", TokenNo = 1, ScheduledOn = today.AddHours(9), Patient = p, Doctor = d, Status = VisitStatus.Completed });
            await other.SaveChangesAsync();
        }
    }

    public Task DisposeAsync()
    {
        _db.Dispose();
        return Task.CompletedTask;
    }

    private PharmacyService Pharmacy() => new(_db.CreateFactory(_tenant), _clock, NullLogger<PharmacyService>.Instance);

    private List<SaleLine> OneStrip() =>
    [
        new() { ProductId = _product, BatchId = _batch, ProductName = "Para", BatchNo = "A1", ExpiryDate = DateTime.Today.AddYears(1), Quantity = 10, UnitsPerPack = 10, Mrp = 30m },
    ];

    [Fact]
    public async Task Todays_visits_are_listed_latest_token_first_with_what_the_doctor_wrote()
    {
        var rows = await Pharmacy().GetCounterVisitsAsync(DateTime.Today);

        // Cancelled, yesterday's and the other clinic's visits are not on the list.
        Assert.Equal([_raviToday, _sitaToday], rows.Select(r => r.VisitId));

        var sita = rows.Single(r => r.VisitId == _sitaToday);
        Assert.Equal((1, "P00001", "Sita Devi", "98765 40000", "35Y", Gender.Female, "Dr. A. Kumar", 2),
            (sita.TokenNo, sita.PatientNo, sita.PatientName, sita.Phone, sita.AgeText, sita.Gender, sita.DoctorName, sita.PrescriptionItems));
        Assert.Null(sita.BilledNo);
        Assert.Equal(0, rows.Single(r => r.VisitId == _raviToday).PrescriptionItems);
    }

    [Fact]
    public async Task A_visit_billed_at_the_counter_shows_its_bill_number_and_a_walk_in_bill_marks_nothing()
    {
        var pharmacy = Pharmacy();
        await pharmacy.SaveSaleAsync(new Sale { CustomerName = "Walk-in" }, OneStrip());
        var bill = await pharmacy.SaveSaleAsync(new Sale { PatientId = _sita, VisitId = _sitaToday, CustomerName = "Sita Devi" }, OneStrip());

        var rows = await pharmacy.GetCounterVisitsAsync(DateTime.Today);
        Assert.Equal(bill.BillNo, rows.Single(r => r.VisitId == _sitaToday).BilledNo);
        Assert.Null(rows.Single(r => r.VisitId == _raviToday).BilledNo);
    }

    [Fact]
    public async Task A_bill_from_a_visit_belongs_to_that_visits_patient()
    {
        var pharmacy = Pharmacy();

        // The visit alone is enough: the patient comes from it, so the bill can go on WhatsApp.
        var sale = await pharmacy.SaveSaleAsync(new Sale { VisitId = _sitaToday, CustomerName = "Sita Devi" }, OneStrip());
        Assert.Equal(_sita, sale.PatientId);

        // Another patient's visit is refused rather than filed under the wrong person.
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            pharmacy.SaveSaleAsync(new Sale { PatientId = _ravi, VisitId = _sitaToday, CustomerName = "Ravi Kumar" }, OneStrip()));
        Assert.Contains("different patient", ex.Message);
    }

    [Fact]
    public async Task A_register_patient_without_a_visit_and_a_name_only_walk_in_both_bill()
    {
        var pharmacy = Pharmacy();

        var registered = await pharmacy.SaveSaleAsync(new Sale { PatientId = _ravi, CustomerName = "Ravi Kumar" }, OneStrip());
        Assert.Equal(_ravi, registered.PatientId);
        Assert.Null(registered.VisitId);

        var walkIn = await pharmacy.SaveSaleAsync(new Sale { CustomerName = "Lakshmi" }, OneStrip());
        Assert.Null(walkIn.PatientId);
        Assert.Equal("Lakshmi", walkIn.CustomerName);
    }
}
