using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Tests;

/// <summary>
/// The standard pathology catalogue: what a new clinic gets, what the
/// deploy/sql/lab-catalogue.sql script adds to a clinic that already has
/// lab masters of its own, and that the script on disk matches the catalogue.
/// </summary>
[Trait("Category", TestCategory.QA)]
public sealed class LabCatalogueTests : IAsyncLifetime
{
    private readonly TestDb _db = new();

    public Task InitializeAsync() => _db.MigrateAsync();

    public Task DisposeAsync()
    {
        _db.Dispose();
        return Task.CompletedTask;
    }

    private static int RangeCount => PathologyLabSeeder.Analytes.Sum(a => a.Ranges.Length);

    private async Task<(int Analytes, int Ranges, int Reports, int Links)> CountsAsync(Guid tenant)
    {
        await using var db = _db.CreateContext(tenant);
        return (await db.LabAnalytes.CountAsync(), await db.LabAnalyteReferenceRanges.CountAsync(),
                await db.LabReports.CountAsync(), await db.LabReportAnalytes.CountAsync());
    }

    private async Task<List<string>> ReportAnalytesAsync(Guid tenant, string report)
    {
        await using var db = _db.CreateContext(tenant);
        return await db.LabReportAnalytes
            .Where(x => x.Report.Name == report)
            .OrderBy(x => x.SequenceOrder)
            .Select(x => x.Analyte.Name)
            .ToListAsync();
    }

    [Fact]
    public void Every_report_names_analytes_that_are_in_the_catalogue_once()
    {
        var names = PathologyLabSeeder.Analytes.Select(a => a.Name).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        Assert.Equal(PathologyLabSeeder.Reports.Length, PathologyLabSeeder.Reports.Select(r => r.Name).Distinct().Count());

        foreach (var report in PathologyLabSeeder.Reports)
        {
            Assert.NotEmpty(report.Analytes);
            Assert.Equal(report.Analytes.Length, report.Analytes.Distinct().Count());
            Assert.All(report.Analytes, a => Assert.Contains(a, names));
        }

        // An analyte nobody can order is dead weight.
        var used = PathologyLabSeeder.Reports.SelectMany(r => r.Analytes).ToHashSet();
        Assert.All(names, n => Assert.Contains(n, used));
    }

    [Fact]
    public void Ranges_for_one_analyte_never_overlap_for_the_same_patient()
    {
        // The range lookup takes the first row that admits the patient, so two
        // rows admitting the same patient would make the printed range a coin toss.
        foreach (var analyte in PathologyLabSeeder.Analytes)
            foreach (Gender gender in Enum.GetValues<Gender>())
                for (var age = 0; age <= 100; age++)
                {
                    var matching = analyte.Ranges.Count(r =>
                        (r.Gender is null || r.Gender == gender) &&
                        (r.MinAge is null || age >= r.MinAge) &&
                        (r.MaxAge is null || age <= r.MaxAge));
                    Assert.True(matching <= 1, $"{analyte.Name}: {matching} ranges for a {age} y {gender}");
                }
    }

    [Fact]
    public async Task A_new_clinic_gets_the_whole_catalogue_once()
    {
        var tenant = Guid.NewGuid();
        await using (var db = _db.CreateContext(tenant))
        {
            await PathologyLabSeeder.SeedAsync(db);
            await PathologyLabSeeder.SeedAsync(db);
        }

        var counts = await CountsAsync(tenant);
        Assert.Equal(PathologyLabSeeder.Analytes.Length, counts.Analytes);
        Assert.Equal(RangeCount, counts.Ranges);
        Assert.Equal(PathologyLabSeeder.Reports.Length, counts.Reports);
        Assert.Equal(PathologyLabSeeder.Reports.Sum(r => r.Analytes.Length), counts.Links);

        Assert.Equal(PathologyLabSeeder.Reports[0].Analytes, await ReportAnalytesAsync(tenant, "Complete Blood Picture (CBC)"));

        await using var check = _db.CreateContext(tenant);
        var hb = await check.LabAnalytes.SingleAsync(a => a.Name == "Hemoglobin");
        var ranges = await check.LabAnalyteReferenceRanges.Where(r => r.AnalyteId == hb.Id).ToListAsync();
        Assert.Equal(3, ranges.Count);
        Assert.Contains(ranges, r => r.Gender == Gender.Female && r.MinAgeYears == 13 && r.LowValue == 12.0m && r.HighValue == 15.0m);
    }

    [Fact]
    public async Task The_script_adds_to_existing_clinics_without_changing_what_they_have()
    {
        var existing = Guid.NewGuid();
        var fresh = Guid.NewGuid();
        Guid hemoglobin, platelets;

        await using (var db = _db.CreateContext(existing))
        {
            db.Tenants.Add(new Tenant { Id = existing, Slug = "sunrise", ClinicName = "Sunrise Clinic" });
            db.Tenants.Add(new Tenant { Id = fresh, Slug = "lotus", ClinicName = "Lotus Clinic" });

            // What a clinic seeded by the old starter list, then edited, looks like.
            var hb = new LabAnalyte { Name = "Hemoglobin", Category = "Hematology", Units = "g/dL" };
            var plt = new LabAnalyte { Name = "Platelet Count", Category = "Hematology", Units = "/cumm" };
            var esr = new LabAnalyte { Name = "ESR", Category = "Hematology", Units = "mm/hr", IsDeleted = true };
            db.LabAnalytes.AddRange(hb, plt, esr);
            db.LabAnalyteReferenceRanges.Add(new LabAnalyteReferenceRange { AnalyteId = hb.Id, Label = "Ours", LowValue = 11.5m, HighValue = 16.5m });
            var cbc = new LabReport { Name = "Complete Blood Picture (CBC)", Category = "Hematology", Price = 350m };
            db.LabReports.Add(cbc);
            db.LabReportAnalytes.Add(new LabReportAnalyte { ReportId = cbc.Id, AnalyteId = plt.Id, SequenceOrder = 0 });
            db.LabReportAnalytes.Add(new LabReportAnalyte { ReportId = cbc.Id, AnalyteId = hb.Id, SequenceOrder = 1 });
            await db.SaveChangesAsync();
            (hemoglobin, platelets) = (hb.Id, plt.Id);

            await db.Database.ExecuteSqlRawAsync(PathologyLabSeeder.BuildScript());
        }

        // The clinic's own rows are as they were.
        await using (var db = _db.CreateContext(existing))
        {
            Assert.Equal(350m, (await db.LabReports.SingleAsync(r => r.Name == "Complete Blood Picture (CBC)")).Price);
            var hbRanges = await db.LabAnalyteReferenceRanges.Where(r => r.AnalyteId == hemoglobin).ToListAsync();
            Assert.Equal("Ours", Assert.Single(hbRanges).Label);
            Assert.Equal(1, await db.LabAnalytes.CountAsync(a => a.Name == "Hemoglobin"));

            // A deleted analyte stays deleted and is not put back on a report.
            Assert.False(await db.LabAnalytes.AnyAsync(a => a.Name == "ESR"));
            Assert.Empty(await ReportAnalytesAsync(existing, "ESR"));
        }

        // The report keeps its own order, with the missing analytes after it.
        var cbcAnalytes = await ReportAnalytesAsync(existing, "Complete Blood Picture (CBC)");
        Assert.Equal(["Platelet Count", "Hemoglobin"], cbcAnalytes.Take(2));
        Assert.Equal(PathologyLabSeeder.Reports[0].Analytes.Order(), cbcAnalytes.Order());

        // A clinic with nothing gets everything.
        var freshCounts = await CountsAsync(fresh);
        Assert.Equal(PathologyLabSeeder.Analytes.Length, freshCounts.Analytes);
        Assert.Equal(RangeCount, freshCounts.Ranges);
        Assert.Equal(PathologyLabSeeder.Reports.Length, freshCounts.Reports);

        // Running it again adds nothing.
        var before = (await CountsAsync(existing), await CountsAsync(fresh));
        await using (var db = _db.CreateContext(existing))
            await db.Database.ExecuteSqlRawAsync(PathologyLabSeeder.BuildScript());
        Assert.Equal(before, (await CountsAsync(existing), await CountsAsync(fresh)));
        Assert.NotEqual(Guid.Empty, platelets);
    }

    [Fact]
    public async Task One_sided_ranges_print_and_flag()
    {
        var tenant = Guid.NewGuid();
        var patient = Guid.NewGuid();
        await using (var db = _db.CreateContext(tenant))
        {
            await PathologyLabSeeder.SeedAsync(db);
            db.Patients.Add(new Patient { Id = patient, PatientNo = "P00001", Name = "Ravi Kumar", Phone = "9876543210", Age = 45, Gender = Gender.Male });
            await db.SaveChangesAsync();
        }

        var lab = new PathologyLabService(_db.CreateFactory(tenant), new PackageClock(DateTime.Today.AddHours(9)));
        Guid reportId, cholesterol, hdl, hb;
        await using (var db = _db.CreateContext(tenant))
        {
            reportId = (await db.LabReports.SingleAsync(r => r.Name == "Lipid Profile")).Id;
            cholesterol = (await db.LabAnalytes.SingleAsync(a => a.Name == "Total Cholesterol")).Id;
            hdl = (await db.LabAnalytes.SingleAsync(a => a.Name == "HDL Cholesterol")).Id;
            hb = (await db.LabAnalytes.SingleAsync(a => a.Name == "Hemoglobin")).Id;
        }

        var order = await lab.SaveOrderAsync(
            new LabOrder { PatientId = patient, PatientName = "Ravi Kumar", PatientNo = "P00001", OrderDate = DateTime.Today },
            [new LabOrderLine { ReportId = reportId, ReportName = "Lipid Profile", Price = 600m }]);
        var orderReport = order.Reports.Single().Id;

        var tc = await lab.SaveResultAsync(orderReport, cholesterol, "Total Cholesterol", "mg/dL", "250", LabResultType.Numeric, "lab");
        Assert.Equal("< 200", tc.ReferenceRangeDisplay);
        Assert.Equal(LabResultFlag.High, tc.Flag);

        var low = await lab.SaveResultAsync(orderReport, hdl, "HDL Cholesterol", "mg/dL", "35", LabResultType.Numeric, "lab");
        Assert.Equal("> 40", low.ReferenceRangeDisplay);
        Assert.Equal(LabResultFlag.Low, low.Flag);

        // Two-sided ranges print without the column's trailing zeros.
        var hbResult = await lab.SaveResultAsync(orderReport, hb, "Hemoglobin", "g/dL", "14.2", LabResultType.Numeric, "lab");
        Assert.Equal("13 - 17", hbResult.ReferenceRangeDisplay);
        Assert.Equal(LabResultFlag.Normal, hbResult.Flag);
    }

    [Fact]
    public void The_script_in_deploy_matches_the_catalogue()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "deploy", "sql"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var path = Path.Combine(dir.FullName, "deploy", "sql", "lab-catalogue.sql");

        var expected = PathologyLabSeeder.BuildScript();
        if (Environment.GetEnvironmentVariable("SIVAYAANHMS_WRITE_LAB_SQL") == "1")
            File.WriteAllText(path, expected, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        Assert.True(File.Exists(path), "deploy/sql/lab-catalogue.sql is missing - set SIVAYAANHMS_WRITE_LAB_SQL=1 and run this test.");
        Assert.Equal(expected, File.ReadAllText(path).Replace("\r\n", "\n"));
    }
}
