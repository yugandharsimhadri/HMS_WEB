using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SivayaanHMS.Api.Auth;
using SivayaanHMS.Api.Controllers;
using SivayaanHMS.Api.Enterprise;
using SivayaanHMS.Core;
using SivayaanHMS.Data;
using SivayaanHMS.Data.Enterprise;
using Xunit;

namespace SivayaanHMS.Tests;

/// <summary>
/// The Enterprise Admin watch: counts kept in memory and saved, records recounted per user,
/// and the console's two views - which judge each clinic's health and never carry a patient.
/// </summary>
[Trait("Category", TestCategory.Integration)]
public sealed class EnterpriseWatchTests : IAsyncLifetime
{
    private readonly TestDb _db = new();
    private readonly DateTime _now = DateTime.Today.AddHours(11).AddMinutes(20);
    private readonly Guid _clinic = Guid.NewGuid();
    private readonly Guid _other = Guid.NewGuid();
    private readonly Guid _doctor = Guid.NewGuid();
    private readonly Guid _desk = Guid.NewGuid();

    public async Task InitializeAsync()
    {
        await _db.MigrateAsync();
        await using var db = _db.CreateContext(Guid.Empty);
        db.Tenants.Add(new Tenant { Id = _clinic, Slug = "sunrise", ClinicName = "Sunrise Clinic", CreatedAt = _now.AddDays(-30) });
        db.Tenants.Add(new Tenant { Id = _other, Slug = "lotus", ClinicName = "Lotus Clinic", CreatedAt = _now.AddDays(-2) });
        await db.SaveChangesAsync();

        await using var clinic = _db.CreateContext(_clinic);
        clinic.Users.Add(new User { Id = _doctor, Username = "meera@sunrise", DisplayName = "Dr. Meera", Role = UserRole.Doctor, PasswordHash = "x", PasswordSalt = "x" });
        clinic.Users.Add(new User { Id = _desk, Username = "desk@sunrise", DisplayName = "", Role = UserRole.Reception, PasswordHash = "x", PasswordSalt = "x" });
        await clinic.SaveChangesAsync();
    }

    public Task DisposeAsync()
    {
        _db.Dispose();
        return Task.CompletedTask;
    }

    private EnterpriseWatch Watch() => new(_db.Options, NullLogger<EnterpriseWatch>.Instance);
    private EnterpriseRollup Rollup() => new(_db.Options);
    private EnterpriseHealthService Health() => new(_db.Options, new PackageClock(_now));

    /// <summary>Patients made by <paramref name="by"/> at <paramref name="at"/>; the save stamps "now",
    /// so the creator and the time are set afterwards, as the rows would have been saved then.</summary>
    private async Task MakePatients(Guid tenant, Guid? by, DateTime at, int count, bool deleted = false)
    {
        await using var db = _db.CreateContext(tenant);
        var ids = new List<Guid>();
        for (var i = 0; i < count; i++)
        {
            var p = new Patient { PatientNo = $"P{Guid.NewGuid():N}"[..10], Name = "Meera Iyer", Phone = "98765 43210" };
            db.Patients.Add(p);
            ids.Add(p.Id);
        }
        await db.SaveChangesAsync();
        await db.Patients.IgnoreQueryFilters().Where(p => ids.Contains(p.Id))
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.CreatedAt, at).SetProperty(p => p.CreatedByUserId, by).SetProperty(p => p.IsDeleted, deleted));
    }

    private static HealthFacts Facts(
        bool active = true, bool expired = false, bool any = true, int last7 = 20, int prev7 = 20, int days7 = 3,
        int? sinceLast = 0, string? next = null, int refusals = 0, int failures = 0)
        => new(active, expired, any, last7, prev7, days7, sinceLast, next, refusals, failures);

    [Fact]
    public void Health_is_judged_worst_first_and_says_why()
    {
        Assert.Equal((ClinicHealth.Off, "Switched off"), EnterpriseHealthService.Judge(Facts(active: false, expired: true)));
        Assert.Equal((ClinicHealth.AtRisk, "Licence expired"), EnterpriseHealthService.Judge(Facts(expired: true)));
        Assert.Equal((ClinicHealth.NotStarted, "Stuck at: doctor set up"),
            EnterpriseHealthService.Judge(Facts(any: false, next: EnterpriseHealthService.StepDoctor)));
        Assert.Equal((ClinicHealth.AtRisk, "No record in 3 days"), EnterpriseHealthService.Judge(Facts(sinceLast: 3, last7: 1)));
        Assert.Equal((ClinicHealth.Slipping, "Records down 45% on last week"), EnterpriseHealthService.Judge(Facts(last7: 33, prev7: 60)));
        // A small clinic's quiet week is not a fall: last week needs 10 records to compare against.
        Assert.Equal(ClinicHealth.Steady, EnterpriseHealthService.Judge(Facts(last7: 2, prev7: 9)).Health);
        Assert.Equal((ClinicHealth.Thriving, "40 records this week"), EnterpriseHealthService.Judge(Facts(last7: 40, prev7: 38, days7: 6)));
        Assert.Equal((ClinicHealth.Steady, "2 server errors this week"), EnterpriseHealthService.Judge(Facts(failures: 2, refusals: 5)));
        Assert.Equal((ClinicHealth.Steady, "5 refusals this week"), EnterpriseHealthService.Judge(Facts(refusals: 5)));
    }

    [Theory]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) Chrome/131.0", ClientDevice.Desktop)]
    [InlineData("Mozilla/5.0 (Linux; Android 14; Pixel 8) Chrome/131.0 Mobile Safari/537.36", ClientDevice.Phone)]
    [InlineData("Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) Mobile/15E148", ClientDevice.Phone)]
    [InlineData("Mozilla/5.0 (Linux; Android 14; SM-X710) Chrome/131.0 Safari/537.36", ClientDevice.Tablet)]
    [InlineData("Mozilla/5.0 (iPad; CPU OS 17_0 like Mac OS X)", ClientDevice.Tablet)]
    [InlineData(null, ClientDevice.Desktop)]
    public void The_kind_of_screen_comes_from_the_browser(string? userAgent, ClientDevice expected)
        => Assert.Equal(expected, EnterpriseWatch.DeviceOf(userAgent));

    [Fact]
    public async Task Counts_are_saved_and_a_later_save_adds_to_them()
    {
        var watch = Watch();
        watch.Saw(_clinic, _doctor, ClientDevice.Desktop, _now.AddMinutes(-4));
        watch.Saw(_clinic, _doctor, ClientDevice.Desktop, _now.AddMinutes(-3));
        watch.Issue(_clinic, _doctor, WatchIssueKind.Refused, "Pharmacy.Sell", _now.AddMinutes(-3));
        watch.SignIn(_clinic, _doctor, "meera@sunrise", SignInOutcome.SignedIn, ClientDevice.Desktop, _now.AddMinutes(-5));
        await watch.FlushAsync();

        watch.Saw(_clinic, _doctor, ClientDevice.Phone, _now.AddMinutes(-1));
        watch.Issue(_clinic, _doctor, WatchIssueKind.Refused, "Pharmacy.Sell", _now.AddMinutes(-1));
        await watch.FlushAsync();
        await watch.FlushAsync(); // nothing waiting: nothing happens

        await using var db = _db.CreateContext(Guid.Empty);
        var seen = await db.EnterprisePresence.SingleAsync();
        Assert.Equal((_clinic, _doctor, EnterpriseWatch.SlotOf(_now), 3), (seen.TenantId, seen.UserId, seen.BucketStart, seen.Requests));
        Assert.Equal(_now.AddMinutes(-1), seen.LastAt);
        Assert.Equal(ClientDevice.Phone, seen.Device);
        Assert.Equal(2, (await db.EnterpriseIssues.SingleAsync()).Count);
        var signIn = await db.EnterpriseSignIns.SingleAsync();
        Assert.Equal(("meera@sunrise", SignInOutcome.SignedIn), (signIn.Username, signIn.Outcome));
    }

    [Fact]
    public async Task A_name_that_matched_no_account_is_not_kept()
    {
        // People type their password into the name box by mistake; it must not be stored.
        var watch = Watch();
        watch.SignIn(_clinic, Guid.Empty, "MySecret123@sunrise", SignInOutcome.Refused, ClientDevice.Phone, _now);
        await watch.FlushAsync();

        await using var db = _db.CreateContext(Guid.Empty);
        var signIn = await db.EnterpriseSignIns.SingleAsync();
        Assert.Equal((Guid.Empty, "", SignInOutcome.Refused), (signIn.UserId, signIn.Username, signIn.Outcome));
    }

    [Fact]
    public async Task The_recount_counts_each_users_records_per_slot_and_is_safe_to_repeat()
    {
        var slot = EnterpriseWatch.SlotOf(_now);
        await MakePatients(_clinic, _doctor, slot.AddMinutes(1), 2);
        await MakePatients(_clinic, _doctor, slot.AddMinutes(-14), 1);
        await MakePatients(_clinic, _desk, slot.AddMinutes(-14), 3);
        await MakePatients(_clinic, null, slot.AddMinutes(-14), 1);
        await MakePatients(_clinic, _desk, slot.AddMinutes(-14), 4, deleted: true);
        await MakePatients(_other, null, slot.AddMinutes(2), 5);
        await MakePatients(_clinic, _desk, _now.AddDays(-40), 6); // past keeping

        await Rollup().RefreshAsync(_now);
        await Rollup().RefreshAsync(_now);

        await using var db = _db.CreateContext(Guid.Empty);
        var rows = await db.EnterpriseActivity.OrderBy(a => a.TenantId).ThenBy(a => a.BucketStart).ToListAsync();
        Assert.All(rows, r => Assert.Equal("Patients", r.Kind));
        int Count(Guid tenant, Guid user, DateTime at) => rows.Where(r => r.TenantId == tenant && r.UserId == user && r.BucketStart == at).Sum(r => r.Count);
        Assert.Equal(2, Count(_clinic, _doctor, slot));
        Assert.Equal(1, Count(_clinic, _doctor, slot.AddMinutes(-15)));
        Assert.Equal(3, Count(_clinic, _desk, slot.AddMinutes(-15)));
        Assert.Equal(1, Count(_clinic, Guid.Empty, slot.AddMinutes(-15)));
        Assert.Equal(5, Count(_other, Guid.Empty, slot));
        Assert.Equal(12, rows.Sum(r => r.Count));
    }

    [Fact]
    public async Task Old_counts_are_removed()
    {
        var watch = Watch();
        watch.Saw(_clinic, _doctor, ClientDevice.Desktop, _now.AddDays(-36));
        watch.Saw(_clinic, _doctor, ClientDevice.Desktop, _now);
        watch.SignIn(_clinic, _doctor, "meera@sunrise", SignInOutcome.SignedIn, ClientDevice.Desktop, _now.AddDays(-181));
        watch.SignIn(_clinic, _doctor, "meera@sunrise", SignInOutcome.SignedIn, ClientDevice.Desktop, _now.AddDays(-100));
        await watch.FlushAsync();

        await Rollup().PruneAsync(_now);

        await using var db = _db.CreateContext(Guid.Empty);
        Assert.Equal(EnterpriseWatch.SlotOf(_now), (await db.EnterprisePresence.SingleAsync()).BucketStart);
        Assert.Equal(_now.AddDays(-100), (await db.EnterpriseSignIns.SingleAsync()).At);
    }

    [Fact]
    public async Task The_board_judges_every_clinic_and_carries_no_patient()
    {
        await MakePatients(_clinic, _doctor, _now.AddHours(-2), 4);
        await Rollup().RefreshAsync(_now);
        var watch = Watch();
        watch.Saw(_clinic, _doctor, ClientDevice.Desktop, _now.AddHours(-2));
        watch.Saw(_clinic, _desk, ClientDevice.Phone, _now.AddMinutes(-10));
        watch.SignIn(_clinic, Guid.Empty, "", SignInOutcome.Refused, ClientDevice.Phone, _now.AddMinutes(-9));
        await watch.FlushAsync();

        var board = await Health().BoardAsync("24h");

        Assert.Equal("24h", board.Window);
        Assert.Equal(TimeSpan.FromHours(24), board.To - board.From);
        var sunrise = board.Clinics.Single(c => c.TenantId == _clinic);
        Assert.Equal((ClinicHealth.Steady, "4 records this week"), (sunrise.Health, sunrise.Why));
        Assert.Equal((4, 2, 2, 1), (sunrise.Records, sunrise.UsersSeen, sunrise.Users, sunrise.FailedSignIns));
        Assert.Equal(4, sunrise.Trend.Sum());
        Assert.Equal(_now.AddMinutes(-10), sunrise.LastSeen);
        var lotus = board.Clinics.Single(c => c.TenantId == _other);
        Assert.Equal(ClinicHealth.NotStarted, lotus.Health);
        // Worst first: the clinic that has not started comes before the steady one.
        Assert.True(board.Clinics.IndexOf(lotus) < board.Clinics.IndexOf(sunrise));
        Assert.Equal((1, 2, 1), (board.ClinicsWorking, board.PeopleSeen, board.NeedACall));

        var json = JsonSerializer.Serialize(board);
        Assert.DoesNotContain("Meera Iyer", json);
        Assert.DoesNotContain("98765", json);
    }

    [Fact]
    public async Task A_clinic_shows_each_users_timeline_onboarding_and_what_happened()
    {
        await MakePatients(_clinic, _doctor, _now.AddHours(-3), 2);
        await MakePatients(_clinic, _desk, _now.AddMinutes(-30), 1);
        await Rollup().RefreshAsync(_now);
        var watch = Watch();
        watch.Saw(_clinic, _doctor, ClientDevice.Desktop, _now.AddHours(-3));
        watch.Issue(_clinic, _desk, WatchIssueKind.Refused, "Visits.Book", _now.AddMinutes(-20));
        watch.Issue(_clinic, _desk, WatchIssueKind.Refused, "Visits.Book", _now.AddMinutes(-19));
        watch.SignIn(_clinic, _doctor, "meera@sunrise", SignInOutcome.SignedIn, ClientDevice.Desktop, _now.AddHours(-3));
        await watch.FlushAsync();

        var view = await Health().ClinicAsync(_clinic, "4h");

        Assert.Equal((16, 15), (view.Slices.Count, view.SliceMinutes));
        Assert.Equal(3, view.Slices.Sum(s => s.Records));
        Assert.Equal(new KindCount("Patients", 3), Assert.Single(view.ByKind));

        var meera = view.Users.Single(u => u.UserId == _doctor);
        Assert.Equal(("Dr. Meera", "Doctor", 2, 1, ClientDevice.Desktop), (meera.DisplayName, meera.Role, meera.Records, meera.SignIns, meera.Device));
        Assert.Equal(2, meera.Made.Sum());
        Assert.Equal(1, meera.Use.Sum());
        var desk = view.Users.Single(u => u.UserId == _desk);
        Assert.Equal((1, 2), (desk.Records, desk.Refusals));

        var issue = Assert.Single(view.Issues);
        Assert.Equal(("Visits.Book", WatchIssueKind.Refused, 2, "desk@sunrise"), (issue.Area, issue.Kind, issue.Count, issue.Who));

        Assert.Contains(view.Events, e => e.Who == "Dr. Meera" && e.What == "entered 2 patients");
        Assert.Contains(view.Events, e => e.Who == "desk@sunrise" && e.What == "refused in Visits.Book (2 times)" && e.Tone == "warn");
        Assert.Contains(view.Events, e => e.Who == "Dr. Meera" && e.What == "signed in · desktop");
        Assert.Equal(view.Events.OrderByDescending(e => e.At).ToList(), view.Events);

        var steps = view.Onboarding.ToDictionary(s => s.Name, s => s.Done);
        Assert.True(steps[EnterpriseHealthService.StepPatient]);
        Assert.True(steps[EnterpriseHealthService.StepStaff]);
        Assert.False(steps[EnterpriseHealthService.StepDoctor]);
        Assert.False(steps[EnterpriseHealthService.StepBill]);

        var json = JsonSerializer.Serialize(view);
        Assert.DoesNotContain("Meera Iyer", json);
        Assert.DoesNotContain("98765", json);
    }

    [Fact]
    public async Task An_unknown_window_or_clinic_is_refused_in_words()
    {
        var unknown = await Assert.ThrowsAsync<InvalidOperationException>(() => Health().BoardAsync("2h"));
        Assert.Equal("Choose a window of 4h, 24h, 7d or 30d.", unknown.Message);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Health().ClinicAsync(Guid.NewGuid(), "24h"));
    }

    [Fact]
    public void Only_platform_support_can_open_the_watch()
    {
        var authorize = Assert.Single(typeof(EnterpriseController).GetCustomAttributes(typeof(AuthorizeAttribute), true).Cast<AuthorizeAttribute>());
        Assert.Equal(TenantClaimTypes.PlatformAdminPolicy, authorize.Policy);
        Assert.Empty(typeof(EnterpriseController).GetCustomAttributes(typeof(FrontDeskAttribute), true));
    }

    [Fact]
    public async Task Requests_refusals_and_failures_are_counted_but_never_a_board_poll()
    {
        var watch = Watch();
        async Task Request(string controller, int status, bool throws = false, bool signedIn = true)
        {
            var http = new DefaultHttpContext();
            http.Request.Headers.UserAgent = "Mozilla/5.0 (iPhone; CPU iPhone OS 18_0) Mobile/15E148";
            if (signedIn)
                http.User = new ClaimsPrincipal(new ClaimsIdentity(
                    [new Claim(TenantClaimTypes.TenantId, _clinic.ToString()), new Claim(ClaimTypes.NameIdentifier, _desk.ToString())], "test"));
            http.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(
                new ControllerActionDescriptor { ControllerName = controller, ActionName = "Act" }), controller));
            var middleware = new EnterpriseWatchMiddleware(
                c => { c.Response.StatusCode = status; return throws ? throw new InvalidCastException() : Task.CompletedTask; },
                watch, new PackageClock(_now), NullLogger<EnterpriseWatchMiddleware>.Instance);
            try { await middleware.InvokeAsync(http); } catch (InvalidCastException) { }
        }

        await Request("Visits", 200);
        await Request("Visits", 400);
        await Request("Pharmacy", 200, throws: true);
        await Request("Display", 200);
        await Request("Visits", 200, signedIn: false);
        await watch.FlushAsync();

        await using var db = _db.CreateContext(Guid.Empty);
        var seen = await db.EnterprisePresence.SingleAsync();
        Assert.Equal((_desk, 3, ClientDevice.Phone), (seen.UserId, seen.Requests, seen.Device));
        var issues = (await db.EnterpriseIssues.OrderBy(i => i.Area).ToListAsync()).Select(i => $"{i.Area} {i.Kind} {i.Count}");
        Assert.Equal(["Pharmacy.Act Failed 1", "Visits.Act Refused 1"], issues);
    }
}
