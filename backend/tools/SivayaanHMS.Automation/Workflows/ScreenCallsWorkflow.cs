using System.Collections.Concurrent;
using Microsoft.Playwright;

namespace SivayaanHMS.Automation.Workflows;

/// <summary>
/// Counts what each screen asks the API for, with every module on: opened the first time, with a
/// patient chosen, and opened again. The numbers are printed, and one over its limit fails - so a
/// call added to a screen by accident is noticed the day it is added
/// (docs/architecture/MODULAR_API_PLAN.md, section 5).
///
/// The development server mounts every component twice (React's StrictMode), which asks for each
/// address twice; a built site does not. So a call counts once for every two requests of the same
/// address, and an odd one out still counts.
/// </summary>
public sealed class ScreenCallsWorkflow() : Workflow(
    key: "ScreenCalls",
    displayName: "How Much Each Screen Asks For",
    module: "Performance",
    businessPurpose: "Keep every screen quick on a slow line: at most two calls to open one, one to choose a patient, and no list read twice.")
{
    private sealed record Screen(string Path, int Open, int Again, bool ChoosesPatient = false);

    private static readonly Screen[] Screens =
    [
        new("/dashboard", 1, 1),
        new("/", 1, 1),
        new("/patients", 1, 1),
        new("/appointments", 1, 1),
        new("/reminders", 2, 1),
        new("/diagnostics", 2, 1, ChoosesPatient: true),
        new("/pediatrics", 2, 0, ChoosesPatient: true),
        new("/gynecology", 0, 0, ChoosesPatient: true),
        new("/dentist", 1, 0, ChoosesPatient: true),
        new("/lab", 2, 1, ChoosesPatient: true),
        new("/ip", 1, 1),
        new("/pharmacy", 2, 2),
        new("/medicines", 2, 2),
        new("/inventory", 2, 2),
        new("/reports", 2, 2),
        new("/masters", 1, 1),
        new("/settings", 1, 1),
    ];

    private static readonly string[] Modules =
    [
        "opdEnabled", "pharmacyEnabled", "diagnosticsEnabled", "appointmentsEnabled", "pediatricsEnabled",
        "gynecologyEnabled", "dentistEnabled", "pathologyLabEnabled", "inpatientEnabled",
    ];

    public override async Task RunAsync(WorkflowContext c)
    {
        var asked = new ConcurrentQueue<string>();
        var api = c.Options.ApiBaseUrl.TrimEnd('/');
        void Note(object? _, IRequest r)
        {
            if (r.Url.StartsWith(api + "/api/", StringComparison.OrdinalIgnoreCase) && r.Method != "OPTIONS")
                asked.Enqueue($"{r.Method} {r.Url[api.Length..]}");
        }

        // Left as they were found: another scenario turns Dentist on and checks it was off.
        var before = await SettingsAsync(c, null);
        var tooMany = new List<string>();
        try
        {
            await SettingsAsync(c, Modules);
            c.Page.Request += Note;

            await c.StepAsync("Signing in asks for what every screen starts from once, and the queue.", async () =>
            {
                await c.Page.GotoAsync("/");
                await c.ExpectHeadingAsync("OPD Queue");
                await QuietAsync(c, asked);
            });
            Check("signing in", 2);

            foreach (var screen in Screens)
            {
                await OpenAsync(screen);
                Check($"{screen.Path} opened", screen.Open);
            }

            foreach (var screen in Screens)
            {
                await OpenAsync(screen);
                Check($"{screen.Path} opened again", screen.Again);
            }

            // A consultation has no menu entry: it is opened from a token on the queue.
            var visit = await c.Page.EvaluateAsync<string>("""
                async (api) => (await (await fetch(api + '/api/visits',
                    { headers: { Authorization: 'Bearer ' + localStorage.getItem('sivayaanhms.token') } })).json())[0].id
                """, api);
            foreach (var (what, limit) in new[] { ("consultation opened", 2), ("consultation opened again", 1) })
            {
                await OpenAsync(Screens.Single(s => s.Path == "/"));
                asked.Clear();
                await c.Page.EvaluateAsync("(to) => { history.pushState({}, '', to); dispatchEvent(new PopStateEvent('popstate')); }", $"/consultation/{visit}");
                await c.ExpectVisibleAsync("Vitals");
                await QuietAsync(c, asked);
                Check(what, limit);
            }

            foreach (var screen in Screens.Where(s => s.ChoosesPatient))
            {
                await OpenAsync(screen);
                asked.Clear();
                await ChoosePatientAsync(c);
                await QuietAsync(c, asked);
                // Looking for somebody is one call for each pause in the typing: not counted here.
                Check($"{screen.Path} patient chosen", 1, except: "/api/patients/lookup");

                // Let go of, so the next screen does not open with them.
                await c.Button("Change patient").ClickAsync();
            }
        }
        finally
        {
            c.Page.Request -= Note;
            await c.Page.EvaluateAsync(SaveSettings, new { api, body = before });
        }

        if (tooMany.Count > 0)
            throw new InvalidOperationException("Over the limit:" + Environment.NewLine + string.Join(Environment.NewLine, tooMany));

        async Task OpenAsync(Screen screen)
        {
            asked.Clear();
            await c.Page.Locator($"nav a[href='{screen.Path}']").First.ClickAsync();
            await QuietAsync(c, asked);
        }

        void Check(string what, int limit, string? except = null)
        {
            var calls = asked.Where(u => except is null || !u.Contains(except, StringComparison.Ordinal))
                .GroupBy(u => u).Select(g => (Url: g.Key, Times: (g.Count() + 1) / 2)).ToList();
            var count = calls.Sum(x => x.Times);
            var line = $"{what}: {count} (limit {limit}) {string.Join(", ", calls.Select(x => x.Times > 1 ? $"{x.Url} x{x.Times}" : x.Url))}";
            c.StepAsync(line, () => Task.CompletedTask);
            if (count > limit) tooMany.Add(line);
            asked.Clear();
        }
    }

    private static async Task ChoosePatientAsync(WorkflowContext c)
    {
        await WorkflowContext.Visible(c.Page.GetByPlaceholder("Name or phone number")).FillAsync(DemoData.PatientOnePhone);
        // The whole number chooses its one patient; shared by two, it is a list.
        var row = c.Page.Locator(".pick-list [role=option]").First;
        var chosen = c.Page.WaitForURLAsync("**/*patient=*", new() { WaitUntil = WaitUntilState.Commit, Timeout = 10_000 });
        for (var i = 0; i < 20 && !chosen.IsCompleted; i++)
        {
            if (await row.IsVisibleAsync()) await row.ClickAsync(new() { Timeout = 2_000 });
            await c.BeatAsync(250);
        }
        await chosen;
    }

    /// <summary>Waits until the screen has stopped asking: 900 ms with no new call, longer than any
    /// screen's own pause before it searches.</summary>
    private static async Task QuietAsync(WorkflowContext c, ConcurrentQueue<string> asked)
    {
        var seen = -1;
        while (seen != asked.Count)
        {
            seen = asked.Count;
            await c.BeatAsync(900);
        }
    }

    private const string SaveSettings = """
        async ({ api, body }) => {
            const headers = { 'Content-Type': 'application/json', Authorization: 'Bearer ' + localStorage.getItem('sivayaanhms.token') };
            const r = await fetch(api + '/api/settings/general', { method: 'POST', headers, body });
            if (!r.ok) throw new Error('settings were not saved: ' + r.status);
        }
        """;

    /// <summary>The clinic's settings as they are, after turning <paramref name="on"/> on if any are given.</summary>
    private static async Task<string> SettingsAsync(WorkflowContext c, string[]? on)
    {
        var api = c.Options.ApiBaseUrl.TrimEnd('/');
        var now = await c.Page.EvaluateAsync<string>("""
            async (api) => (await fetch(api + '/api/settings/general',
                { headers: { Authorization: 'Bearer ' + localStorage.getItem('sivayaanhms.token') } })).text()
            """, api);
        if (on is null) return now;

        var node = System.Text.Json.Nodes.JsonNode.Parse(now)!;
        foreach (var module in on) node[module] = true;
        await c.Page.EvaluateAsync(SaveSettings, new { api, body = node.ToJsonString() });
        return now;
    }
}
