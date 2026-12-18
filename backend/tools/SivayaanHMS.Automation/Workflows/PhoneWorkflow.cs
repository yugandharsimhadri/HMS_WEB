using Microsoft.Playwright;

namespace SivayaanHMS.Automation.Workflows;

/// <summary>
/// The phone version: on a phone the front desk gets its own screens, and a computer never sees
/// any of it. The suite's browser is a desktop one, so the phone version is asked for the way
/// a developer would ("sivayaanhms:view" = "phone", what mobile/phone.ts honours) at a phone's
/// size; everything is put back afterwards, so the workflows after this one see the desktop.
/// </summary>
public sealed class PhoneWorkflow() : Workflow(
    key: "Phone",
    displayName: "The Phone Version",
    module: "Navigation",
    businessPurpose: "Give a phone the front desk's screens in a phone's shape - queue, patients, appointments - and a clear card for every screen kept for a computer, without changing a single desktop screen.")
{
    private const string ViewKey = "sivayaanhms:view";

    public override async Task RunAsync(WorkflowContext c)
    {
        var desktopSize = c.Page.ViewportSize;

        await c.StepAsync(
            "A computer gets the desktop shell as always: no phone tab bar, no phone button.",
            async () =>
            {
                await c.Page.GotoAsync("/");
                await c.ExpectHeadingAsync("OPD Queue");
                await WorkflowContext.Expect(c.Page.GetByRole(AriaRole.Navigation, new() { Name = "Screens" })).ToHaveCountAsync(0);
                await WorkflowContext.Expect(c.Page.GetByRole(AriaRole.Button, new() { Name = "Phone view" })).ToHaveCountAsync(0);
            });

        try
        {
            await c.StepAsync(
                "At a phone's size the phone version opens on the queue, with the front desk's tabs along the bottom.",
                async () =>
                {
                    await c.Page.EvaluateAsync($"() => localStorage.setItem('{ViewKey}', 'phone')");
                    await c.Page.SetViewportSizeAsync(390, 844);
                    await c.Page.GotoAsync("/");
                    await c.ExpectHeadingAsync("OPD queue");
                    var tabs = c.Page.GetByRole(AriaRole.Navigation, new() { Name = "Screens" });
                    await WorkflowContext.Expect(tabs.GetByRole(AriaRole.Link, new() { Name = "Queue" })).ToBeVisibleAsync();
                    await WorkflowContext.Expect(tabs.GetByRole(AriaRole.Link, new() { Name = "Patients" })).ToBeVisibleAsync();
                    await WorkflowContext.Expect(c.Button("+ Book visit")).ToBeVisibleAsync();
                });

            await c.StepAsync(
                "The Patients tab is the register as a list, searched as you type.",
                async () =>
                {
                    await c.Page.GetByRole(AriaRole.Navigation, new() { Name = "Screens" })
                        .GetByRole(AriaRole.Link, new() { Name = "Patients" }).ClickAsync();
                    await c.ExpectHeadingAsync("Patients");
                    await WorkflowContext.Expect(c.Page.GetByRole(AriaRole.Searchbox, new() { Name = "Find a patient" })).ToBeVisibleAsync();
                });

            await c.StepAsync(
                "A screen kept for a computer says so, and offers the desktop view, instead of a squeezed layout.",
                async () =>
                {
                    await c.Page.GotoAsync("/settings");
                    await c.ExpectHeadingAsync("Built for a computer");
                    await WorkflowContext.Expect(c.Button("Open desktop view")).ToBeVisibleAsync();
                });
        }
        finally
        {
            await c.Page.EvaluateAsync($"() => localStorage.removeItem('{ViewKey}')");
            if (desktopSize is not null) await c.Page.SetViewportSizeAsync(desktopSize.Width, desktopSize.Height);
        }

        await c.StepAsync(
            "Back at a computer's size, the desktop shell is exactly as it was.",
            async () =>
            {
                await c.Page.GotoAsync("/");
                await c.ExpectHeadingAsync("OPD Queue");
                await WorkflowContext.Expect(c.Page.GetByRole(AriaRole.Navigation, new() { Name = "Screens" })).ToHaveCountAsync(0);
            });
    }
}
