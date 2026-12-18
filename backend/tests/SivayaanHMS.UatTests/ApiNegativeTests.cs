using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Xunit.Abstractions;

namespace SivayaanHMS.UatTests;

/// <summary>
/// The running API refusing what it must refuse, over HTTP with no browser: every endpoint
/// closed to a caller who has not signed in, to the wrong kind of login and to a forged token;
/// no endpoint answering a missing, empty or broken request with a server error; one clinic
/// never reaching another's records. The endpoint list is the API's own OpenAPI document, so a
/// new endpoint is swept the day it is added (<see cref="ApiSweep"/>).
/// </summary>
[Collection(UatCollection.Name)]
[Trait("Category", TestCategory.Integration)]
[Trait("Kind", TestCategory.Negative)]
public sealed class ApiNegativeTests(UatFixture fixture, ITestOutputHelper output)
{
    /// <summary>
    /// The only operations open without signing in. Adding one to the API fails
    /// <see cref="Every_endpoint_refuses_a_caller_who_has_not_signed_in"/> until it is added here
    /// on purpose: an anonymous route is the platform's front door.
    /// </summary>
    private static readonly HashSet<string> Open =
    [
        "GET /health", "GET /health/ready", "GET /api/auth/options",
        "POST /api/auth/login", "POST /api/auth/forgot-password", "POST /api/auth/resend-reset-code",
        "POST /api/auth/verify-reset-code", "POST /api/auth/reset-password",
        "POST /api/tenants/register",
        "GET /api/display/board/public",
    ];

    /// <summary>
    /// Every endpoint a Reception login may call - FrontDeskTests.Open, the declared list, copied
    /// here so the running API is held to it: a change to the front desk changes both, on purpose.
    /// </summary>
    private static readonly string[] FrontDesk =
    [
        "GET api/app/festive",
        "GET api/app/start",
        "GET api/appointments",
        "GET api/auth/options",
        "GET api/diagnostics/bills/by-patient/{patientId:guid}",
        "GET api/display/board",
        "GET api/doctors",
        "GET api/patients",
        "GET api/patients/lookup",
        "GET api/patients/{id:guid}",
        "GET api/patients/{id:guid}/history",
        "GET api/patients/{id:guid}/record",
        "GET api/pharmacy/sales/by-patient/{patientId:guid}",
        "GET api/print/appointment/{appointmentId:guid}",
        "GET api/print/bill/{saleId:guid}",
        "GET api/print/diagnostic-bill/{billId:guid}",
        "GET api/print/prescription/{visitId:guid}",
        "GET api/print/receipt/{visitId:guid}",
        "GET api/settings/clinic",
        "GET api/settings/document-theme",
        "GET api/settings/general",
        "GET api/settings/pharmacy",
        "GET api/visits",
        "GET api/visits/by-patient/{patientId:guid}",
        "GET api/visits/day",
        "GET api/visits/fee-cover",
        "GET api/visits/{id:guid}",
        "GET api/whatsapp/status",
        "POST api/appointments",
        "POST api/appointments/{id:guid}/cancel",
        "POST api/appointments/{id:guid}/check-in",
        "POST api/appointments/{id:guid}/reschedule",
        "POST api/appointments/{id:guid}/welcome",
        "POST api/auth/change-password",
        "POST api/auth/forgot-password",
        "POST api/auth/login",
        "POST api/auth/resend-reset-code",
        "POST api/auth/reset-password",
        "POST api/auth/verify-reset-code",
        "POST api/patients",
        "POST api/patients/{id:guid}/remove",
        "POST api/visits",
        "POST api/visits/{id:guid}/collect-fee",
        "POST api/visits/{id:guid}/status",
        "POST api/whatsapp/documents",
    ];

    /// <summary>"GET api/patients/{id:guid}" and "GET /api/patients/{id}" as one key.</summary>
    private static string Plain(string key) => System.Text.RegularExpressions.Regex.Replace(key.Replace(" /", " "), @"\{(\w+):[^}]*\}", "{$1}");

    private Task<ApiSweep> Sweep() => ApiSweep.SharedAsync(fixture.Options);

    [Fact]
    public async Task Every_endpoint_refuses_a_caller_who_has_not_signed_in()
    {
        var sweep = await Sweep();
        var wrong = new List<string>();
        foreach (var op in sweep.Operations)
        {
            var status = await sweep.SendAsync(op, token: null);
            if (Open.Contains(op.Key))
            {
                if (status >= 500) wrong.Add($"{op.Key} -> {status} (open, but a server error)");
            }
            else if (status != 401)
            {
                wrong.Add($"{op.Key} -> {status}, not 401");
            }
        }

        Report(sweep, wrong, "without signing in");
        Assert.True(wrong.Count == 0, Lines("Open to a caller who has not signed in:", wrong));
        Assert.All(Open, key => Assert.Contains(sweep.Operations, op => op.Key == key));
    }

    [Fact]
    public async Task No_endpoint_answers_an_empty_or_broken_request_with_a_server_error()
    {
        var sweep = await Sweep();
        var wrong = new List<string>();

        // Settings, users and the repair last: an empty save there may switch the sweep clinic's
        // modules off, which would turn the rest of the sweep into "switched off" answers.
        var order = sweep.Operations
            .OrderBy(op => op.Template.StartsWith("/api/settings", StringComparison.Ordinal)
                           || op.Template.StartsWith("/api/users", StringComparison.Ordinal)
                           || op.Template.Contains("repair", StringComparison.Ordinal) ? 1 : 0)
            .ToList();

        foreach (var op in order)
        {
            // An id no clinic has, and an empty body: a stale screen, a request made by hand.
            var empty = await sweep.SendAsync(op, sweep.AdminToken);
            if (empty >= 500) wrong.Add($"{op.Key} with an unknown id and an empty body -> {empty}");

            if (op.TakesBody)
            {
                var broken = await sweep.SendAsync(op, sweep.AdminToken, body: "{\"oops\": ");
                if (broken >= 500) wrong.Add($"{op.Key} with broken JSON -> {broken}");

                var wrongTypes = await sweep.SendAsync(op, sweep.AdminToken, body: "[1, \"two\", null]");
                if (wrongTypes >= 500) wrong.Add($"{op.Key} with an array for a body -> {wrongTypes}");
            }

            if (op.Template.Contains('{'))
            {
                var notAnId = await sweep.SendAsync(op, sweep.AdminToken, pathValue: "not-an-id");
                if (notAnId >= 500) wrong.Add($"{op.Key} with 'not-an-id' in the path -> {notAnId}");
            }
        }

        Report(sweep, wrong, "as a clinic admin, with empty, broken and unknown input");
        Assert.True(wrong.Count == 0, Lines("Server errors where a refusal in words was due:", wrong));
    }

    [Fact]
    public async Task Platform_support_endpoints_refuse_a_clinic_admin()
    {
        var sweep = await Sweep();
        var platform = sweep.Operations.Where(op => op.Template.StartsWith("/api/platform/", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(platform);

        var wrong = new List<string>();
        foreach (var op in platform)
        {
            var status = await sweep.SendAsync(op, sweep.AdminToken);
            if (status != 403) wrong.Add($"{op.Key} -> {status}, not 403");
        }
        Assert.True(wrong.Count == 0, Lines("Platform support's endpoints let a clinic admin in:", wrong));
    }

    [Fact]
    public async Task Clinic_endpoints_refuse_platform_support()
    {
        var sweep = await Sweep();
        var wrong = new List<string>();
        foreach (var op in sweep.Operations.Where(op => !Open.Contains(op.Key)
                     && !op.Template.StartsWith("/api/platform/", StringComparison.Ordinal)
                     && !op.Template.StartsWith("/api/auth/", StringComparison.Ordinal)))
        {
            var status = await sweep.SendAsync(op, sweep.SupportToken);
            if (status is >= 200 and < 300 or >= 500) wrong.Add($"{op.Key} -> {status}");
        }

        Report(sweep, wrong, "as platform support on clinic endpoints");
        Assert.True(wrong.Count == 0, Lines("Clinic endpoints that answered platform support:", wrong));
    }

    [Fact]
    public async Task Reception_gets_the_front_desk_and_nothing_else()
    {
        var sweep = await Sweep();
        var declared = FrontDesk.Select(Plain).ToHashSet();
        var beyond = new List<string>();
        var shut = new List<string>();
        foreach (var op in sweep.Operations.Where(op => !Open.Contains(op.Key)))
        {
            var status = await sweep.SendAsync(op, sweep.ReceptionToken);
            var allowed = declared.Contains(Plain(op.Key));
            if (status >= 500) beyond.Add($"{op.Key} -> {status} (server error)");
            else if (status == 403 && allowed) shut.Add($"{op.Key} -> 403");
            else if (status != 403 && !allowed) beyond.Add($"{op.Key} -> {status}");
        }

        Assert.True(beyond.Count == 0, Lines("Reception reached beyond the front desk:", beyond));
        Assert.True(shut.Count == 0, Lines("Front-desk endpoints shut to Reception:", shut));
        // Every declared endpoint is a real one - the list cannot name what does not exist.
        Assert.All(declared, key => Assert.Contains(sweep.Operations, op => Plain(op.Key) == key));
    }

    [Fact]
    public async Task One_clinic_cannot_reach_another_clinics_patient()
    {
        var sweep = await Sweep();

        // The seeded clinic's own patient, found by its own admin.
        using var find = ApiSweep.Request(HttpMethod.Get, $"{sweep.Api}/api/patients?term={Uri.EscapeDataString(Automation.DemoData.PatientOneName)}", sweep.SeededAdminToken);
        var found = await (await sweep.Http.SendAsync(find)).Content.ReadFromJsonAsync<JsonArray>();
        var id = (string?)found?.FirstOrDefault()?["id"];
        Assert.False(string.IsNullOrEmpty(id), "The seeded clinic could not find its own patient.");

        // The sweep clinic's admin, asking for that patient every way the API offers.
        var wrong = new List<string>();
        foreach (var op in sweep.Operations.Where(op => op.Method == "GET" && op.Template.StartsWith("/api/patients/{id}", StringComparison.Ordinal)))
        {
            using var request = ApiSweep.Request(HttpMethod.Get, sweep.Api + op.Template.Replace("{id}", id), sweep.AdminToken);
            using var response = await sweep.Http.SendAsync(request);
            var text = await response.Content.ReadAsStringAsync();
            if (response.IsSuccessStatusCode && text.Contains(Automation.DemoData.PatientOneName, StringComparison.OrdinalIgnoreCase))
                wrong.Add($"{op.Key} -> {(int)response.StatusCode} with the patient's name");
            else if ((int)response.StatusCode >= 500)
                wrong.Add($"{op.Key} -> {(int)response.StatusCode}");
        }

        using var search = ApiSweep.Request(HttpMethod.Get, $"{sweep.Api}/api/patients?term={Uri.EscapeDataString(Automation.DemoData.PatientOneName)}", sweep.AdminToken);
        var theirs = await (await sweep.Http.SendAsync(search)).Content.ReadFromJsonAsync<JsonArray>();
        if (theirs is { Count: > 0 }) wrong.Add("GET /api/patients?term=... found the other clinic's patient");

        using var remove = ApiSweep.Request(HttpMethod.Post, $"{sweep.Api}/api/patients/{id}/remove", sweep.AdminToken,
            new StringContent("{\"reason\":\"negative test\"}", Encoding.UTF8, "application/json"));
        // This endpoint answers a refusal as its text ("Patient not found."), which the screen shows.
        using var removed = await sweep.Http.SendAsync(remove);
        var removedText = await removed.Content.ReadAsStringAsync();
        if ((int)removed.StatusCode >= 500 || (removed.IsSuccessStatusCode && !removedText.Contains("not found", StringComparison.OrdinalIgnoreCase)))
            wrong.Add($"POST /api/patients/{{id}}/remove -> {(int)removed.StatusCode} {removedText}");

        Assert.True(wrong.Count == 0, Lines("Another clinic's patient was reached:", wrong));

        // And still there for its own clinic.
        using var again = ApiSweep.Request(HttpMethod.Get, $"{sweep.Api}/api/patients/{id}", sweep.SeededAdminToken);
        Assert.True((await sweep.Http.SendAsync(again)).IsSuccessStatusCode);
    }

    [Fact]
    public async Task A_forged_or_altered_token_is_refused()
    {
        var sweep = await Sweep();
        var parts = sweep.AdminToken.Split('.');
        Assert.Equal(3, parts.Length);

        static string Flip(string s, int at) => s[..at] + (s[at] == 'A' ? 'B' : 'A') + s[(at + 1)..];
        var forged = new Dictionary<string, string>
        {
            ["a changed signature"] = $"{parts[0]}.{parts[1]}.{Flip(parts[2], parts[2].Length / 2)}",
            ["a changed payload"] = $"{parts[0]}.{Flip(parts[1], parts[1].Length / 2)}.{parts[2]}",
            ["no signature"] = $"{parts[0]}.{parts[1]}.",
            ["alg none"] = $"{Base64Url("{\"alg\":\"none\",\"typ\":\"JWT\"}")}.{parts[1]}.",
            ["rubbish"] = "not-a-token",
        };

        foreach (var (what, token) in forged)
        {
            using var request = ApiSweep.Request(HttpMethod.Get, $"{sweep.Api}/api/patients?term=a", token);
            var status = (int)(await sweep.Http.SendAsync(request)).StatusCode;
            Assert.True(status == 401, $"A token with {what} got {status}, not 401.");
        }
    }

    [Fact]
    public async Task Signing_in_wrongly_is_refused_without_saying_which_part_was_wrong()
    {
        var sweep = await Sweep();
        async Task<(int Status, string Text)> Login(object body)
        {
            var response = await sweep.Http.PostAsJsonAsync($"{sweep.Api}/api/auth/login", body);
            return ((int)response.StatusCode, await response.Content.ReadAsStringAsync());
        }

        var wrongPassword = await Login(new { username = Automation.DemoData.AdminUsername, password = "not-the-password" });
        var noSuchUser = await Login(new { username = "nobody@" + Automation.DemoData.ClinicCode, password = "not-the-password" });
        var noSuchClinic = await Login(new { username = "admin@no-such-clinic-anywhere", password = "not-the-password" });
        var support = await Login(new { username = "EnterpriseAdmin", password = "not-the-password" });

        foreach (var (status, _) in new[] { wrongPassword, noSuchUser, noSuchClinic, support })
            Assert.Equal(401, status);
        // A wrong password and an unknown name read the same: the answer does not confirm an account.
        Assert.Equal(wrongPassword.Text, noSuchUser.Text);

        Assert.InRange((await Login(new { })).Status, 400, 401);
        Assert.InRange((await Login(new { username = "", password = "" })).Status, 400, 401);
    }

    [Fact]
    public async Task The_health_board_refuses_a_window_or_clinic_it_does_not_know()
    {
        var sweep = await Sweep();
        async Task<(int Status, string Text)> Get(string path)
        {
            using var request = ApiSweep.Request(HttpMethod.Get, sweep.Api + path, sweep.SupportToken);
            using var response = await sweep.Http.SendAsync(request);
            return ((int)response.StatusCode, await response.Content.ReadAsStringAsync());
        }

        Assert.Equal(200, (await Get("/api/platform/health?window=24h")).Status);
        var window = await Get("/api/platform/health?window=99y");
        Assert.Equal(400, window.Status);
        Assert.Contains("Choose a window", window.Text);
        var clinic = await Get($"/api/platform/clinics/{Guid.NewGuid()}/watch?window=24h");
        Assert.Equal(400, clinic.Status);
        Assert.Contains("not registered", clinic.Text);
    }

    private void Report(ApiSweep sweep, List<string> wrong, string how)
        => output.WriteLine($"{sweep.Operations.Count} operations called {how}: {wrong.Count} wrong.");

    private static string Lines(string title, List<string> items) => title + "\n  " + string.Join("\n  ", items);

    private static string Base64Url(string text)
        => Convert.ToBase64String(Encoding.UTF8.GetBytes(text)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
