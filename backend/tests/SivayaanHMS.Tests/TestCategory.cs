namespace SivayaanHMS.Tests;

/// <summary>
/// Which suite a test class belongs to - every test class carries exactly one,
/// as <c>[Trait("Category", TestCategory.QA)]</c> (TestCategoryTests checks it).
/// Run one suite with <c>.\dev\Run-Tests.ps1 -Suite QA</c>; all of them, with the
/// browser and API suites, with <c>.\dev\Run-AllTests.ps1</c>. docs/architecture/TESTING.md.
/// </summary>
public static class TestCategory
{
    /// <summary>Developer tests: one piece of logic with no database - a calculation, a
    /// document's layout, a rule read off the code by reflection. Seconds.</summary>
    public const string Dev = "Dev";

    /// <summary>QA tests: one module's business rules - money, statuses, refusals - against a
    /// real PostgreSQL database of their own.</summary>
    public const string QA = "QA";

    /// <summary>Integration tests: where parts meet - two modules (a Diagnostics bill and the
    /// lab), controllers with services, the HTTP pipeline, migrations on real data, clinics
    /// kept apart, two people at once, a message gateway.</summary>
    public const string Integration = "Integration";

    /// <summary>Marks a class whose every test is a negative one: a request that must be
    /// refused. (Many tests in other classes are negative too; this flags the whole-class ones.)</summary>
    public const string Negative = "Negative";
}
