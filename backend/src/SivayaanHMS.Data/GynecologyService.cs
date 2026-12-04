using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;

namespace SivayaanHMS.Data;

/// <summary>One checklist item as the screen shows it.</summary>
/// <param name="State">done, due (inside its window), overdue (window passed) or upcoming.</param>
public sealed record MilestoneView(string Key, string Label, int FromWeek, int ToWeek, DateTime? From, DateTime? To, bool Done, string State);

public sealed record AntenatalVisitView(
    Guid Id, DateTime VisitedOn, string? GestationalAge, decimal? WeightKg, string? BloodPressure, decimal? FundalHeightCm,
    int? FetalHeartRate, string? Presentation, bool? Oedema, string? UrineAlbumin, string? UrineSugar, decimal? HbGdl,
    string? Notes, DateTime? NextVisitOn);

/// <summary>A pregnancy with its dates worked out, its risk flags and its checklist.</summary>
public sealed record PregnancyView(
    Guid Id, PregnancyStatus Status, DateTime? Lmp, DateTime? ScanEdd, DateTime? Edd,
    int? GestationalWeeks, int? GestationalDays, int? Trimester,
    string? RiskNotes, IReadOnlyList<string> RiskFlags, IReadOnlyList<MilestoneView> Milestones,
    IReadOnlyList<AntenatalVisitView> Visits, DateTime? NextVisitOn,
    DateTime? OutcomeOn, PregnancyOutcome? Outcome, Gender? BabyGender, decimal? BabyWeightKg,
    Guid? BabyPatientId, string? BabyPatientNo, string? OutcomeNotes, DateTime CreatedAt);

/// <summary>Everything the gynecology screen shows for one patient.</summary>
/// <param name="Restricted">The viewer is not a doctor: the confidential details
/// (see <see cref="GynecologyService"/>) have been left out, not just hidden.</param>
public sealed record GynecChart(
    Guid PatientId, string PatientName, string PatientNo, string AgeText, Gender Gender,
    GynecProfile? Profile, IReadOnlyList<PregnancyView> Pregnancies, bool Restricted = false);

/// <summary>What the outcome form sends.</summary>
public sealed record PregnancyOutcomeEntry(
    DateTime OutcomeOn, PregnancyOutcome Outcome, Gender? BabyGender, decimal? BabyWeightKg, string? Notes, bool RegisterBaby);

/// <summary>
/// Gynecology phase 1: background, pregnancies, antenatal visits, the
/// checklist and the outcome. Every detail is optional.
///
/// Every clinic login may use it. The confidential details are for doctors
/// (the API counts the Doctor and Admin roles) - <c>confidential</c>
/// false leaves them out of what is read and untouched by what is saved:
///   background   - abortions / miscarriages, contraception, past history, notes
///   pregnancy    - the doctor's risk notes, and a miscarriage or "other" outcome
///                  with its notes (shown to others only as "ended")
///   visits       - the visit notes
/// </summary>
public class GynecologyService(IDbContextFactory<AppDbContext> factory, IClock clock)
{
    /// <summary>Outcomes anyone may record and see; the others are confidential.</summary>
    public static bool IsBirth(PregnancyOutcome? o) =>
        o is PregnancyOutcome.NormalDelivery or PregnancyOutcome.Caesarean or PregnancyOutcome.AssistedDelivery;

    public async Task<GynecChart?> GetChartAsync(Guid patientId, bool confidential = true)
    {
        await using var db = await factory.CreateDbContextAsync();
        var patient = await db.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.Id == patientId);
        if (patient is null) return null;

        var profile = await db.GynecProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.PatientId == patientId);
        var pregnancies = await db.Pregnancies.AsNoTracking().Include(p => p.Visits)
            .Where(p => p.PatientId == patientId)
            .OrderByDescending(p => p.Status == PregnancyStatus.Ongoing).ThenByDescending(p => p.CreatedAt)
            .ToListAsync();

        var babyIds = pregnancies.Where(p => p.BabyPatientId != null).Select(p => p.BabyPatientId!.Value).ToList();
        var babyNos = await db.Patients.AsNoTracking().Where(p => babyIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.PatientNo);

        if (profile is not null) profile.Patient = null!;
        var views = pregnancies.Select(p => View(p, patient.Age, profile, babyNos)).ToList();
        if (!confidential)
        {
            if (profile is not null)
            {
                profile.Abortions = null;
                profile.Contraception = null;
                profile.PastHistory = null;
                profile.Notes = null;
            }
            views = views.Select(v => v with
            {
                RiskNotes = null,
                Outcome = IsBirth(v.Outcome) ? v.Outcome : null,
                OutcomeNotes = null,
                Visits = v.Visits.Select(x => x with { Notes = null }).ToList(),
            }).ToList();
        }
        return new GynecChart(patient.Id, patient.Name, patient.PatientNo, patient.AgeText, patient.Gender, profile,
            views, Restricted: !confidential);
    }

    private PregnancyView View(Pregnancy p, int patientAge, GynecProfile? profile, IReadOnlyDictionary<Guid, string> babyNos)
    {
        var today = clock.Now.Date;
        var edd = Obstetrics.Edd(p.Lmp, p.ScanEdd);
        // An ended pregnancy is not still counting weeks.
        var age = p.Status == PregnancyStatus.Ongoing ? Obstetrics.GestationalAge(edd, today) : null;
        var visits = p.Visits.Where(v => !v.IsDeleted).OrderByDescending(v => v.VisitedOn).ToList();
        var done = Done(p);

        var milestones = Obstetrics.Milestones.Select(m =>
        {
            var window = Obstetrics.Window(m, edd);
            var isDone = done.Contains(m.Key);
            var state = isDone ? "done"
                : window is not { } w || p.Status != PregnancyStatus.Ongoing ? "upcoming"
                : today > w.To ? "overdue"
                : today >= w.From ? "due"
                : "upcoming";
            return new MilestoneView(m.Key, m.Label, m.FromWeek, m.ToWeek, window?.From, window?.To, isDone, state);
        }).ToList();

        return new PregnancyView(
            p.Id, p.Status, p.Lmp, p.ScanEdd, edd, age?.Weeks, age?.Days, Obstetrics.Trimester(age),
            p.RiskNotes, p.Status == PregnancyStatus.Ongoing ? Obstetrics.RiskFlags(patientAge, profile, visits.FirstOrDefault()) : [],
            milestones,
            visits.Select(v =>
            {
                var at = Obstetrics.GestationalAge(edd, v.VisitedOn);
                return new AntenatalVisitView(v.Id, v.VisitedOn, at is { } a ? $"{a.Weeks}w {a.Days}d" : null,
                    v.WeightKg, v.BloodPressure, v.FundalHeightCm, v.FetalHeartRate, v.Presentation, v.Oedema,
                    v.UrineAlbumin, v.UrineSugar, v.HbGdl, v.Notes, v.NextVisitOn);
            }).ToList(),
            visits.Select(v => v.NextVisitOn).FirstOrDefault(),
            p.OutcomeOn, p.Outcome, p.BabyGender, p.BabyWeightKg,
            p.BabyPatientId, p.BabyPatientId is { } b ? babyNos.GetValueOrDefault(b) : null, p.OutcomeNotes, p.CreatedAt);
    }

    private static HashSet<string> Done(Pregnancy p) =>
        (p.CompletedMilestones ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet();

    // ── Background ──────────────────────────────────────────────────────────

    public async Task SaveProfileAsync(Guid patientId, GynecProfile values, bool confidential = true)
    {
        await using var db = await factory.CreateDbContextAsync();
        await EnsurePatientAsync(db, patientId);
        Check(values.Gravida, "Gravida"); Check(values.Para, "Para"); Check(values.Living, "Living");
        Check(values.Abortions, "Abortions"); Check(values.PreviousCaesareans, "Previous caesareans");
        Check(values.MenarcheAge, "Age at first period"); Check(values.CycleLengthDays, "Cycle length");

        var profile = await db.GynecProfiles.FirstOrDefaultAsync(p => p.PatientId == patientId);
        if (profile is null)
        {
            profile = new GynecProfile { PatientId = patientId };
            db.GynecProfiles.Add(profile);
        }

        profile.Gravida = values.Gravida;
        profile.Para = values.Para;
        profile.Living = values.Living;
        if (confidential) profile.Abortions = values.Abortions;
        profile.PreviousCaesareans = values.PreviousCaesareans;
        profile.MenarcheAge = values.MenarcheAge;
        profile.CycleLengthDays = values.CycleLengthDays;
        profile.CycleRegular = values.CycleRegular;
        profile.RhNegative = values.RhNegative;
        if (confidential)
        {
            profile.Contraception = Blank(values.Contraception);
            profile.PastHistory = Blank(values.PastHistory);
            profile.Notes = Blank(values.Notes);
        }
        await db.SaveChangesAsync();
    }

    // ── Pregnancies ─────────────────────────────────────────────────────────

    /// <summary>Starts a pregnancy. One ongoing at a time; the LMP and scan due date are both optional.</summary>
    public async Task<Guid> StartPregnancyAsync(Guid patientId, DateTime? lmp, DateTime? scanEdd, string? riskNotes, bool confidential = true)
    {
        if (!confidential) riskNotes = null;
        await using var db = await factory.CreateDbContextAsync();
        await EnsurePatientAsync(db, patientId);
        if (await db.Pregnancies.AnyAsync(p => p.PatientId == patientId && p.Status == PregnancyStatus.Ongoing))
            throw new InvalidOperationException("This patient already has an ongoing pregnancy. Record its outcome first.");
        CheckDates(lmp, scanEdd);

        var pregnancy = new Pregnancy { PatientId = patientId, Lmp = lmp?.Date, ScanEdd = scanEdd?.Date, RiskNotes = Blank(riskNotes) };
        db.Pregnancies.Add(pregnancy);
        await db.SaveChangesAsync();
        return pregnancy.Id;
    }

    public async Task UpdatePregnancyAsync(Guid pregnancyId, DateTime? lmp, DateTime? scanEdd, string? riskNotes, bool confidential = true)
    {
        CheckDates(lmp, scanEdd);
        await using var db = await factory.CreateDbContextAsync();
        var pregnancy = await PregnancyAsync(db, pregnancyId);
        pregnancy.Lmp = lmp?.Date;
        pregnancy.ScanEdd = scanEdd?.Date;
        if (confidential) pregnancy.RiskNotes = Blank(riskNotes);
        await db.SaveChangesAsync();
    }

    public async Task SetMilestoneAsync(Guid pregnancyId, string key, bool done)
    {
        if (Obstetrics.Milestones.All(m => m.Key != key))
            throw new InvalidOperationException("That is not on the antenatal checklist.");
        await using var db = await factory.CreateDbContextAsync();
        var pregnancy = await PregnancyAsync(db, pregnancyId);
        var set = Done(pregnancy);
        if (done) set.Add(key); else set.Remove(key);
        // Kept in checklist order, so the column reads the same every time.
        pregnancy.CompletedMilestones = string.Join(",", Obstetrics.Milestones.Select(m => m.Key).Where(set.Contains));
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Records how the pregnancy ended and closes it. With <c>RegisterBaby</c>
    /// (a birth only) the baby gets a patient record of its own - "Baby of
    /// {mother}", born that day, on the mother's number - which is what starts
    /// its vaccine schedule in Pediatrics.
    /// </summary>
    public async Task RecordOutcomeAsync(Guid pregnancyId, PregnancyOutcomeEntry entry, bool confidential = true)
    {
        if (!confidential && !IsBirth(entry.Outcome))
            throw new InvalidOperationException("Only a doctor can record this outcome.");
        if (entry.OutcomeOn.Date > clock.Now.Date)
            throw new InvalidOperationException("The outcome date cannot be in the future.");
        if (entry.BabyWeightKg is < 0 or > 10)
            throw new InvalidOperationException("Enter the baby's weight in kilograms.");

        await using var db = await factory.CreateDbContextAsync();
        var pregnancy = await PregnancyAsync(db, pregnancyId);
        var birth = entry.Outcome is PregnancyOutcome.NormalDelivery or PregnancyOutcome.Caesarean or PregnancyOutcome.AssistedDelivery;

        pregnancy.Status = PregnancyStatus.Ended;
        pregnancy.OutcomeOn = entry.OutcomeOn.Date;
        pregnancy.Outcome = entry.Outcome;
        pregnancy.BabyGender = birth ? entry.BabyGender : null;
        pregnancy.BabyWeightKg = birth ? entry.BabyWeightKg : null;
        if (confidential) pregnancy.OutcomeNotes = Blank(entry.Notes);
        else if (pregnancy.Status == PregnancyStatus.Ongoing) pregnancy.OutcomeNotes = null;

        if (birth && entry.RegisterBaby && pregnancy.BabyPatientId is null)
        {
            var mother = await db.Patients.AsNoTracking().FirstAsync(p => p.Id == pregnancy.PatientId);
            var baby = new Patient
            {
                PatientNo = await NumberService.NextAsync(db, NumberService.Patient),
                Name = $"Baby of {mother.Name}",
                Phone = mother.Phone,
                Gender = entry.BabyGender ?? Gender.Other,
                DateOfBirth = entry.OutcomeOn.Date,
                GuardianName = mother.Name,
                Address = mother.Address,
            };
            (baby.Age, baby.AgeMonths) = Patient.AgePartsFromDob(entry.OutcomeOn.Date);
            db.Patients.Add(baby);
            pregnancy.BabyPatientId = baby.Id;
        }

        await db.SaveChangesAsync();
    }

    /// <summary>Undoes an outcome recorded by mistake. A baby already registered keeps its record.</summary>
    public async Task ReopenAsync(Guid pregnancyId, bool confidential = true)
    {
        await using var db = await factory.CreateDbContextAsync();
        var pregnancy = await PregnancyAsync(db, pregnancyId);
        EnsureMayChange(pregnancy, confidential);
        if (await db.Pregnancies.AnyAsync(p => p.PatientId == pregnancy.PatientId && p.Id != pregnancyId && p.Status == PregnancyStatus.Ongoing))
            throw new InvalidOperationException("Another pregnancy is ongoing for this patient.");
        pregnancy.Status = PregnancyStatus.Ongoing;
        pregnancy.OutcomeOn = null;
        pregnancy.Outcome = null;
        await db.SaveChangesAsync();
    }

    /// <summary>Removes a pregnancy entered by mistake, with its visits (soft-deleted, like everything here).</summary>
    public async Task DeletePregnancyAsync(Guid pregnancyId, bool confidential = true)
    {
        await using var db = await factory.CreateDbContextAsync();
        var pregnancy = await db.Pregnancies.Include(p => p.Visits).FirstOrDefaultAsync(p => p.Id == pregnancyId)
            ?? throw new InvalidOperationException("That pregnancy no longer exists.");
        EnsureMayChange(pregnancy, confidential);
        foreach (var v in pregnancy.Visits) v.IsDeleted = true;
        pregnancy.IsDeleted = true;
        await db.SaveChangesAsync();
    }

    // ── Antenatal visits ────────────────────────────────────────────────────

    /// <summary>Adds a visit, or updates one when its id names an existing visit. Only the date is required.</summary>
    public async Task<Guid> SaveVisitAsync(Guid pregnancyId, AntenatalVisit values, bool confidential = true)
    {
        if (values.VisitedOn.Date > clock.Now.Date)
            throw new InvalidOperationException("The visit date cannot be in the future.");
        if (values.NextVisitOn is { } next && next.Date < values.VisitedOn.Date)
            throw new InvalidOperationException("The next visit cannot be before this one.");
        if (!string.IsNullOrWhiteSpace(values.BloodPressure) && Obstetrics.ParseBp(values.BloodPressure) is null)
            throw new InvalidOperationException("Write the blood pressure as 120/80.");
        if (values.WeightKg is < 0 or > 300 || values.HbGdl is < 0 or > 25 || values.FundalHeightCm is < 0 or > 60
            || values.FetalHeartRate is < 0 or > 250)
            throw new InvalidOperationException("One of the readings is out of range. Check the units.");

        await using var db = await factory.CreateDbContextAsync();
        await PregnancyAsync(db, pregnancyId);

        var visit = values.Id == Guid.Empty ? null
            : await db.AntenatalVisits.FirstOrDefaultAsync(v => v.Id == values.Id && v.PregnancyId == pregnancyId);
        if (visit is null)
        {
            visit = new AntenatalVisit { PregnancyId = pregnancyId };
            db.AntenatalVisits.Add(visit);
        }

        visit.VisitedOn = values.VisitedOn.Date;
        visit.WeightKg = values.WeightKg;
        visit.BloodPressure = Blank(values.BloodPressure)?.Replace(" ", "");
        visit.FundalHeightCm = values.FundalHeightCm;
        visit.FetalHeartRate = values.FetalHeartRate;
        visit.Presentation = Blank(values.Presentation);
        visit.Oedema = values.Oedema;
        visit.UrineAlbumin = Blank(values.UrineAlbumin);
        visit.UrineSugar = Blank(values.UrineSugar);
        visit.HbGdl = values.HbGdl;
        if (confidential) visit.Notes = Blank(values.Notes);
        visit.NextVisitOn = values.NextVisitOn?.Date;
        await db.SaveChangesAsync();
        return visit.Id;
    }

    public async Task DeleteVisitAsync(Guid visitId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var visit = await db.AntenatalVisits.FirstOrDefaultAsync(v => v.Id == visitId);
        if (visit is null) return;
        visit.IsDeleted = true;
        await db.SaveChangesAsync();
    }

    /// <summary>The patient of a pregnancy, for the print and for checks above.</summary>
    public async Task<Guid?> PatientOfPregnancyAsync(Guid pregnancyId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Pregnancies.Where(p => p.Id == pregnancyId).Select(p => (Guid?)p.PatientId).FirstOrDefaultAsync();
    }

    // ── Helpers ─────────────────────────────────────────────────────────────

    /// <summary>A pregnancy with a confidential outcome is the doctor's to reopen or delete.</summary>
    private static void EnsureMayChange(Pregnancy pregnancy, bool confidential)
    {
        if (!confidential && pregnancy.Outcome is { } o && !IsBirth(o))
            throw new InvalidOperationException("Only a doctor can change this pregnancy.");
    }

    private static async Task EnsurePatientAsync(AppDbContext db, Guid patientId)
    {
        if (!await db.Patients.AnyAsync(p => p.Id == patientId))
            throw new InvalidOperationException("That patient no longer exists.");
    }

    private static async Task<Pregnancy> PregnancyAsync(AppDbContext db, Guid id) =>
        await db.Pregnancies.FirstOrDefaultAsync(p => p.Id == id)
        ?? throw new InvalidOperationException("That pregnancy no longer exists.");

    private void CheckDates(DateTime? lmp, DateTime? scanEdd)
    {
        var today = clock.Now.Date;
        if (lmp is { } l && (l.Date > today || l.Date < today.AddDays(-320)))
            throw new InvalidOperationException("The LMP must be within the last 45 weeks.");
        if (scanEdd is { } e && (e.Date < today.AddDays(-60) || e.Date > today.AddDays(300)))
            throw new InvalidOperationException("The scan due date does not look right. Check the year.");
    }

    private static void Check(int? value, string what)
    {
        if (value is < 0 or > 60) throw new InvalidOperationException($"{what} is out of range.");
    }

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
