using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace SivayaanHMS.Automation.Workflows;

/// <summary>
/// Platform support's Health tab (docs/architecture/ENTERPRISE_ADMIN.md): signs out of the clinic,
/// signs in as support with the run's own password, finds the test clinic on the board, filters
/// to the clinics to phone, changes the window, opens the clinic - and checks that no patient's
/// name or phone reaches the screen at any point.
/// </summary>
public sealed class PlatformHealthWorkflow() : Workflow(
    key: "PlatformHealth",
    displayName: "Platform support: how every clinic is doing",
    module: "Enterprise Admin",
    businessPurpose: "Let support see which clinics are struggling and why, user by user, without ever seeing a patient.")
{
    private static readonly Regex Verdict = new("At risk|Slipping|Not started|Steady|Thriving|Switched off");

    public override async Task RunAsync(WorkflowContext c)
    {
        if (string.IsNullOrEmpty(c.Options.PlatformPassword))
            throw new InvalidOperationException("No platform support password for this run (SIVAYAANHMS_UAT_PLATFORM_PASSWORD).");

        await c.StepAsync(
            "The clinic admin signs out; support signs in on the same form, with the support account.",
            async () =>
            {
                await c.Button("Sign out").ClickAsync();
                await WorkflowContext.Expect(c.Page).ToHaveURLAsync(new Regex(@"/login"));
                await c.Page.GetByPlaceholder("you@your-clinic").FillAsync("EnterpriseAdmin");
                await c.Page.GetByLabel("Password", new() { Exact = true }).FillAsync(c.Options.PlatformPassword);
                await c.Button("Sign in").ClickAsync();
                await c.ExpectVisibleAsync("Platform support");
            });

        var row = c.Page.Locator("tr", new() { HasText = DemoData.ClinicName });

        await c.StepAsync(
            "The console opens on Health: the test clinic is on the board with a verdict and the reason for it.",
            async () =>
            {
                await WorkflowContext.Expect(c.Button("Health", exact: true)).ToHaveClassAsync(new Regex(@"\bactive\b"));
                await WorkflowContext.Expect(row).ToBeVisibleAsync(new() { Timeout = 30_000 });
                await WorkflowContext.Expect(row.Locator(".badge")).ToHaveTextAsync(Verdict);
                await WorkflowContext.Expect(row).ToContainTextAsync("set up");
            });

        await c.StepAsync(
            "\"Need a call\" narrows the board to the clinics to phone, and a second click shows them all again.",
            async () =>
            {
                var needACall = c.Page.Locator("button.kpi", new() { HasText = "Need a call" });
                await needACall.ClickAsync();
                await WorkflowContext.Expect(needACall).ToContainTextAsync("showing only these");
                await needACall.ClickAsync();
                await WorkflowContext.Expect(needACall).ToContainTextAsync("at risk, slipping or not started");
                await WorkflowContext.Expect(row).ToBeVisibleAsync();
            });

        await c.StepAsync(
            "Another window - the last 7 days - reloads the board without an error.",
            async () =>
            {
                await c.Button("7 days", exact: true).ClickAsync();
                await WorkflowContext.Expect(c.Button("7 days", exact: true)).ToHaveClassAsync(new Regex(@"\bactive\b"));
                await WorkflowContext.Expect(row).ToBeVisibleAsync();
                await WorkflowContext.Expect(c.Page.Locator(".auth-error")).ToHaveCountAsync(0);
            });

        await c.StepAsync(
            "Opening the clinic shows its records, its setting-up checklist, its people - the admin among them - and where anyone was stopped.",
            async () =>
            {
                await row.GetByRole(AriaRole.Button, new() { Name = "Open" }).ClickAsync();
                await c.ExpectVisibleAsync("Records entered");
                await WorkflowContext.Expect(c.Page.GetByText(new Regex(@"Setting up · \d of 6"))).ToBeVisibleAsync();
                await WorkflowContext.Expect(c.Page.GetByRole(AriaRole.Heading, new() { Name = "People", Exact = true })).ToBeVisibleAsync();
                await WorkflowContext.Expect(c.Page.Locator("tr", new() { HasText = DemoData.AdminUsername })).ToBeVisibleAsync();
                await c.ExpectVisibleAsync("Where people were stopped");
                await c.ExpectVisibleAsync("What happened");
            });

        await c.StepAsync(
            "Not one patient's name or phone number is anywhere on the page.",
            async () =>
            {
                var text = await c.Page.Locator("body").InnerTextAsync();
                foreach (var forbidden in new[] { DemoData.PatientOneName, DemoData.PatientTwoName, DemoData.PatientOnePhone, DemoData.PatientTwoPhone })
                    if (text.Contains(forbidden, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException($"The clinic's watch shows patient data: '{forbidden}'.");
            });

        await c.StepAsync(
            "Back to all clinics returns to the board.",
            async () =>
            {
                await c.Button("← All clinics").ClickAsync();
                await WorkflowContext.Expect(row).ToBeVisibleAsync();
            });
    }
}
