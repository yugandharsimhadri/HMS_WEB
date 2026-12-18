using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Tests;

/// <summary>
/// A dental case can be completed or cancelled, and reopened again afterwards.
/// </summary>
[Trait("Category", TestCategory.QA)]
public sealed class DentalCaseStatusTests : IAsyncLifetime
{
    private readonly TestDb _db = new();
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly Guid _patient = Guid.NewGuid();
    private readonly Guid _doctor = Guid.NewGuid();
    private readonly PackageClock _clock = new(DateTime.Today.AddHours(10));

    public async Task InitializeAsync()
    {
        await _db.MigrateAsync();
        await using var db = _db.CreateContext(_tenant);
        db.Patients.Add(new Patient { Id = _patient, PatientNo = "P00001", Name = "Ravi Kumar", Phone = "9876543210", Age = 40 });
        db.Doctors.Add(new Doctor { Id = _doctor, Name = "Dr Priya Nair", ConsultationFee = 500m });
        await db.SaveChangesAsync();
    }

    public Task DisposeAsync()
    {
        _db.Dispose();
        return Task.CompletedTask;
    }

    private async Task<DentalCase> NewCaseAsync()
    {
        var dentalCase = new DentalCase
        {
            PatientId = _patient, PatientName = "Ravi Kumar", DoctorId = _doctor, ProcedureName = "Wisdom tooth removal", BaseCost = 2500m,
        };
        await using var db = _db.CreateContext(_tenant);
        db.DentalCases.Add(dentalCase);
        await db.SaveChangesAsync();
        return dentalCase;
    }

    [Fact]
    public async Task Completing_records_the_date_and_reopening_takes_it_away()
    {
        var dentist = new DentistService(_db.CreateFactory(_tenant), _clock);
        var dentalCase = await NewCaseAsync();

        await dentist.UpdateCaseStatusAsync(dentalCase.Id, DentalCaseStatus.Completed);
        var completed = await dentist.GetCaseAsync(dentalCase.Id);
        Assert.Equal(DentalCaseStatus.Completed, completed!.Status);
        Assert.Equal(_clock.Now.Date, completed.CompletedOn);

        await dentist.UpdateCaseStatusAsync(dentalCase.Id, DentalCaseStatus.InProgress);
        var reopened = await dentist.GetCaseAsync(dentalCase.Id);
        Assert.Equal(DentalCaseStatus.InProgress, reopened!.Status);
        Assert.Null(reopened.CompletedOn);
    }

    [Fact]
    public async Task A_cancelled_case_can_be_reopened()
    {
        var dentist = new DentistService(_db.CreateFactory(_tenant), _clock);
        var dentalCase = await NewCaseAsync();

        await dentist.UpdateCaseStatusAsync(dentalCase.Id, DentalCaseStatus.Cancelled, "Patient chose to stop");
        await dentist.UpdateCaseStatusAsync(dentalCase.Id, DentalCaseStatus.Planned);

        var reopened = await dentist.GetCaseAsync(dentalCase.Id);
        Assert.Equal(DentalCaseStatus.Planned, reopened!.Status);
        Assert.Null(reopened.CompletedOn);
    }
}
