namespace SivayaanHMS.UatTests;

/// <summary>
/// Which suite a test class belongs to - every test class carries exactly one,
/// as <c>[Trait("Category", TestCategory.UAT)]</c>.
/// Run one suite with <c>.\dev\Run-Tests.ps1 -Suite QA</c>; all of them, with the
/// browser and API suites, with <c>.\dev\Run-AllTests.ps1</c>. docs/architecture/TESTING.md.
/// </summary>
public static class TestCategory
{
    /// <summary>Integration tests: where parts meet - two modules (a Diagnostics bill and the
    /// lab), controllers with services, the HTTP pipeline, migrations on real data, clinics
    /// kept apart, two people at once, a message gateway. Here: the running API called over
    /// HTTP, with no browser.</summary>
    public const string Integration = "Integration";

    /// <summary>UAT: a clinic user's journey in a real browser against the real API, front end
    /// and a seeded throwaway database - signed in through the login form.</summary>
    public const string UAT = "UAT";

    /// <summary>Marks a class whose every test is a negative one: a request that must be
    /// refused. (Many tests in other classes are negative too; this flags the whole-class ones.)</summary>
    public const string Negative = "Negative";
}
