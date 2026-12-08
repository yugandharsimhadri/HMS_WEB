using Microsoft.Extensions.Logging.Abstractions;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Tests;

/// <summary>
/// Cases holding several procedures, the tooth chart, treatment plans started as cases,
/// lab work dates, X-ray charges on a case, and each doctor's own token numbers.
/// </summary>
public sealed class DentalRecordsTests : IAsyncLifetime
{
    private readonly TestDb _db = new();
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly Guid _patient = Guid.NewGuid();
    private readonly Guid _doctor = Guid.NewGuid();
    private readonly Guid _rct = Guid.NewGuid();
    private readonly Guid _crown = Guid.NewGuid();
    private readonly Guid _scaling = Guid.NewGuid();
    private readonly PackageClock _clock = new(DateTime.Today.AddHours(10));

    public async Task InitializeAsync()
    {
        await _db.MigrateAsync();
        await using var db = _db.CreateContext(_tenant);
        db.Patients.Add(new Patient { Id = _patient, PatientNo = "P00001", Name = "Ravi Kumar", Phone = "9876543210", Age = 40 });
        db.Doctors.Add(new Doctor { Id = _doctor, Name = "Dr. Vijaya Laxmi", ConsultationFee = 300m });
        db.Procedures.Add(new Procedure { Id = _rct, Name = "Root canal", Department = ProcedureDepartment.Dentist, Price = 4000m, Active = true });
        db.Procedures.Add(new Procedure { Id = _crown, Name = "Zirconia crown", Department = ProcedureDepartment.Dentist, Price = 8000m, Active = true });
        db.Procedures.Add(new Procedure { Id = _scaling, Name = "Scaling", Department = ProcedureDepartment.Dentist, Price = 800m, Active = true });
        await db.SaveChangesAsync();
    }

    public Task DisposeAsync()
    {
        _db.Dispose();
        return Task.CompletedTask;
    }

    private DentistService Dentist() => new(_db.CreateFactory(_tenant), _clock);
    private DentalRecordsService Records() => new(_db.CreateFactory(_tenant), Dentist(), _clock);

    private DentalCase NewCase() => new() { PatientId = _patient, PatientName = "Ravi Kumar", DoctorId = _doctor };

    // ── Several procedures on one case ──────────────────────────────────────

    [Fact]
    public async Task A_case_can_hold_several_procedures_and_totals_them()
    {
        var opened = await Dentist().OpenCaseAsync(NewCase(), procedures:
        [
            new(_rct, "36", null),
            new(_crown, "36", 7500m),
        ]);

        var dentalCase = await Dentist().GetCaseAsync(opened.Id);
        Assert.Equal(2, dentalCase!.Procedures.Count);
        Assert.Equal(11500m, dentalCase.BaseCost);
        Assert.Equal("Root canal + Zirconia crown", dentalCase.ProcedureName);
        Assert.Equal("36", dentalCase.ToothNumber);
        Assert.Equal(_rct, dentalCase.ProcedureId);
        Assert.Equal(11500m, dentalCase.TotalCost);
    }

    [Fact]
    public async Task Adding_changing_and_removing_a_procedure_moves_the_case_total()
    {
        var dentist = Dentist();
        var opened = await dentist.OpenCaseAsync(NewCase(), procedures: [new(_rct, "36", null)]);

        var added = await dentist.AddCaseProcedureAsync(opened.Id, new(_crown, "36", null));
        Assert.Equal(12000m, added.BaseCost);

        var crown = added.Procedures.Single(p => p.ProcedureId == _crown);
        var repriced = await dentist.UpdateCaseProcedureAsync(opened.Id, crown.Id, "36, 37", 9000m);
        Assert.Equal(13000m, repriced.BaseCost);
        Assert.Equal("36, 37", repriced.ToothNumber);

        var removed = await dentist.RemoveCaseProcedureAsync(opened.Id, crown.Id);
        Assert.Equal(4000m, removed.BaseCost);
        Assert.Equal("Root canal", removed.ProcedureName);

        var last = removed.Procedures.Single(p => !p.IsDeleted);
        await Assert.ThrowsAsync<InvalidOperationException>(() => dentist.RemoveCaseProcedureAsync(opened.Id, last.Id));
    }

    [Fact]
    public async Task A_case_from_before_several_procedures_keeps_its_first_when_a_second_is_added()
    {
        Guid id;
        await using (var db = _db.CreateContext(_tenant))
        {
            var old = new DentalCase
            {
                PatientId = _patient, PatientName = "Ravi Kumar", DoctorId = _doctor,
                ProcedureId = _rct, ProcedureName = "Root canal", ToothNumber = "46", BaseCost = 3500m,
            };
            db.DentalCases.Add(old);
            await db.SaveChangesAsync();
            id = old.Id;
        }

        var after = await Dentist().AddCaseProcedureAsync(id, new(_crown, "46", null));

        Assert.Equal(2, after.Procedures.Count);
        Assert.Equal(11500m, after.BaseCost);
        Assert.Equal("Root canal + Zirconia crown", after.ProcedureName);
    }

    [Fact]
    public async Task An_other_procedure_goes_on_by_its_typed_name_and_amount()
    {
        var dentist = Dentist();
        var opened = await dentist.OpenCaseAsync(NewCase(), procedures:
        [
            new(_rct, "36", null),
            new(null, "31, 41", 1500m, "Splinting"),
        ]);
        Assert.Equal(5500m, opened.BaseCost);
        Assert.Equal("Root canal + Splinting", opened.ProcedureName);

        await Assert.ThrowsAsync<InvalidOperationException>(() => dentist.AddCaseProcedureAsync(opened.Id, new(null, null, 500m, " ")));
        await Assert.ThrowsAsync<InvalidOperationException>(() => dentist.AddCaseProcedureAsync(opened.Id, new(null, null, null, "Frenectomy")));

        var plan = await Records().SavePlanAsync(null, _patient, _doctor, null, null, [new(null, null, "11", 900m, null, "Composite veneer")]);
        var started = await Records().StartPlanItemsAsync(plan.Id, [plan.Items.Single().Id]);
        Assert.Equal("Composite veneer", Assert.Single(started).ProcedureName);
        Assert.Equal(900m, started[0].BaseCost);
    }

    [Fact]
    public async Task A_closed_case_cannot_take_another_procedure()
    {
        var dentist = Dentist();
        var opened = await dentist.OpenCaseAsync(NewCase(), procedures: [new(_rct, "36", null)]);
        await dentist.UpdateCaseStatusAsync(opened.Id, DentalCaseStatus.Completed);

        await Assert.ThrowsAsync<InvalidOperationException>(() => dentist.AddCaseProcedureAsync(opened.Id, new(_crown, "36", null)));
    }

    // ── Tooth chart ─────────────────────────────────────────────────────────

    [Fact]
    public async Task A_tooth_is_set_changed_and_cleared_and_a_wrong_number_is_refused()
    {
        var records = Records();
        await records.SetToothAsync(_patient, "36", DentalToothCondition.Decayed, "distal caries");
        await records.SetToothAsync(_patient, "36", DentalToothCondition.RootCanalTreated, null);
        await records.SetToothAsync(_patient, "55", DentalToothCondition.Missing, null);

        var chart = await records.GetChartAsync(_patient);
        Assert.Equal(2, chart.Count);
        Assert.Equal(DentalToothCondition.RootCanalTreated, chart.Single(t => t.Tooth == "36").Condition);

        await records.SetToothAsync(_patient, "36", null, null);
        Assert.Single(await records.GetChartAsync(_patient));

        await Assert.ThrowsAsync<InvalidOperationException>(() => records.SetToothAsync(_patient, "19", DentalToothCondition.Decayed, null));
        await Assert.ThrowsAsync<InvalidOperationException>(() => records.SetToothAsync(_patient, "56", DentalToothCondition.Decayed, null));
    }

    // ── Treatment plans ─────────────────────────────────────────────────────

    [Fact]
    public async Task Plan_lines_started_together_become_one_case_at_the_quoted_prices()
    {
        var records = Records();
        var plan = await records.SavePlanAsync(null, _patient, _doctor, "Lower left", null,
        [
            new(null, _rct, "36", 3800m, null),
            new(null, _crown, "36", 7000m, null),
            new(null, _scaling, null, 600m, null),
        ]);

        var two = plan.Items.Where(i => i.ProcedureId != _scaling).Select(i => i.Id).ToList();
        var opened = await records.StartPlanItemsAsync(plan.Id, two, together: true);

        var dentalCase = Assert.Single(opened);
        Assert.Equal(10800m, dentalCase.BaseCost);

        var after = await records.GetPlanAsync(plan.Id);
        Assert.Equal(DentalPlanStatus.Accepted, after!.Status);
        Assert.All(after.Items.Where(i => two.Contains(i.Id)), i => Assert.Equal(dentalCase.Id, i.CaseId));
        Assert.Null(after.Items.Single(i => i.ProcedureId == _scaling).CaseId);

        var separately = await records.StartPlanItemsAsync(plan.Id, [after.Items.Single(i => i.ProcedureId == _scaling).Id]);
        Assert.Equal(600m, Assert.Single(separately).BaseCost);
    }

    [Fact]
    public async Task A_plan_with_a_started_line_cannot_be_declined()
    {
        var records = Records();
        var plan = await records.SavePlanAsync(null, _patient, _doctor, null, null, [new(null, _rct, "36", 4000m, null)]);
        await records.StartPlanItemsAsync(plan.Id, [plan.Items.Single().Id]);

        await Assert.ThrowsAsync<InvalidOperationException>(() => records.SetPlanStatusAsync(plan.Id, DentalPlanStatus.Declined));
    }

    // ── Lab work ────────────────────────────────────────────────────────────

    [Fact]
    public async Task Fitting_lab_work_stamps_received_and_fitted()
    {
        var records = Records();
        var work = await records.SaveLabWorkAsync(new DentalLabWork
        {
            PatientId = _patient, LabName = "Smile Lab", WorkType = "Zirconia crown", Teeth = "36", Shade = "A2",
            SentOn = _clock.Now.Date.AddDays(-5), DueOn = _clock.Now.Date.AddDays(2), LabCost = 2500m,
        });
        Assert.Single(await records.GetPendingLabWorkAsync());

        var fitted = await records.SetLabStatusAsync(work.Id, DentalLabStatus.Fitted);
        Assert.Equal(DentalLabStatus.Fitted, fitted.Status);
        Assert.Equal(_clock.Now.Date, fitted.ReceivedOn);
        Assert.Equal(_clock.Now.Date, fitted.FittedOn);
        Assert.Empty(await records.GetPendingLabWorkAsync());
        Assert.Contains("Smile Lab", await records.GetLabNamesAsync());
    }

    // ── X-rays ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task An_xray_charge_goes_onto_the_case_and_comes_off_with_the_xray()
    {
        var dentist = Dentist();
        var records = Records();
        var opened = await dentist.OpenCaseAsync(NewCase(), procedures: [new(_rct, "36", null)]);

        var xray = await records.AddXrayAsync(new DentalXray
        {
            PatientId = _patient, CaseId = opened.Id, Type = DentalXrayType.Iopa, Teeth = "36", Charge = 250m,
            Findings = "periapical radiolucency",
        }, [1, 2, 3], "image/png", "36.png");

        var charged = await dentist.GetCaseAsync(opened.Id);
        Assert.Equal(4250m, charged!.TotalCost);
        Assert.True(xray.HasImage);
        var image = await records.GetXrayImageAsync(xray.Id);
        Assert.Equal(new byte[] { 1, 2, 3 }, image!.Value.Data);

        await records.DeleteXrayAsync(xray.Id);
        var after = await dentist.GetCaseAsync(opened.Id);
        Assert.Equal(4000m, after!.TotalCost);
        Assert.Empty(await records.GetXraysAsync(_patient));
    }

    [Fact]
    public async Task An_xray_charge_needs_a_case()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => Records().AddXrayAsync(new DentalXray
        {
            PatientId = _patient, Type = DentalXrayType.Opg, Charge = 400m,
        }, null, null, null));
    }

    // ── Tokens ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task Each_doctor_numbers_tokens_from_one_under_their_own_prefix()
    {
        var other = Guid.NewGuid();
        await using (var db = _db.CreateContext(_tenant))
        {
            db.Doctors.Add(new Doctor { Id = other, Name = "Dr. A. Kumar", ConsultationFee = 300m });
            await db.SaveChangesAsync();
        }

        var opd = new OpdService(_db.CreateFactory(_tenant), _clock, NullLogger<OpdService>.Instance);
        var now = _clock.Now;
        var v1 = await opd.BookVisitAsync(_patient, _doctor, now, null, 0);
        var k1 = await opd.BookVisitAsync(_patient, other, now, null, 0);
        var v2 = await opd.BookVisitAsync(_patient, _doctor, now, null, 0);

        Assert.Equal("DRVL-1", v1.TokenCode);
        Assert.Equal("DRAK-1", k1.TokenCode);
        Assert.Equal("DRVL-2", v2.TokenCode);
    }

    [Theory]
    [InlineData("Dr. Vijaya Laxmi", "DRVL")]
    [InlineData("Dr A Kumar", "DRAK")]
    [InlineData("Priya Nair", "DRPN")]
    [InlineData("dr. s. r. k. murthy rao", "DRSRKMR")]
    public void The_prefix_is_DR_and_the_initials(string name, string prefix)
        => Assert.Equal(prefix, TokenCodes.DerivePrefix(name));

    [Fact]
    public void A_prefix_already_taken_gets_a_number()
        => Assert.Equal("DRAK2", TokenCodes.MakeUnique("DRAK", ["DRAK", "DRVL"]));
}
