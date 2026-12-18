using Microsoft.Extensions.Logging.Abstractions;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Tests;

/// <summary>
/// A doctor sees one patient at a time.
///
/// The queue used to let a second tile be moved to In consultation while the
/// first was still open, so the board claimed something that cannot happen —
/// and with two consultations live at once there was nothing to say which one
/// a prescription belonged to. The rule lives in the service rather than on
/// the screen so a second receptionist on another machine is held to it too.
///
/// The way out matters as much as the rule: a consultation started on the
/// wrong token has to be reversible, or the doctor stays busy on a patient
/// they are not seeing and the queue refuses everyone else.
/// </summary>
[Trait("Category", TestCategory.QA)]
public sealed class OneConsultationAtATimeTests : IAsyncLifetime
{
    private readonly TestDb _testDb = new();
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly TestClock _clock = new(DateTime.Today.AddHours(10));
    private readonly Guid _doctorId = Guid.NewGuid();
    private readonly Guid _otherDoctorId = Guid.NewGuid();
    private readonly Guid _patientA = Guid.NewGuid();
    private readonly Guid _patientB = Guid.NewGuid();
    private OpdService _opd = null!;

    public async Task InitializeAsync()
    {
        await _testDb.MigrateAsync();
        _opd = new OpdService(_testDb.CreateFactory(_tenant), _clock, NullLogger<OpdService>.Instance);

        await using var db = _testDb.CreateContext(_tenant);
        db.Patients.Add(new Patient { Id = _patientA, PatientNo = "P00001", Name = "Geetha Madhuri", Phone = "9000000001", Age = 37 });
        db.Patients.Add(new Patient { Id = _patientB, PatientNo = "P00002", Name = "Aashritha", Phone = "9000000002", Age = 14 });
        db.Doctors.Add(new Doctor { Id = _doctorId, Name = "Dr Garapati Lavanya", Speciality = "General", ConsultationFee = 500m });
        db.Doctors.Add(new Doctor { Id = _otherDoctorId, Name = "Dr Dali", Speciality = "General", ConsultationFee = 500m });
        await db.SaveChangesAsync();
    }

    public Task DisposeAsync()
    {
        _testDb.Dispose();
        return Task.CompletedTask;
    }

    private Task<Visit> Book(Guid patientId, Guid doctorId) =>
        _opd.BookVisitAsync(patientId, doctorId, _clock.Now, "Fever", 500m);

    [Fact]
    public async Task A_second_patient_cannot_be_started_while_the_first_is_in_consultation()
    {
        var first = await Book(_patientA, _doctorId);
        var second = await Book(_patientB, _doctorId);

        await _opd.SetStatusAsync(first.Id, VisitStatus.InConsultation);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _opd.SetStatusAsync(second.Id, VisitStatus.InConsultation));

        // The message has to name who the doctor is actually with, or the
        // desk cannot tell which tile to deal with.
        Assert.Contains("Geetha Madhuri", refused.Message);
        Assert.Contains(first.TokenNo.ToString(), refused.Message);

        // And the refusal has to have left the second visit alone — still
        // booked, exactly as it was, not half-moved.
        await using var db = _testDb.CreateContext(_tenant);
        Assert.Equal(VisitStatus.Booked, (await db.Visits.FindAsync(second.Id))!.Status);
    }

    [Fact]
    public async Task Sending_the_first_back_to_waiting_frees_the_doctor()
    {
        var first = await Book(_patientA, _doctorId);
        var second = await Book(_patientB, _doctorId);

        await _opd.SetStatusAsync(first.Id, VisitStatus.InConsultation);
        await _opd.SetStatusAsync(first.Id, VisitStatus.Waiting);

        // The way out of a consultation opened by mistake.
        await _opd.SetStatusAsync(second.Id, VisitStatus.InConsultation);

        await using var db = _testDb.CreateContext(_tenant);
        Assert.Equal(VisitStatus.Waiting, (await db.Visits.FindAsync(first.Id))!.Status);
        Assert.Equal(VisitStatus.InConsultation, (await db.Visits.FindAsync(second.Id))!.Status);
    }

    [Fact]
    public async Task Completing_the_first_frees_the_doctor()
    {
        var first = await Book(_patientA, _doctorId);
        var second = await Book(_patientB, _doctorId);

        await _opd.SetStatusAsync(first.Id, VisitStatus.InConsultation);
        await _opd.SetStatusAsync(first.Id, VisitStatus.Completed);
        await _opd.SetStatusAsync(second.Id, VisitStatus.InConsultation);

        await using var db = _testDb.CreateContext(_tenant);
        Assert.Equal(VisitStatus.InConsultation, (await db.Visits.FindAsync(second.Id))!.Status);
    }

    [Fact]
    public async Task Another_doctor_is_not_blocked_by_the_first_doctors_consultation()
    {
        var mine = await Book(_patientA, _doctorId);
        var theirs = await Book(_patientB, _otherDoctorId);

        await _opd.SetStatusAsync(mine.Id, VisitStatus.InConsultation);
        await _opd.SetStatusAsync(theirs.Id, VisitStatus.InConsultation);

        await using var db = _testDb.CreateContext(_tenant);
        Assert.Equal(VisitStatus.InConsultation, (await db.Visits.FindAsync(theirs.Id))!.Status);
    }

    [Fact]
    public async Task Reopening_the_consultation_already_open_is_not_a_second_one()
    {
        var only = await Book(_patientA, _doctorId);
        await _opd.SetStatusAsync(only.Id, VisitStatus.InConsultation);

        // The doctor coming back to their own patient — the guard must not
        // read the visit's own row as somebody else's consultation.
        await _opd.SetStatusAsync(only.Id, VisitStatus.InConsultation);

        await using var db = _testDb.CreateContext(_tenant);
        Assert.Equal(VisitStatus.InConsultation, (await db.Visits.FindAsync(only.Id))!.Status);
    }

    [Fact]
    public async Task Yesterdays_unfinished_consultation_does_not_block_today()
    {
        // A tile left open overnight is a stale row, not a doctor in a room.
        // Blocking on it would stop the clinic every morning.
        var yesterday = await _opd.BookVisitAsync(_patientA, _doctorId, _clock.Now.AddDays(-1), "Fever", 500m);
        await _opd.SetStatusAsync(yesterday.Id, VisitStatus.InConsultation);

        var today = await Book(_patientB, _doctorId);
        await _opd.SetStatusAsync(today.Id, VisitStatus.InConsultation);

        await using var db = _testDb.CreateContext(_tenant);
        Assert.Equal(VisitStatus.InConsultation, (await db.Visits.FindAsync(today.Id))!.Status);
    }

    private sealed class TestClock(DateTime now) : IClock
    {
        public DateTime Now { get; set; } = now;
    }
}
