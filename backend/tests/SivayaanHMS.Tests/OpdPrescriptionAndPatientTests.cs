using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using SivayaanHMS.Api.Controllers;
using SivayaanHMS.Core;
using SivayaanHMS.Data;
using SivayaanHMS.Printing;

namespace SivayaanHMS.Tests;

/// <summary>
/// A clinic's requests of December 2026, on the OPD side: the kind of each
/// prescribed medicine is kept (so a line can be edited back into the row it
/// was written in, and a vaccine prints without frequency, days or quantity);
/// a completed visit's prescription can be corrected without reopening it; a
/// patient can have a second number for reminders; and the queue can find
/// the pharmacy bill raised against a token.
/// </summary>
[Trait("Category", TestCategory.QA)]
public sealed class OpdPrescriptionAndPatientTests : IAsyncLifetime
{
    private readonly TestDb _db = new();
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly Guid _patient = Guid.NewGuid();
    private readonly Guid _doctor = Guid.NewGuid();
    private readonly Guid _visit = Guid.NewGuid();
    private readonly Guid _yesterday = Guid.NewGuid();
    private readonly Guid _product = Guid.NewGuid();
    private readonly Guid _batch = Guid.NewGuid();
    private readonly PackageClock _clock = new(DateTime.Today.AddHours(11));

    public async Task InitializeAsync()
    {
        await _db.MigrateAsync();
        var today = DateTime.Today;
        await using var db = _db.CreateContext(_tenant);
        db.Patients.Add(new Patient { Id = _patient, PatientNo = "P00900", Name = "Anvi Reddy", Phone = "98480 11111", Age = 2, Gender = Gender.Female });
        db.Doctors.Add(new Doctor { Id = _doctor, Name = "Dr. A. Kumar", ConsultationFee = 300m });
        db.Visits.Add(new Visit { Id = _visit, VisitNo = "V00002", TokenNo = 1, ScheduledOn = today.AddHours(10), PatientId = _patient, DoctorId = _doctor, Status = VisitStatus.InConsultation });
        db.Visits.Add(new Visit { Id = _yesterday, VisitNo = "V00001", TokenNo = 1, ScheduledOn = today.AddDays(-1).AddHours(10), PatientId = _patient, DoctorId = _doctor, Status = VisitStatus.Completed });
        db.Products.Add(new Product { Id = _product, Name = "Calpol syrup", PackSize = "60 ML", UnitsPerPack = 1, DispensingUnit = DispensingUnit.Syrup, SearchKey = "calpol" });
        db.Batches.Add(new Batch { Id = _batch, ProductId = _product, BatchNo = "C1", ExpiryDate = today.AddYears(1), Mrp = 40m, UnitsPerPack = 1, QtyOnHand = 20 });
        await db.SaveChangesAsync();
    }

    public Task DisposeAsync()
    {
        _db.Dispose();
        return Task.CompletedTask;
    }

    private OpdService Opd() => new(_db.CreateFactory(_tenant), _clock, NullLogger<OpdService>.Instance);
    private PharmacyService Pharmacy() => new(_db.CreateFactory(_tenant), _clock, NullLogger<PharmacyService>.Instance);

    private static List<PrescriptionItem> SyrupAndVaccine() =>
    [
        new() { MedicineName = "Calpol syrup", Dosage = "2.5 ml", Frequency = "1-0-1", Days = 3, Quantity = 1, Form = RxForm.Syrup },
        new() { MedicineName = "Pentavalent (dose 2)", Dosage = "1 dose", Frequency = null, Days = 0, Quantity = 1, Form = RxForm.Vaccine },
    ];

    [Fact]
    public async Task The_kind_of_each_medicine_is_kept_with_the_prescription()
    {
        var opd = Opd();
        var visit = (await opd.GetVisitAsync(_visit))!;
        await opd.SaveConsultationAsync(visit, SyrupAndVaccine(), [], complete: true);

        var saved = (await opd.GetVisitAsync(_visit))!;
        Assert.Equal(VisitStatus.Completed, saved.Status);
        Assert.Equal([RxForm.Syrup, RxForm.Vaccine], saved.Prescription.OrderBy(p => p.Days == 0).Select(p => p.Form));
    }

    [Fact]
    public async Task A_completed_prescription_can_be_corrected_and_the_visit_stays_completed()
    {
        var opd = Opd();
        await opd.SaveConsultationAsync((await opd.GetVisitAsync(_visit))!, SyrupAndVaccine(), [], complete: true);

        // Edit Rx on a completed token: the doctor changes the syrup's dose and saves.
        var lines = SyrupAndVaccine();
        lines[0].Dosage = "5 ml";
        await opd.SaveConsultationAsync((await opd.GetVisitAsync(_visit))!, lines, [], complete: false);

        var saved = (await opd.GetVisitAsync(_visit))!;
        Assert.Equal(VisitStatus.Completed, saved.Status);
        Assert.Equal(2, saved.Prescription.Count);
        Assert.Equal("5 ml", saved.Prescription.Single(p => p.Form == RxForm.Syrup).Dosage);
    }

    [Fact]
    public void A_vaccine_is_given_once_and_older_lines_are_not()
    {
        Assert.True(PrescriptionDocument.GivenOnce(new PrescriptionItem { Form = RxForm.Vaccine }));
        Assert.False(PrescriptionDocument.GivenOnce(new PrescriptionItem { Form = RxForm.Tablet }));
        // A line saved before the kind was recorded prints as it always did.
        Assert.False(PrescriptionDocument.GivenOnce(new PrescriptionItem { Form = null }));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_vaccine_prescription_prints_alone_or_beside_medicines(bool vaccineOnly)
    {
        var opd = Opd();
        var visit = (await opd.GetVisitAsync(_visit))!;
        visit.Diagnosis = "Due for the second dose";
        foreach (var line in SyrupAndVaccine().Where(l => !vaccineOnly || l.Form == RxForm.Vaccine))
            visit.Prescription.Add(line);

        var bytes = PrescriptionDocument.Generate(visit, new ClinicProfile { Name = "Twinkle" }, new DocumentTheme());

        Assert.Equal("%PDF"u8.ToArray(), bytes.Take(4).ToArray());
        File.WriteAllBytes(Path.Combine(Path.GetTempPath(), $"sivayaanhms-vaccine-rx-{(vaccineOnly ? "only" : "mixed")}.pdf"), bytes);
    }

    [Fact]
    public async Task A_patient_keeps_an_alternate_phone_and_a_blank_one_is_none()
    {
        var factory = _db.CreateFactory(_tenant);
        var controller = new PatientsController(Opd(), factory);

        var made = Assert.IsType<OkObjectResult>((await controller.Save(new SavePatientRequest(
            null, "Rahul Varma", "98480 22222", 30, null, null, null, Gender.Male, null, null,
            AlternatePhone: " 90000 12345 "))).Result);
        var patient = Assert.IsType<Patient>(made.Value);
        Assert.Equal("90000 12345", patient.AlternatePhone);

        var cleared = Assert.IsType<OkObjectResult>((await controller.Save(new SavePatientRequest(
            patient.Id, "Rahul Varma", "98480 22222", 30, null, null, null, Gender.Male, null, null,
            AlternatePhone: "  "))).Result);
        Assert.Null(Assert.IsType<Patient>(cleared.Value).AlternatePhone);
    }

    [Fact]
    public async Task A_reminder_carries_the_patients_alternate_phone()
    {
        await using (var db = _db.CreateContext(_tenant))
        {
            var p = await db.Patients.FindAsync(_patient);
            p!.AlternatePhone = "90000 54321";
            var v = await db.Visits.FindAsync(_visit);
            v!.FollowUpOn = DateTime.Today.AddDays(1);
            await db.SaveChangesAsync();
        }

        var factory = _db.CreateFactory(_tenant);
        var reminders = await new AppointmentsService(factory, new SettingsService(factory), _clock).GetDueRemindersAsync(3);

        var row = Assert.Single(reminders, r => r.PatientId == _patient);
        Assert.Equal("98480 11111", row.PatientPhone);
        Assert.Equal("90000 54321", row.PatientAlternatePhone);
    }

    [Fact]
    public async Task The_queue_finds_the_pharmacy_bill_raised_against_a_token()
    {
        var pharmacy = Pharmacy();
        List<SaleLine> oneBottle() =>
        [
            new() { ProductId = _product, BatchId = _batch, ProductName = "Calpol syrup", BatchNo = "C1", ExpiryDate = DateTime.Today.AddYears(1), Quantity = 1, UnitsPerPack = 1, Mrp = 40m },
        ];

        await pharmacy.SaveSaleAsync(new Sale { CustomerName = "Walk-in" }, oneBottle());
        await pharmacy.SaveSaleAsync(new Sale { VisitId = _yesterday, CustomerName = "Anvi Reddy" }, oneBottle());
        var today = await pharmacy.SaveSaleAsync(new Sale { VisitId = _visit, CustomerName = "Anvi Reddy" }, oneBottle());

        // Only today's token, and only its bill: not the walk-in, not yesterday's visit.
        var bill = Assert.Single(await pharmacy.GetVisitBillsAsync(DateTime.Today));
        Assert.Equal((_visit, today.Id, today.BillNo), (bill.VisitId, bill.SaleId, bill.BillNo));
        Assert.Equal(today.NetAmount, bill.NetAmount);
    }

    [Fact]
    public async Task A_booking_without_a_real_patient_or_doctor_is_refused_in_words()
    {
        var opd = Opd();
        var at = DateTime.Today.AddHours(12);

        async Task<string> Refusal(Guid patient, Guid doctor) =>
            (await Assert.ThrowsAsync<InvalidOperationException>(() => opd.BookVisitAsync(patient, doctor, at, null, 300m))).Message;

        // Was a server error: the database refused the missing doctor by its foreign key.
        Assert.Equal("Pick a patient before booking.", await Refusal(Guid.Empty, Guid.Empty));
        Assert.Equal("Pick a doctor before booking.", await Refusal(_patient, Guid.Empty));
        Assert.Equal("That patient no longer exists.", await Refusal(Guid.NewGuid(), _doctor));
        Assert.Equal("That doctor no longer exists.", await Refusal(_patient, Guid.NewGuid()));

        // Another clinic's doctor is not this clinic's: the same answer as a stale id.
        var other = Guid.NewGuid();
        var theirs = Guid.NewGuid();
        await using (var db = _db.CreateContext(other))
        {
            db.Doctors.Add(new Doctor { Id = theirs, Name = "Dr. Elsewhere", ConsultationFee = 200m });
            await db.SaveChangesAsync();
        }
        Assert.Equal("That doctor no longer exists.", await Refusal(_patient, theirs));

        // Nothing was booked.
        await using var check = _db.CreateContext(_tenant);
        Assert.Equal(2, check.Visits.Count());
    }
}
