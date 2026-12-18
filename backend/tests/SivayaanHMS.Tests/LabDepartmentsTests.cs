using System.Text.RegularExpressions;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Tests;

/// <summary>
/// The department a test is reported from, and the mapping that fills it in
/// for a clinic that has never set one.
/// </summary>
[Trait("Category", TestCategory.Dev)]
public sealed class LabDepartmentsTests
{
    [Fact]
    public void A_test_that_names_its_department_keeps_it()
    {
        // Always an override. A lab that runs thyroid in Biochemistry says so
        // once, on the test, and is not argued with afterwards.
        Assert.Equal("Biochemistry", LabDepartments.Resolve("Biochemistry", "Thyroid"));
        Assert.Equal("Andrology", LabDepartments.Resolve("  Andrology  ", "Semen"));
    }

    [Fact]
    public void A_test_with_no_department_takes_the_one_its_category_implies()
    {
        Assert.Equal("Hematology", LabDepartments.Resolve(null, "Hematology"));
        Assert.Equal("Hematology", LabDepartments.Resolve("", "Coagulation"));
        Assert.Equal("Clinical Pathology", LabDepartments.Resolve("   ", "Urine"));
        Assert.Equal("Biochemistry", LabDepartments.Resolve(null, "Cardiac"));
    }

    [Fact]
    public void An_immunoassay_is_reported_from_immunology()
    {
        // Not invented here: the diagnostic centre whose format this product
        // reproduces runs thyroid and B12 under Immunology, and its reports
        // say so. Biochemistry would have been the easy guess and wrong.
        Assert.Equal("Immunology", LabDepartments.ForCategory("Thyroid"));
        Assert.Equal("Immunology", LabDepartments.ForCategory("Vitamins"));
        Assert.Equal("Immunology", LabDepartments.ForCategory("Tumour Markers"));
        Assert.Equal("Immunology", LabDepartments.ForCategory("Tumor Markers"));
    }

    [Fact]
    public void A_category_nobody_mapped_prints_itself_rather_than_something_invented()
    {
        // Better "DEPARTMENT OF ALLERGY" than a generic heading claiming the
        // sample came from somewhere it did not.
        Assert.Null(LabDepartments.ForCategory("Allergy"));
        Assert.Equal("Allergy", LabDepartments.Resolve(null, "Allergy"));
    }

    [Fact]
    public void A_test_with_neither_resolves_to_nothing()
    {
        Assert.Null(LabDepartments.Resolve(null, null));
        Assert.Null(LabDepartments.Resolve("", "  "));
    }

    [Fact]
    public void The_mapping_ignores_case_and_surrounding_space()
    {
        Assert.Equal("Serology", LabDepartments.ForCategory("  SEROLOGY "));
        Assert.Equal("Hematology", LabDepartments.ForCategory("haematology"));
    }

    [Fact]
    public void Every_department_the_mapping_produces_is_one_the_master_offers()
    {
        // Otherwise a seeded test would hold a department the dropdown cannot
        // show, and editing it would silently look like a typo.
        var produced = new[]
        {
            "Hematology", "Biochemistry", "Immunology", "Hormones", "Serology",
            "Clinical Pathology", "Microbiology", "Histopathology", "Cytology"
        };

        Assert.All(produced, d => Assert.Contains(d, LabDepartments.Suggested));
    }

    [Fact]
    public void Every_seeded_test_gets_a_department()
    {
        // The seeder writes the mapping's answer rather than eighty-nine more
        // literals, so a category it cannot map would quietly seed a null.
        var unmapped = PathologyLabSeeder.Reports
            .Where(r => LabDepartments.ForCategory(r.Category) is null)
            .Select(r => $"{r.Name} ({r.Category})")
            .ToList();

        Assert.True(unmapped.Count == 0,
            "every seeded report's category should map to a department; unmapped: " + string.Join(", ", unmapped));
    }

    [Fact]
    public void The_migration_backfill_agrees_with_the_mapping()
    {
        // The migration spells the mapping out in SQL, because a migration has
        // to keep working when the C# changes. That duplication is only safe
        // while the two say the same thing, so this reads the migration back
        // and checks every pair in it.
        var sql = MigrationSource();
        var pairs = Regex.Matches(sql, @"WHEN\s+'([^']+)'\s+THEN\s+'([^']+)'")
            .Select(m => (Category: m.Groups[1].Value, Department: m.Groups[2].Value))
            .ToList();

        Assert.True(pairs.Count >= 20, $"expected the backfill's CASE arms, found {pairs.Count}");

        foreach (var (category, department) in pairs)
            Assert.Equal(department, LabDepartments.ForCategory(category));

        // And nothing the mapping knows is missing from the backfill, or those
        // rows would upgrade to a null the clinic has to fill in by hand.
        var inSql = pairs.Select(p => p.Category).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var category in new[]
                 {
                     "hematology", "haematology", "coagulation", "biochemistry", "electrolytes", "cardiac",
                     "diabetes", "thyroid", "vitamins", "tumour markers", "tumor markers", "immunology",
                     "hormones", "serology", "urine", "stool", "semen", "clinical pathology",
                     "microbiology", "culture", "histopathology", "biopsy", "cytology"
                 })
            Assert.True(inSql.Contains(category), $"the backfill does not cover the category '{category}'");
    }

    /// <summary>The LabReportDepartment migration's source, found from the test binary.</summary>
    private static string MigrationSource()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "SivayaanHMS.Data")))
            dir = dir.Parent;

        Assert.NotNull(dir);

        var file = Directory.GetFiles(Path.Combine(dir!.FullName, "src", "SivayaanHMS.Data", "Migrations"),
                                      "*LabReportDepartment.cs").SingleOrDefault();

        Assert.True(file is not null, "the LabReportDepartment migration should be findable from the test run");
        return File.ReadAllText(file!);
    }
}
