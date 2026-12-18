using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;

namespace SivayaanHMS.Data.Enterprise;

/// <summary>How a clinic is doing, in one word support can act on. Sorted worst first.</summary>
public enum ClinicHealth { AtRisk, Slipping, NotStarted, Steady, Thriving, Off }

/// <summary>A time window of the console: how long, and how many bars its chart has.</summary>
public sealed record WatchWindow(string Key, TimeSpan Span, int Slices)
{
    public static readonly IReadOnlyList<WatchWindow> All =
    [
        new("4h", TimeSpan.FromHours(4), 16), new("24h", TimeSpan.FromHours(24), 24),
        new("7d", TimeSpan.FromDays(7), 28), new("30d", TimeSpan.FromDays(30), 30),
    ];

    public static WatchWindow Parse(string? key)
        => All.FirstOrDefault(w => w.Key == (string.IsNullOrWhiteSpace(key) ? "24h" : key.Trim()))
           ?? throw new InvalidOperationException("Choose a window of 4h, 24h, 7d or 30d.");

    public TimeSpan Slice => Span / Slices;
}

public sealed record OnboardingStep(string Name, bool Done);

public sealed record ClinicHealthRow(
    Guid TenantId, string ClinicName, string Slug, DateTime RegisteredOn, bool IsActive,
    DateTime? LicenseExpiresOn, string LicenseStatus, int LicenseDaysRemaining,
    ClinicHealth Health, string Why,
    int UsersSeen, int Users, int Records, int RecordsBefore, int[] Trend,
    int Refusals, int Failures, int FailedSignIns, DateTime? LastSeen,
    int OnboardingDone, int OnboardingTotal);

public sealed record HealthBoard(
    string Window, DateTime From, DateTime To,
    int ClinicsWorking, int PeopleSeen, int NeedACall, int LicencesDueSoon,
    List<ClinicHealthRow> Clinics);

public sealed record UserWatch(
    Guid UserId, string Username, string DisplayName, string Role, bool IsActive,
    DateTime? LastSeen, ClientDevice? Device, int SignIns, int FailedSignIns,
    int Records, int Refusals, int Failures, int[] Use, int[] Made);

public sealed record WatchSlice(DateTime From, int Records, int Requests);

public sealed record WatchIssueRow(string Area, WatchIssueKind Kind, int Count, string Who);

/// <summary>One line of the clinic's "what happened" list. Tone is ok, warn or crit.</summary>
public sealed record WatchEvent(DateTime At, string Who, string What, string Tone);

public sealed record KindCount(string Kind, int Count);

public sealed record ClinicWatch(
    ClinicHealthRow Clinic, bool WhatsAppEnabled, string Window, DateTime From, DateTime To, int SliceMinutes,
    List<WatchSlice> Slices, List<KindCount> ByKind, List<OnboardingStep> Onboarding,
    List<UserWatch> Users, List<WatchIssueRow> Issues, List<WatchEvent> Events);

/// <summary>The facts a clinic's health is judged on - see <see cref="EnterpriseHealthService.Judge"/>.</summary>
public sealed record HealthFacts(
    bool IsActive, bool LicenceExpired, bool AnyRecords, int Last7, int Prev7, int DaysActive7,
    int? DaysSinceLastRecord, string? NextStep, int Refusals7, int Failures7);

/// <summary>
/// The Enterprise Admin's view of every clinic: health, people, records, refusals and
/// onboarding, over a 4-hour to 30-day window; and one clinic's detail, user by user.
///
/// Reads the watch tables (EnterpriseWatch, EnterpriseRollup) and, for onboarding and "has it
/// ever been used", counts and dates from the clinic tables - grouped in the database, the
/// same way the console's Usage tab does. Never a row's contents: no patient, bill, visit or
/// prescription leaves the database through here, only how many and when. Read-only.
/// </summary>
public sealed class EnterpriseHealthService(DbContextOptions<AppDbContext> options, IClock clock)
{
    private static readonly Guid NoUser = Guid.Empty;
    private const int TrendBars = 8;

    public const string StepDoctor = "Doctor set up";
    public const string StepPatient = "First patient";
    public const string StepVisit = "First visit";
    public const string StepBill = "First bill";
    public const string StepStaff = "Staff added";
    public const string StepFiveDays = "Used on 5 days";

    private static readonly Dictionary<string, (string One, string Many)> KindWords = new()
    {
        ["Patients"] = ("patient", "patients"), ["Visits"] = ("visit", "visits"),
        ["Appointments"] = ("appointment", "appointments"), ["PharmacyBills"] = ("pharmacy bill", "pharmacy bills"),
        ["DiagnosticBills"] = ("diagnostic bill", "diagnostic bills"), ["LabOrders"] = ("lab order", "lab orders"),
        ["ProcedureBills"] = ("procedure bill", "procedure bills"), ["DentalCases"] = ("dental case", "dental cases"),
        ["Vaccinations"] = ("vaccination", "vaccinations"), ["Admissions"] = ("admission", "admissions"),
    };

    /// <summary>
    /// The health rules, in order - the first that fits wins:
    /// switched off; licence expired; never entered a record (and the onboarding step it is
    /// stuck at); no record for 3 days or more (at risk); records this week under 60% of last
    /// week's, when last week had at least 10 (slipping); records on 5 of the last 7 days and
    /// at least 90% of last week's (thriving); otherwise steady.
    /// </summary>
    public static (ClinicHealth Health, string Why) Judge(HealthFacts f)
    {
        if (!f.IsActive) return (ClinicHealth.Off, "Switched off");
        if (f.LicenceExpired) return (ClinicHealth.AtRisk, "Licence expired");
        if (!f.AnyRecords)
            return (ClinicHealth.NotStarted, f.NextStep is null ? "No records yet" : $"Stuck at: {f.NextStep.ToLowerInvariant()}");
        if (f.DaysSinceLastRecord is >= 3)
            return (ClinicHealth.AtRisk, $"No record in {f.DaysSinceLastRecord} days");
        if (f.Prev7 >= 10 && f.Last7 < f.Prev7 * 0.6)
        {
            var down = (int)Math.Round(100.0 * (f.Prev7 - f.Last7) / f.Prev7);
            return (ClinicHealth.Slipping, $"Records down {down}% on last week");
        }
        if (f.DaysActive7 >= 5 && f.Last7 >= f.Prev7 * 0.9)
            return (ClinicHealth.Thriving, $"{f.Last7} records this week");
        if (f.Failures7 > 0) return (ClinicHealth.Steady, $"{f.Failures7} server errors this week");
        if (f.Refusals7 > 0) return (ClinicHealth.Steady, $"{f.Refusals7} refusals this week");
        return (ClinicHealth.Steady, $"{f.Last7} records this week");
    }

    public async Task<HealthBoard> BoardAsync(string? window, CancellationToken ct = default)
    {
        var w = WatchWindow.Parse(window);
        var (from, to) = Range(w);
        await using var db = Db();
        var (rows, _) = await RowsAsync(db, w, from, to, only: null, ct);

        var today = clock.Now.Date;
        return new HealthBoard(
            w.Key, from, to,
            ClinicsWorking: rows.Count(r => r.Records > 0),
            PeopleSeen: rows.Sum(r => r.UsersSeen),
            NeedACall: rows.Count(r => r.Health is ClinicHealth.AtRisk or ClinicHealth.Slipping or ClinicHealth.NotStarted),
            LicencesDueSoon: rows.Count(r => r.IsActive && r.LicenseExpiresOn is { } e && e.Date >= today && (e.Date - today).Days <= 14),
            rows);
    }

    public async Task<ClinicWatch> ClinicAsync(Guid tenantId, string? window, CancellationToken ct = default)
    {
        var w = WatchWindow.Parse(window);
        var (from, to) = Range(w);
        await using var db = Db();

        var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantId, ct)
            ?? throw new InvalidOperationException("That clinic is not registered.");
        var (rows, steps) = await RowsAsync(db, w, from, to, tenantId, ct);
        var row = rows.Single();

        var users = await db.Users.AsNoTracking().IgnoreQueryFilters()
            .Where(u => u.TenantId == tenantId && !u.IsDeleted)
            .OrderBy(u => u.Username)
            .Select(u => new { u.Id, u.Username, u.DisplayName, u.Role, u.IsActive })
            .ToListAsync(ct);

        var made = await db.EnterpriseActivity.AsNoTracking()
            .Where(a => a.TenantId == tenantId && a.BucketStart >= from && a.BucketStart < to)
            .Select(a => new { a.UserId, a.BucketStart, a.Kind, a.Count })
            .ToListAsync(ct);
        var seen = await db.EnterprisePresence.AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.BucketStart >= from && p.BucketStart < to)
            .Select(p => new { p.UserId, p.BucketStart, p.Requests })
            .ToListAsync(ct);
        var lastSeen = await db.EnterprisePresence.AsNoTracking()
            .Where(p => p.TenantId == tenantId)
            .GroupBy(p => p.UserId)
            .Select(g => g.OrderByDescending(p => p.LastAt).Select(p => new { p.UserId, p.LastAt, p.Device }).First())
            .ToListAsync(ct);
        var issues = await db.EnterpriseIssues.AsNoTracking()
            .Where(i => i.TenantId == tenantId && i.BucketStart >= from && i.BucketStart < to)
            .Select(i => new { i.UserId, i.BucketStart, i.Kind, i.Area, i.Count })
            .ToListAsync(ct);
        var signIns = await db.EnterpriseSignIns.AsNoTracking()
            .Where(s => s.TenantId == tenantId && s.At >= from && s.At < to)
            .OrderByDescending(s => s.At).Take(500)
            .Select(s => new { s.UserId, s.Username, s.At, s.Outcome, s.Device })
            .ToListAsync(ct);

        var names = users.ToDictionary(u => u.Id, u => string.IsNullOrWhiteSpace(u.DisplayName) ? u.Username : u.DisplayName);
        string Who(Guid id) => id == NoUser ? "Before sign-in" : names.GetValueOrDefault(id, "A removed user");
        int SliceOf(DateTime at) => (int)((at - from).Ticks / w.Slice.Ticks);
        int[] Bars<T>(IEnumerable<T> items, Func<T, DateTime> at, Func<T, int> count)
        {
            var bars = new int[w.Slices];
            foreach (var item in items)
            {
                var i = SliceOf(at(item));
                if (i >= 0 && i < w.Slices) bars[i] += count(item);
            }
            return bars;
        }

        var slicesMade = Bars(made, a => a.BucketStart, a => a.Count);
        var slicesSeen = Bars(seen, p => p.BucketStart, p => p.Requests);
        var slices = Enumerable.Range(0, w.Slices)
            .Select(i => new WatchSlice(from + w.Slice * i, slicesMade[i], slicesSeen[i])).ToList();

        var byKind = made.GroupBy(a => a.Kind)
            .Select(g => new KindCount(g.Key, g.Sum(a => a.Count)))
            .OrderByDescending(k => k.Count).ToList();

        var userRows = users.Select(u =>
        {
            var last = lastSeen.FirstOrDefault(l => l.UserId == u.Id);
            return new UserWatch(
                u.Id, u.Username, u.DisplayName, u.Role.ToString(), u.IsActive,
                last?.LastAt, last?.Device,
                SignIns: signIns.Count(s => s.UserId == u.Id && s.Outcome == SignInOutcome.SignedIn),
                FailedSignIns: signIns.Count(s => s.UserId == u.Id && s.Outcome != SignInOutcome.SignedIn),
                Records: made.Where(a => a.UserId == u.Id).Sum(a => a.Count),
                Refusals: issues.Where(i => i.UserId == u.Id && i.Kind == WatchIssueKind.Refused).Sum(i => i.Count),
                Failures: issues.Where(i => i.UserId == u.Id && i.Kind == WatchIssueKind.Failed).Sum(i => i.Count),
                Use: Bars(seen.Where(p => p.UserId == u.Id), p => p.BucketStart, p => p.Requests),
                Made: Bars(made.Where(a => a.UserId == u.Id), a => a.BucketStart, a => a.Count));
        })
        // People who did something in the window first, then the rest by name.
        .OrderByDescending(u => u.Records + u.Use.Sum() > 0).ThenByDescending(u => u.LastSeen).ToList();

        var issueRows = issues.GroupBy(i => new { i.Area, i.Kind })
            .Select(g => new WatchIssueRow(g.Key.Area, g.Key.Kind, g.Sum(i => i.Count),
                string.Join(", ", g.GroupBy(i => i.UserId).OrderByDescending(x => x.Sum(i => i.Count)).Select(x => Who(x.Key)))))
            .OrderByDescending(i => i.Kind).ThenByDescending(i => i.Count).ToList();

        var events = new List<WatchEvent>();
        foreach (var s in signIns)
        {
            var who = s.UserId == NoUser ? "Unknown name" : Who(s.UserId);
            var device = s.Device.ToString().ToLowerInvariant();
            events.Add(s.Outcome switch
            {
                SignInOutcome.SignedIn => new WatchEvent(s.At, who, $"signed in · {device}", "ok"),
                SignInOutcome.LicenceExpired => new WatchEvent(s.At, who, "could not sign in: licence expired", "crit"),
                _ => new WatchEvent(s.At, who, $"sign-in refused · {device}", "warn"),
            });
        }
        foreach (var g in issues.GroupBy(i => new { i.BucketStart, i.UserId, i.Kind, i.Area }))
        {
            var n = g.Sum(i => i.Count);
            events.Add(g.Key.Kind == WatchIssueKind.Failed
                ? new WatchEvent(g.Key.BucketStart, Who(g.Key.UserId), $"server error in {g.Key.Area}{Times(n)}", "crit")
                : new WatchEvent(g.Key.BucketStart, Who(g.Key.UserId), $"refused in {g.Key.Area}{Times(n)}", "warn"));
        }
        foreach (var g in made.GroupBy(a => new { a.BucketStart, a.UserId }))
        {
            var what = string.Join(", ", g.OrderByDescending(a => a.Count).Select(a => Words(a.Kind, a.Count)));
            events.Add(new WatchEvent(g.Key.BucketStart, Who(g.Key.UserId), $"entered {what}", "ok"));
        }

        return new ClinicWatch(
            row, tenant.WhatsAppEnabled, w.Key, from, to, (int)w.Slice.TotalMinutes,
            slices, byKind, steps[tenantId], userRows, issueRows,
            events.OrderByDescending(e => e.At).Take(40).ToList());
    }

    private static string Times(int n) => n == 1 ? "" : $" ({n} times)";

    private static string Words(string kind, int n)
        => KindWords.TryGetValue(kind, out var w) ? $"{n} {(n == 1 ? w.One : w.Many)}" : $"{n} {kind}";

    /// <summary>The window ends with the current 15-minute slot.</summary>
    private (DateTime From, DateTime To) Range(WatchWindow w)
    {
        var to = EnterpriseWatch.SlotOf(clock.Now) + EnterpriseWatch.Slot;
        return (to - w.Span, to);
    }

    private AppDbContext Db() => new TenantScopedDbContextFactory(options, Guid.Empty).CreateDbContext();

    /// <summary>How many of <paramref name="ids"/> are registered clinics - for the festive themes' clinic list.</summary>
    public async Task<int> CountClinicsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default)
    {
        await using var db = Db();
        return await db.Tenants.AsNoTracking().CountAsync(t => ids.Contains(t.Id), ct);
    }

    private sealed record Tally(Guid TenantId, int Count, DateTime? LastAt);

    private static Task<List<Tally>> TallyAsync<T>(IQueryable<T> rows, Guid? only, CancellationToken ct) where T : BaseEntity
        => rows.AsNoTracking().IgnoreQueryFilters()
            .Where(r => !r.IsDeleted && (only == null || r.TenantId == only))
            .GroupBy(r => r.TenantId)
            .Select(g => new Tally(g.Key, g.Count(), g.Max(r => (DateTime?)r.CreatedAt)))
            .ToListAsync(ct);

    private async Task<(List<ClinicHealthRow> Rows, Dictionary<Guid, List<OnboardingStep>> Steps)> RowsAsync(
        AppDbContext db, WatchWindow w, DateTime from, DateTime to, Guid? only, CancellationToken ct)
    {
        var now = clock.Now;
        var weekStart = to - TimeSpan.FromDays(7);
        var since = new[] { from - w.Span, to - TimeSpan.FromDays(14), EnterpriseWatch.SlotOf(now - EnterpriseRollup.Keep) }.Min();

        var tenants = await db.Tenants.AsNoTracking()
            .Where(t => only == null || t.Id == only)
            .OrderBy(t => t.ClinicName).ToListAsync(ct);

        // One query at a time: a DbContext runs one at a time, and the console is one person.
        var activity = await db.EnterpriseActivity.AsNoTracking()
            .Where(a => a.BucketStart >= since && (only == null || a.TenantId == only))
            .GroupBy(a => new { a.TenantId, a.BucketStart })
            .Select(g => new { g.Key.TenantId, g.Key.BucketStart, Count = g.Sum(a => a.Count) })
            .ToListAsync(ct);
        var usersSeen = await db.EnterprisePresence.AsNoTracking()
            .Where(p => p.BucketStart >= from && p.BucketStart < to && (only == null || p.TenantId == only))
            .GroupBy(p => p.TenantId)
            .Select(g => new { TenantId = g.Key, Users = g.Select(p => p.UserId).Distinct().Count() })
            .ToDictionaryAsync(x => x.TenantId, x => x.Users, ct);
        var lastSeen = await db.EnterprisePresence.AsNoTracking()
            .Where(p => only == null || p.TenantId == only)
            .GroupBy(p => p.TenantId)
            .Select(g => new { TenantId = g.Key, LastAt = g.Max(p => p.LastAt) })
            .ToDictionaryAsync(x => x.TenantId, x => (DateTime?)x.LastAt, ct);
        var issueFrom = from < weekStart ? from : weekStart;
        var issues = await db.EnterpriseIssues.AsNoTracking()
            .Where(i => i.BucketStart >= issueFrom && (only == null || i.TenantId == only))
            .GroupBy(i => new { i.TenantId, i.BucketStart, i.Kind })
            .Select(g => new { g.Key.TenantId, g.Key.BucketStart, g.Key.Kind, Count = g.Sum(i => i.Count) })
            .ToListAsync(ct);
        var failedSignIns = await db.EnterpriseSignIns.AsNoTracking()
            .Where(s => s.At >= from && s.At < to && s.Outcome != SignInOutcome.SignedIn && (only == null || s.TenantId == only))
            .GroupBy(s => s.TenantId)
            .Select(g => new { TenantId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.TenantId, x => x.Count, ct);

        var users = await db.Users.AsNoTracking().IgnoreQueryFilters()
            .Where(u => !u.IsDeleted && u.IsActive && (only == null || u.TenantId == only))
            .GroupBy(u => u.TenantId)
            .Select(g => new { TenantId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.TenantId, x => x.Count, ct);

        // Onboarding and "ever used": counts and the newest date per clinic, per kind.
        var kinds = new Dictionary<string, List<Tally>>
        {
            ["Patients"] = await TallyAsync(db.Patients, only, ct),
            ["Visits"] = await TallyAsync(db.Visits, only, ct),
            ["Appointments"] = await TallyAsync(db.Appointments, only, ct),
            ["PharmacyBills"] = await TallyAsync(db.Sales, only, ct),
            ["DiagnosticBills"] = await TallyAsync(db.DiagnosticBills, only, ct),
            ["LabOrders"] = await TallyAsync(db.LabOrders, only, ct),
            ["ProcedureBills"] = await TallyAsync(db.ProcedureBills, only, ct),
            ["DentalCases"] = await TallyAsync(db.DentalCases, only, ct),
            ["Vaccinations"] = await TallyAsync(db.VaccinationRecords, only, ct),
            ["Admissions"] = await TallyAsync(db.Admissions, only, ct),
        };
        var paidVisits = await TallyAsync(db.Visits.Where(v => v.FeePaid), only, ct);
        // The starter doctor a new clinic is given has no creator and was never edited.
        var ownDoctor = (await db.Doctors.AsNoTracking().IgnoreQueryFilters()
            .Where(d => !d.IsDeleted && (d.CreatedByUserId != null || d.UpdatedAt != null) && (only == null || d.TenantId == only))
            .Select(d => d.TenantId).Distinct().ToListAsync(ct)).ToHashSet();

        int CountOf(string kind, Guid tenant) => kinds[kind].FirstOrDefault(t => t.TenantId == tenant)?.Count ?? 0;

        var rows = new List<ClinicHealthRow>();
        var steps = new Dictionary<Guid, List<OnboardingStep>>();
        foreach (var t in tenants)
        {
            var mine = activity.Where(a => a.TenantId == t.Id).ToList();
            int Sum(DateTime a, DateTime b) => mine.Where(x => x.BucketStart >= a && x.BucketStart < b).Sum(x => x.Count);

            var daysUsed = mine.Where(x => x.Count > 0).Select(x => x.BucketStart.Date).Distinct().Count();
            var tenantSteps = new List<OnboardingStep>
            {
                new(StepDoctor, ownDoctor.Contains(t.Id)),
                new(StepPatient, CountOf("Patients", t.Id) > 0),
                new(StepVisit, CountOf("Visits", t.Id) + CountOf("Appointments", t.Id) + CountOf("DentalCases", t.Id) + CountOf("Admissions", t.Id) > 0),
                new(StepBill, (paidVisits.FirstOrDefault(p => p.TenantId == t.Id)?.Count ?? 0) + CountOf("PharmacyBills", t.Id)
                              + CountOf("DiagnosticBills", t.Id) + CountOf("LabOrders", t.Id) + CountOf("ProcedureBills", t.Id) > 0),
                new(StepStaff, users.GetValueOrDefault(t.Id) >= 2),
                new(StepFiveDays, daysUsed >= 5),
            };
            steps[t.Id] = tenantSteps;

            var lastRecord = kinds.Values.Select(k => k.FirstOrDefault(x => x.TenantId == t.Id)?.LastAt).Max();
            var mineIssues = issues.Where(i => i.TenantId == t.Id).ToList();
            var facts = new HealthFacts(
                t.IsActive,
                LicenseRules.IsExpired(t.LicenseExpiresOn, now),
                AnyRecords: kinds.Values.Any(k => k.Any(x => x.TenantId == t.Id && x.Count > 0)),
                Last7: Sum(weekStart, to),
                Prev7: Sum(weekStart - TimeSpan.FromDays(7), weekStart),
                DaysActive7: mine.Where(x => x.BucketStart >= weekStart && x.Count > 0).Select(x => x.BucketStart.Date).Distinct().Count(),
                DaysSinceLastRecord: lastRecord is { } lr ? (now.Date - lr.Date).Days : null,
                NextStep: tenantSteps.FirstOrDefault(s => !s.Done)?.Name,
                Refusals7: mineIssues.Where(i => i.BucketStart >= weekStart && i.Kind == WatchIssueKind.Refused).Sum(i => i.Count),
                Failures7: mineIssues.Where(i => i.BucketStart >= weekStart && i.Kind == WatchIssueKind.Failed).Sum(i => i.Count));
            var (health, why) = Judge(facts);

            var bar = w.Span / TrendBars;
            var trend = Enumerable.Range(0, TrendBars).Select(i => Sum(from + bar * i, from + bar * (i + 1))).ToArray();
            var (licence, days) = LicenseRules.Describe(t.LicenseExpiresOn, now.Date);

            rows.Add(new ClinicHealthRow(
                t.Id, t.ClinicName, t.Slug, t.CreatedAt, t.IsActive, t.LicenseExpiresOn, licence, days,
                health, why,
                UsersSeen: usersSeen.GetValueOrDefault(t.Id), Users: users.GetValueOrDefault(t.Id),
                Records: Sum(from, to), RecordsBefore: Sum(from - w.Span, from), Trend: trend,
                Refusals: mineIssues.Where(i => i.BucketStart >= from && i.Kind == WatchIssueKind.Refused).Sum(i => i.Count),
                Failures: mineIssues.Where(i => i.BucketStart >= from && i.Kind == WatchIssueKind.Failed).Sum(i => i.Count),
                FailedSignIns: failedSignIns.GetValueOrDefault(t.Id),
                LastSeen: lastSeen.GetValueOrDefault(t.Id),
                OnboardingDone: tenantSteps.Count(s => s.Done), OnboardingTotal: tenantSteps.Count));
        }

        return (rows.OrderBy(r => r.Health).ThenBy(r => r.ClinicName).ToList(), steps);
    }
}
