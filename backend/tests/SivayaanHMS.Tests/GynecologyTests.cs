using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Api.Auth;
using SivayaanHMS.Api.Controllers;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Tests;

/// <summary>Pregnancy dates and risk flags: pure arithmetic.</summary>
[Trait("Category", TestCategory.Dev)]
public class ObstetricsTests
{
    [Fact]
    public void The_due_date_is_280_days_after_the_lmp_unless_a_scan_says_otherwise()
    {
        Assert.Equal(new DateTime(2027, 6, 8), Obstetrics.Edd(new DateTime(2026, 9, 1), null));
        Assert.Equal(new DateTime(2027, 6, 15), Obstetrics.Edd(new DateTime(2026, 9, 1), new DateTime(2027, 6, 15)));
        Assert.Null(Obstetrics.Edd(null, null));
    }

    [Fact]
    public void Weeks_and_trimester_count_from_the_due_date()
    {
        var edd = Obstetrics.Edd(new DateTime(2026, 9, 1), null);
        var age = Obstetrics.GestationalAge(edd, new DateTime(2026, 12, 4));   // 94 days
        Assert.Equal((13, 3), age);
        Assert.Equal(1, Obstetrics.Trimester(age));
        Assert.Equal(2, Obstetrics.Trimester((14, 0)));
        Assert.Equal(3, Obstetrics.Trimester((28, 0)));
        Assert.Null(Obstetrics.GestationalAge(edd, new DateTime(2026, 8, 1)));   // before the LMP
    }

    [Fact]
    public void A_checklist_window_runs_from_the_first_week_to_the_end_of_the_last()
    {
        var edd = Obstetrics.Edd(new DateTime(2026, 9, 1), null);
        var anomaly = Obstetrics.Milestones.Single(m => m.Key == "anomaly-scan");   // weeks 18-22
        var (from, to) = Obstetrics.Window(anomaly, edd)!.Value;
        Assert.Equal(new DateTime(2026, 9, 1).AddDays(18 * 7), from);
        Assert.Equal(new DateTime(2026, 9, 1).AddDays(22 * 7 + 6), to);
    }

    [Fact]
    public void Risk_flags_come_only_from_what_was_recorded()
    {
        Assert.Empty(Obstetrics.RiskFlags(28, null, null));
        Assert.Empty(Obstetrics.RiskFlags(28, new GynecProfile(), new AntenatalVisit()));

        var flags = Obstetrics.RiskFlags(36, new GynecProfile { PreviousCaesareans = 1, RhNegative = true },
            new AntenatalVisit { BloodPressure = "142/88", HbGdl = 9.8m });
        Assert.Equal(["Age 35 or over", "Previous caesarean (1)", "Rh negative", "High blood pressure (142/88)", "Anaemia (Hb 9.8)"], flags);

        Assert.Empty(Obstetrics.RiskFlags(30, null, new AntenatalVisit { BloodPressure = "120/80", HbGdl = 11.5m }));
    }

    [Fact]
    public void Blood_pressure_is_read_only_when_written_as_two_numbers()
    {
        Assert.Equal((120, 80), Obstetrics.ParseBp(" 120 / 80 "));
        Assert.Null(Obstetrics.ParseBp("high"));
        Assert.Null(Obstetrics.ParseBp(null));
    }

    [Fact]
    public void There_is_nowhere_to_record_the_sex_of_a_foetus()
    {
        // PCPNDT: only the outcome of a birth carries the baby's sex.
        Assert.DoesNotContain(typeof(AntenatalVisit).GetProperties(), p => p.PropertyType == typeof(Gender) || p.PropertyType == typeof(Gender?));
        Assert.Equal(["BabyGender"], typeof(Pregnancy).GetProperties()
            .Where(p => p.PropertyType == typeof(Gender) || p.PropertyType == typeof(Gender?)).Select(p => p.Name));
    }
}

/// <summary>Every clinic login reaches gynecology; the confidential details are left out by the service.</summary>
[Trait("Category", TestCategory.Dev)]
public class GynecologyAccessTests
{
    [Fact]
    public void Every_gynecology_endpoint_needs_a_clinic_login_and_nothing_more()
    {
        var type = typeof(GynecologyController);
        var policy = Assert.Single(type.GetCustomAttributes<AuthorizeAttribute>());
        Assert.Null(policy.Policy);   // the default: a signed-in user of this clinic
        Assert.Null(policy.Roles);

        foreach (var action in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            Assert.Empty(action.GetCustomAttributes<AllowAnonymousAttribute>());
            Assert.Empty(action.GetCustomAttributes<AuthorizeAttribute>());
        }
    }
}

/// <summary>Background, pregnancy, visits, checklist and outcome against a real database.</summary>
[Trait("Category", TestCategory.QA)]
public sealed class GynecologyServiceTests : IAsyncLifetime
{
    private readonly TestDb _db = new();
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly PackageClock _clock = new(new DateTime(2026, 12, 4, 10, 0, 0));
    private readonly Guid _mother = Guid.NewGuid();
    private GynecologyService _gyn = null!;

    public async Task InitializeAsync()
    {
        await _db.MigrateAsync();
        _gyn = new GynecologyService(_db.CreateFactory(_tenant), _clock);
        await using var db = _db.CreateContext(_tenant);
        db.Patients.Add(new Patient { Id = _mother, PatientNo = "G00001", Name = "Lakshmi Devi", Phone = "9160494929", Age = 36, Gender = Gender.Female });
        await db.SaveChangesAsync();
    }

    public Task DisposeAsync()
    {
        _db.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Everything_is_optional()
    {
        await _gyn.SaveProfileAsync(_mother, new GynecProfile());
        var id = await _gyn.StartPregnancyAsync(_mother, null, null, null);
        await _gyn.SaveVisitAsync(id, new AntenatalVisit { VisitedOn = _clock.Now });

        var chart = (await _gyn.GetChartAsync(_mother))!;
        var p = Assert.Single(chart.Pregnancies);
        Assert.Null(p.Edd);
        Assert.Null(p.GestationalWeeks);
        // Age 36 is on the patient record already; nothing else was given.
        Assert.Equal(["Age 35 or over"], p.RiskFlags);
        Assert.All(p.Milestones, m => Assert.Equal("upcoming", m.State));
        Assert.Single(p.Visits);
    }

    [Fact]
    public async Task A_pregnancy_shows_its_dates_risks_checklist_and_next_visit()
    {
        await _gyn.SaveProfileAsync(_mother, new GynecProfile { Gravida = 2, Para = 1, Living = 1, PreviousCaesareans = 1 });
        var id = await _gyn.StartPregnancyAsync(_mother, new DateTime(2026, 9, 1), null, "Twins on scan");
        await _gyn.SetMilestoneAsync(id, "dating-scan", true);
        await _gyn.SaveVisitAsync(id, new AntenatalVisit
        {
            VisitedOn = new DateTime(2026, 12, 1), WeightKg = 61.5m, BloodPressure = "150 / 95", HbGdl = 10.2m,
            NextVisitOn = new DateTime(2026, 12, 29),
        });

        var p = Assert.Single((await _gyn.GetChartAsync(_mother))!.Pregnancies);
        Assert.Equal(new DateTime(2027, 6, 8), p.Edd);
        Assert.Equal((13, 3), (p.GestationalWeeks!.Value, p.GestationalDays!.Value));
        Assert.Equal(1, p.Trimester);
        Assert.Contains("High blood pressure (150/95)", p.RiskFlags);
        Assert.Contains("Previous caesarean (1)", p.RiskFlags);
        Assert.Equal("Twins on scan", p.RiskNotes);
        Assert.Equal(new DateTime(2026, 12, 29), p.NextVisitOn);
        Assert.Equal("13w 0d", p.Visits[0].GestationalAge);

        Assert.Equal("done", p.Milestones.Single(m => m.Key == "dating-scan").State);
        Assert.Equal("overdue", p.Milestones.Single(m => m.Key == "booking-bloods").State);   // weeks 6-12, now 13w
        Assert.Equal("due", p.Milestones.Single(m => m.Key == "nt-scan").State);              // weeks 11-13
        Assert.Equal("upcoming", p.Milestones.Single(m => m.Key == "ogtt").State);
    }

    [Fact]
    public async Task One_ongoing_pregnancy_at_a_time_and_dates_are_checked()
    {
        await _gyn.StartPregnancyAsync(_mother, new DateTime(2026, 9, 1), null, null);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _gyn.StartPregnancyAsync(_mother, null, null, null));

        var id = Assert.Single((await _gyn.GetChartAsync(_mother))!.Pregnancies).Id;
        await Assert.ThrowsAsync<InvalidOperationException>(() => _gyn.UpdatePregnancyAsync(id, new DateTime(2027, 1, 1), null, null));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _gyn.SaveVisitAsync(id, new AntenatalVisit { VisitedOn = _clock.Now, BloodPressure = "high" }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _gyn.SaveVisitAsync(id, new AntenatalVisit { VisitedOn = _clock.Now.AddDays(1) }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _gyn.SetMilestoneAsync(id, "not-a-thing", true));
    }

    [Fact]
    public async Task A_birth_closes_the_pregnancy_and_can_register_the_baby()
    {
        var id = await _gyn.StartPregnancyAsync(_mother, new DateTime(2026, 3, 1), null, null);
        await _gyn.RecordOutcomeAsync(id, new PregnancyOutcomeEntry(
            new DateTime(2026, 12, 2), PregnancyOutcome.Caesarean, Gender.Female, 3.1m, null, RegisterBaby: true));

        var p = Assert.Single((await _gyn.GetChartAsync(_mother))!.Pregnancies);
        Assert.Equal(PregnancyStatus.Ended, p.Status);
        Assert.Null(p.GestationalWeeks);
        Assert.Empty(p.RiskFlags);
        Assert.NotNull(p.BabyPatientNo);

        await using var db = _db.CreateContext(_tenant);
        var baby = await db.Patients.SingleAsync(x => x.Id == p.BabyPatientId);
        Assert.Equal("Baby of Lakshmi Devi", baby.Name);
        Assert.Equal(new DateTime(2026, 12, 2), baby.DateOfBirth);
        Assert.Equal(Gender.Female, baby.Gender);
        Assert.Equal("9160494929", baby.Phone);

        // A new pregnancy can start once the last one has ended.
        await _gyn.StartPregnancyAsync(_mother, null, null, null);
    }

    [Fact]
    public async Task A_non_doctor_sees_and_saves_everything_but_the_confidential_details()
    {
        await _gyn.SaveProfileAsync(_mother, new GynecProfile
        {
            Gravida = 3, Para = 1, Living = 1, Abortions = 1, Contraception = "IUCD", PastHistory = "D&C 2024", Notes = "Private",
        });
        var id = await _gyn.StartPregnancyAsync(_mother, new DateTime(2026, 9, 1), null, "Doctor's note");
        await _gyn.SaveVisitAsync(id, new AntenatalVisit { VisitedOn = new DateTime(2026, 12, 1), BloodPressure = "120/80", Notes = "Visit note" });

        var seen = (await _gyn.GetChartAsync(_mother, confidential: false))!;
        Assert.True(seen.Restricted);
        Assert.Equal(3, seen.Profile!.Gravida);
        Assert.Null(seen.Profile.Abortions);
        Assert.Null(seen.Profile.Contraception);
        Assert.Null(seen.Profile.PastHistory);
        Assert.Null(seen.Profile.Notes);
        var p = Assert.Single(seen.Pregnancies);
        Assert.Equal(new DateTime(2027, 6, 8), p.Edd);
        Assert.Null(p.RiskNotes);
        Assert.Equal("120/80", p.Visits[0].BloodPressure);
        Assert.Null(p.Visits[0].Notes);

        // Saving from the reception leaves every hidden value as the doctor wrote it.
        await _gyn.SaveProfileAsync(_mother, new GynecProfile { Gravida = 3, Para = 1, Living = 1, PreviousCaesareans = 1 }, confidential: false);
        await _gyn.UpdatePregnancyAsync(id, new DateTime(2026, 9, 2), null, null, confidential: false);
        await _gyn.SaveVisitAsync(id, new AntenatalVisit { Id = p.Visits[0].Id, VisitedOn = new DateTime(2026, 12, 1), BloodPressure = "122/80" }, confidential: false);

        var doctor = (await _gyn.GetChartAsync(_mother))!;
        Assert.False(doctor.Restricted);
        Assert.Equal(1, doctor.Profile!.Abortions);
        Assert.Equal(1, doctor.Profile.PreviousCaesareans);
        Assert.Equal("IUCD", doctor.Profile.Contraception);
        Assert.Equal("D&C 2024", doctor.Profile.PastHistory);
        Assert.Equal("Private", doctor.Profile.Notes);
        Assert.Equal("Doctor's note", doctor.Pregnancies[0].RiskNotes);
        Assert.Equal(new DateTime(2026, 9, 2), doctor.Pregnancies[0].Lmp);
        Assert.Equal("122/80", doctor.Pregnancies[0].Visits[0].BloodPressure);
        Assert.Equal("Visit note", doctor.Pregnancies[0].Visits[0].Notes);
    }

    [Fact]
    public async Task A_miscarriage_is_the_doctors_to_record_and_shows_to_others_only_as_ended()
    {
        var id = await _gyn.StartPregnancyAsync(_mother, new DateTime(2026, 10, 1), null, null);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _gyn.RecordOutcomeAsync(id,
            new PregnancyOutcomeEntry(new DateTime(2026, 11, 20), PregnancyOutcome.Miscarriage, null, null, null, false), confidential: false));

        await _gyn.RecordOutcomeAsync(id, new PregnancyOutcomeEntry(new DateTime(2026, 11, 20), PregnancyOutcome.Miscarriage, null, null, "8 weeks", false));
        var p = Assert.Single((await _gyn.GetChartAsync(_mother, confidential: false))!.Pregnancies);
        Assert.Equal(PregnancyStatus.Ended, p.Status);
        Assert.Null(p.Outcome);
        Assert.Null(p.OutcomeNotes);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _gyn.ReopenAsync(id, confidential: false));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _gyn.DeletePregnancyAsync(id, confidential: false));

        // A birth anyone may record, and see.
        var next = await _gyn.StartPregnancyAsync(_mother, null, null, null, confidential: false);
        await _gyn.RecordOutcomeAsync(next, new PregnancyOutcomeEntry(new DateTime(2026, 12, 2), PregnancyOutcome.NormalDelivery, Gender.Male, 3m, null, false), confidential: false);
        Assert.Contains((await _gyn.GetChartAsync(_mother, confidential: false))!.Pregnancies, x => x.Outcome == PregnancyOutcome.NormalDelivery);
    }

    [Fact]
    public async Task A_miscarriage_keeps_no_baby_details_and_an_outcome_can_be_undone()
    {
        var id = await _gyn.StartPregnancyAsync(_mother, new DateTime(2026, 10, 1), null, null);
        await _gyn.RecordOutcomeAsync(id, new PregnancyOutcomeEntry(
            new DateTime(2026, 11, 20), PregnancyOutcome.Miscarriage, Gender.Male, 1m, "8 weeks", RegisterBaby: true));

        var p = Assert.Single((await _gyn.GetChartAsync(_mother))!.Pregnancies);
        Assert.Null(p.BabyGender);
        Assert.Null(p.BabyWeightKg);
        Assert.Null(p.BabyPatientId);

        await _gyn.ReopenAsync(id);
        Assert.Equal(PregnancyStatus.Ongoing, Assert.Single((await _gyn.GetChartAsync(_mother))!.Pregnancies).Status);

        await _gyn.DeletePregnancyAsync(id);
        Assert.Empty((await _gyn.GetChartAsync(_mother))!.Pregnancies);
    }
}
