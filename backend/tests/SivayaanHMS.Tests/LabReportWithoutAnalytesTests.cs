using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Tests;

/// <summary>
/// A clinic billed seven tests and the results screen showed three: the other four
/// were lab reports with no analytes. These keep such a report from being made,
/// fill the ones clinics already have, and keep entered results on the screen.
/// </summary>
[Trait("Category", TestCategory.QA)]
public sealed class LabReportWithoutAnalytesTests : IAsyncLifetime
{
    private readonly TestDb _db = new();
    private readonly Guid _clinic = Guid.NewGuid();

    public Task InitializeAsync() => _db.MigrateAsync();

    public Task DisposeAsync()
    {
        _db.Dispose();
        return Task.CompletedTask;
    }

    private PathologyLabService Lab(Guid? clinic = null) =>
        new(_db.CreateFactory(clinic ?? _clinic), new PackageClock(DateTime.Today.AddHours(9)));

    private async Task<List<string>> AnalytesOfAsync(string report, Guid? clinic = null)
    {
        await using var db = _db.CreateContext(clinic ?? _clinic);
        return await db.LabReportAnalytes.Where(x => x.Report.Name == report)
            .OrderBy(x => x.SequenceOrder).Select(x => x.Analyte.Name).ToListAsync();
    }

    [Fact]
    public void Other_names_are_unique_and_use_catalogue_analytes()
    {
        var analytes = PathologyLabSeeder.Analytes.Select(a => a.Name).ToHashSet();
        Assert.All(PathologyLabSeeder.OtherNames, o =>
        {
            Assert.NotEmpty(o.Analytes);
            Assert.All(o.Analytes, a => Assert.Contains(a, analytes));
        });

        // Twice, ignoring case, would put the same analytes on the report twice.
        var names = PathologyLabSeeder.OtherNames.Select(o => o.Name.ToLowerInvariant()).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        Assert.Empty(names.Intersect(PathologyLabSeeder.Reports.Select(r => r.Name.ToLowerInvariant())));
    }

    [Fact]
    public async Task An_empty_report_under_any_standard_Diagnostics_name_gets_its_analytes()
    {
        string[] seenAtAClinic =
            ["Thyroid Profile T3", "Thyroid Profile T4", "Thyroid Profile TSH", "  hba1c  ", "Dengue IgM & IgG"];
        var names = DiagnosticTestSeeder.Defaults.Select(d => d.Name).Concat(seenAtAClinic).ToList();

        await using (var db = _db.CreateContext(_clinic))
        {
            db.Tenants.Add(new Tenant { Id = _clinic, Slug = "sunrise", ClinicName = "Sunrise Clinic" });
            db.LabReports.AddRange(names.Select(n => new LabReport { Name = n, Category = "Others", Price = 100 }));
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlRawAsync(PathologyLabSeeder.BuildScript());
        }

        Assert.Empty(await Lab().GetReportsWithoutAnalytesAsync());
        Assert.Equal(["T4"], await AnalytesOfAsync("Thyroid Profile T4"));
        Assert.Equal(["Fasting Blood Glucose"], await AnalytesOfAsync("Fasting Blood Glucose"));
        Assert.Equal(["Typhoid IgM", "Typhoid IgG"], await AnalytesOfAsync("Typhi Dot"));
        Assert.Equal(["HbA1c", "Estimated Average Glucose"], await AnalytesOfAsync("HbA1c"));
        Assert.Equal(3, (await AnalytesOfAsync("Urine Culture")).Count);

        // Running it again adds nothing.
        await using var again = _db.CreateContext(_clinic);
        var links = await again.LabReportAnalytes.CountAsync();
        await again.Database.ExecuteSqlRawAsync(PathologyLabSeeder.BuildScript());
        Assert.Equal(links, await again.LabReportAnalytes.CountAsync());
    }

    [Fact]
    public async Task A_report_the_clinic_set_up_itself_is_left_as_it_is()
    {
        var other = Guid.NewGuid();
        await using (var db = _db.CreateContext(_clinic))
        {
            await PathologyLabSeeder.SeedAsync(db);
            var tsh = await db.LabAnalytes.SingleAsync(a => a.Name == "TSH");
            var own = new LabReport { Name = "Thyroid Profile T3", Category = "Thyroid", Price = 250 };
            db.LabReports.Add(own);
            db.LabReportAnalytes.Add(new LabReportAnalyte { ReportId = own.Id, AnalyteId = tsh.Id });
            db.LabReports.Add(new LabReport { Name = "Our Special Test", Category = "Others", Price = 10 });
            await db.SaveChangesAsync();
        }
        await using (var db = _db.CreateContext(other))
        {
            db.LabReports.Add(new LabReport { Name = "Thyroid Profile T4", Category = "Thyroid", Price = 250 });
            await db.SaveChangesAsync();
        }

        await using (var db = _db.CreateContext(_clinic)) await PathologyLabSeeder.SeedAsync(db);

        Assert.Equal(["TSH"], await AnalytesOfAsync("Thyroid Profile T3"));
        // Nothing is guessed for a name we do not know; Masters points it out instead.
        Assert.Single(await Lab().GetReportsWithoutAnalytesAsync());
        // Seeding one clinic does not reach into another.
        Assert.Empty(await AnalytesOfAsync("Thyroid Profile T4", other));
    }

    [Fact]
    public async Task An_active_report_cannot_be_saved_without_analytes()
    {
        var lab = Lab();
        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => lab.SaveReportAsync(new LabReport { Name = "HbA1c", Category = "Biochemistry", Price = 500 }, []));
        Assert.Contains("Add at least one analyte to HbA1c", error.Message);

        // An inactive one cannot be ordered, so it may wait for its analytes.
        var saved = await lab.SaveReportAsync(
            new LabReport { Name = "HbA1c", Category = "Biochemistry", Price = 500, Active = false }, []);
        saved.Active = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => lab.SaveReportAsync(saved, []));
        Assert.Empty(await lab.GetReportsWithoutAnalytesAsync());
    }

    [Fact]
    public async Task A_result_stays_on_the_screen_after_its_analyte_leaves_the_report()
    {
        var patient = Guid.NewGuid();
        LabReport report;
        LabAnalyte t3, t4;
        await using (var db = _db.CreateContext(_clinic))
        {
            await PathologyLabSeeder.SeedAsync(db);
            db.Patients.Add(new Patient { Id = patient, PatientNo = "P00001", Name = "Ravi Kumar", Phone = "9876543210", Age = 45, Gender = Gender.Male });
            await db.SaveChangesAsync();
            report = await db.LabReports.AsNoTracking().SingleAsync(r => r.Name == "Thyroid Profile (T3 T4 TSH)");
            t3 = await db.LabAnalytes.AsNoTracking().SingleAsync(a => a.Name == "T3");
            t4 = await db.LabAnalytes.AsNoTracking().SingleAsync(a => a.Name == "T4");
        }

        var lab = Lab();
        var order = await lab.SaveOrderAsync(
            new LabOrder { PatientId = patient, PatientName = "Ravi Kumar", PatientNo = "P00001", OrderDate = DateTime.Today },
            [new LabOrderLine { ReportId = report.Id, ReportName = report.Name, Price = 500m }]);
        var line = order.Reports.Single().Id;
        await lab.SaveResultAsync(line, t4.Id, "T4", "µg/dL", "9.1", LabResultType.Numeric, "lab");

        await lab.SaveReportAsync(report, [t3.Id]);

        var rows = await lab.GetResultRowsAsync(order.Id);
        Assert.Equal(["T3", "T4"], rows.Select(r => r.AnalyteName));
        Assert.Equal("9.1", rows[1].Value);
        Assert.Equal(LabResultType.Numeric, rows[1].ResultType);

        // And it can still be corrected from there.
        var saved = await lab.SaveReportResultsAsync(line,
            [new PathologyLabService.LabResultEntry(t4.Id, "T4", "µg/dL", "8.2", LabResultType.Numeric)], "lab");
        Assert.Equal(1, saved.Saved);
    }
}
