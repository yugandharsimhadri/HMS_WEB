using Microsoft.Extensions.Logging.Abstractions;
using SivayaanHMS.Api.Documents;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Tests;

/// <summary>
/// A hospital prints the prescription slip BEFORE the consultation and writes on
/// it during - the doctor carries paper into the room, not a screen. So the
/// print endpoint must hand back a slip for a token that is still waiting, with
/// no fee taken and nothing recorded. It used to refuse with "Token ... has no
/// prescription yet.", which is what the Rx button on the OPD queue and
/// Save &amp; Print in the consultation both hit.
/// </summary>
[Trait("Category", TestCategory.QA)]
public sealed class BlankPrescriptionSlipTests : IAsyncLifetime
{
    private readonly TestDb _db = new();
    private readonly Tenant _tenant = new() { Slug = "sunrise", ClinicName = "Sunrise Clinic", IsActive = true };
    private readonly Guid _waiting = Guid.NewGuid();

    private sealed class Clock : IClock
    {
        public DateTime Now { get; } = new(2026, 12, 10, 10, 0, 0);
    }

    public async Task InitializeAsync()
    {
        await _db.MigrateAsync();
        await using var db = _db.CreateContext(_tenant.Id);
        db.Tenants.Add(_tenant);

        var patient = new Patient { PatientNo = "P00001", Name = "Meera Iyer", Phone = "98765 43210", Age = 34, Gender = Gender.Female };
        var doctor = new Doctor { Name = "Dr. A. Kumar", ConsultationFee = 300m, RegistrationNo = "TN-MED-11924" };
        db.Patients.Add(patient);
        db.Doctors.Add(doctor);

        // Exactly the token in the screenshot: waiting, unpaid, nothing recorded
        // but the complaint the desk took when it was booked.
        db.Visits.Add(new Visit
        {
            Id = _waiting, VisitNo = "V00001", TokenNo = 2,
            ScheduledOn = new DateTime(2026, 12, 10, 10, 0, 0),
            PatientId = patient.Id, DoctorId = doctor.Id,
            Complaint = "Fever and cough",
            Status = VisitStatus.Waiting, Fee = 300m, FeePaid = false,
        });

        await db.SaveChangesAsync();
    }

    public Task DisposeAsync()
    {
        _db.Dispose();
        return Task.CompletedTask;
    }

    private ClinicDocuments Documents()
    {
        var factory = _db.CreateFactory(_tenant.Id);
        var settings = new SettingsService(factory);
        var clock = new Clock();
        return new ClinicDocuments(
            new OpdService(factory, clock, NullLogger<OpdService>.Instance),
            new PharmacyService(factory, clock, NullLogger<PharmacyService>.Instance), settings,
            new DiagnosticsService(factory), new ProcedureBillsService(factory),
            new DentistService(factory, clock), new InpatientService(factory, settings, clock), factory);
    }

    [Fact]
    public async Task A_waiting_token_that_has_not_paid_still_prints_a_slip_to_write_on()
    {
        var rendered = await Documents().RenderAsync(ClinicDocumentKind.Prescription, _waiting);

        Assert.NotNull(rendered);
        Assert.Equal("prescription-V00001.pdf", rendered.FileName);
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(rendered.Pdf, 0, 4));
        Assert.True(rendered.Pdf.Length > 1500, $"Slip suspiciously small: {rendered.Pdf.Length} bytes.");
    }

    [Fact]
    public async Task A_visit_that_does_not_exist_is_still_not_found()
    {
        Assert.Null(await Documents().RenderAsync(ClinicDocumentKind.Prescription, Guid.NewGuid()));
    }
}
