using Xunit.Abstractions;

namespace SivayaanHMS.UatTests;

/// <summary>
/// Platform support's Health tab in a real browser: the board, the "Need a call" filter, another
/// window, one clinic opened - and no patient anywhere on it.
/// </summary>
[Trait("Category", TestCategory.UAT)]
public sealed class PlatformHealthUatTests(UatFixture fixture, ITestOutputHelper output) : UatTestBase(fixture, output)
{
    [Fact]
    public Task Support_sees_how_the_clinic_is_doing_without_a_patient() => RunWorkflowAsync("PlatformHealth");
}
