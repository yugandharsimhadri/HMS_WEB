using System.Text.Json;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Tests;

/// <summary>A patient's lab results as every department reads them.</summary>
[Trait("Category", TestCategory.QA)]
public sealed class LabResultsServiceTests : IAsyncLifetime
{
    private readonly TestDb _db = new();
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly Guid _patient = Guid.NewGuid();
    private readonly Guid _other = Guid.NewGuid();
    private readonly Guid _report = Guid.NewGuid();
    private readonly Guid _second = Guid.NewGuid();
    private readonly Guid _first = Guid.NewGuid();

    public async Task InitializeAsync()
    {
        await _db.MigrateAsync();
        await using var db = _db.CreateContext(_tenant);
        db.Patients.Add(new Patient { Id = _patient, PatientNo = "L00001", Name = "Ravi Kumar", Phone = "9876500011", Age = 50 });
        db.Patients.Add(new Patient { Id = _other, PatientNo = "L00002", Name = "Someone Else", Phone = "9876500012", Age = 40 });
        // "Albumin" prints second though it sorts first by name.
        db.LabAnalytes.Add(new LabAnalyte { Id = _first, Name = "Urea", Category = "Biochemistry", Units = "mg/dL", Active = true });
        db.LabAnalytes.Add(new LabAnalyte { Id = _second, Name = "Albumin", Category = "Biochemistry", Units = "g/dL", Active = true });
        db.LabReports.Add(new LabReport { Id = _report, Name = "Renal profile", Category = "Biochemistry", Price = 400m, Active = true });
        db.LabReportAnalytes.Add(new LabReportAnalyte { ReportId = _report, AnalyteId = _first, SequenceOrder = 1 });
        db.LabReportAnalytes.Add(new LabReportAnalyte { ReportId = _report, AnalyteId = _second, SequenceOrder = 2 });

        var day = new DateTime(2026, 12, 1, 9, 0, 0);
        foreach (var status in Enum.GetValues<LabOrderStatus>())
            db.LabOrders.Add(Order(_patient, status.ToString(), day.AddDays((int)status), status));
        db.LabOrders.Add(Order(_other, "NotTheirs", day, LabOrderStatus.Verified));
        await db.SaveChangesAsync();
    }

    private LabOrder Order(Guid patient, string no, DateTime on, LabOrderStatus status)
    {
        var order = new LabOrder { OrderNo = no, OrderDate = on, PatientId = patient, PatientName = "x", PatientNo = "x", Status = status, ReferredBy = "Dr. Rao" };
        var line = new LabOrderReport { ReportId = _report, ReportName = "Renal profile", Notes = $"Summary of {no}" };
        line.Results.Add(new LabResult { AnalyteId = _second, AnalyteName = "Albumin", ResultValue = $"alb-{no}", Units = "g/dL", ReferenceRangeDisplay = "3.5-5" });
        line.Results.Add(new LabResult { AnalyteId = _first, AnalyteName = "Urea", ResultValue = $"urea-{no}", Units = "mg/dL", ReferenceRangeDisplay = "15-40", Flag = LabResultFlag.High });
        line.Results.Add(new LabResult { AnalyteName = "Blank", ResultValue = "" });
        order.Reports.Add(line);
        order.Reports.Add(new LabOrderReport
        {
            ReportName = "Haemolysed test", CancelledOn = on, CancelReason = "Haemolysed", Notes = "not to be shown",
            Results = [new LabResult { AnalyteName = "Potassium", ResultValue = "never-reported" }],
        });
        return order;
    }

    public Task DisposeAsync() { _db.Dispose(); return Task.CompletedTask; }

    private DentalRecordsService Dental()
    {
        var clock = new PackageClock(new DateTime(2026, 12, 10));
        var factory = _db.CreateFactory(_tenant);
        return new DentalRecordsService(factory, new DentistService(factory, clock), clock);
    }

    private LabResultsService Service(Guid? tenant = null) => new(_db.CreateFactory(tenant ?? _tenant));

    /// <summary>The dentist's own list reads the orders another way; it must not list them another way.</summary>
    [Fact]
    public async Task The_dentist_sees_the_values_in_the_order_the_report_prints_them()
    {
        var tests = (await Dental().GetLabTestsAsync(_patient)).Where(o => o.Status.IsReleased())
            .Select(o => o.Reports.Single(r => r.ReportName == "Renal profile")).ToList();
        Assert.NotEmpty(tests);
        Assert.All(tests, t => Assert.Equal(["Urea", "Albumin", "Blank"], t.Results.Select(v => v.AnalyteName)));
    }

    [Fact]
    public async Task Values_and_summaries_only_once_the_lab_has_verified()
    {
        var orders = await Service().GetForPatientAsync(_patient);
        Assert.Equal(Enum.GetValues<LabOrderStatus>().Length, orders.Count);

        foreach (var order in orders)
        {
            var out_ = order.Status is LabOrderStatus.Verified or LabOrderStatus.Completed;
            Assert.Equal(out_, order.Released);
            var test = order.Tests.Single(t => t.Name == "Renal profile");
            Assert.Equal(out_ ? 2 : 0, test.Results.Count);
            Assert.Equal(out_ ? $"Summary of {order.OrderNo}" : null, test.Summary);
        }

        // Nothing typed into an unverified order is anywhere in what is sent.
        var sent = JsonSerializer.Serialize(orders.Where(o => !o.Released));
        Assert.DoesNotContain("urea-", sent);
        Assert.DoesNotContain("alb-", sent);
        Assert.DoesNotContain("Summary of", sent);
    }

    [Fact]
    public async Task The_values_are_in_the_order_the_report_prints_them()
    {
        var verified = (await Service().GetForPatientAsync(_patient)).Single(o => o.Status == LabOrderStatus.Verified);
        var results = verified.Tests.Single(t => t.Name == "Renal profile").Results;
        Assert.Equal(["Urea", "Albumin"], results.Select(r => r.Analyte));
        Assert.Equal(new PatientLabValue("Urea", "urea-Verified", "mg/dL", "15-40", LabResultFlag.High), results[0]);
    }

    [Fact]
    public async Task A_test_the_lab_could_not_report_is_named_as_that_without_a_value()
    {
        var orders = await Service().GetForPatientAsync(_patient);
        Assert.All(orders, o =>
        {
            var test = o.Tests.Single(t => t.NotReported);
            Assert.Equal("Haemolysed test", test.Name);
            Assert.Empty(test.Results);
            Assert.Null(test.Summary);
        });
        Assert.DoesNotContain("never-reported", JsonSerializer.Serialize(orders));
    }

    [Fact]
    public async Task Newest_first_from_a_day_and_no_more_than_asked()
    {
        var all = await Service().GetForPatientAsync(_patient);
        Assert.Equal(all.OrderByDescending(o => o.OrderDate).Select(o => o.OrderNo), all.Select(o => o.OrderNo));
        Assert.Equal(2, (await Service().GetForPatientAsync(_patient, take: 2)).Count);
        Assert.Equal(2, (await Service().GetForPatientAsync(_patient, from: all[1].OrderDate)).Count);
        Assert.Single(await Service().GetForPatientAsync(_patient, take: 0));
    }

    [Fact]
    public async Task Another_clinic_gets_nothing_for_the_same_patient_id()
        => Assert.Empty(await Service(Guid.NewGuid()).GetForPatientAsync(_patient));

    [Fact]
    public async Task The_dentists_list_holds_back_the_same_things()
    {
        var orders = await Dental().GetLabTestsAsync(_patient);
        foreach (var o in orders.Where(o => !o.Status.IsReleased()))
            Assert.All(o.Reports, r => { Assert.Empty(r.Results); Assert.Null(r.Notes); });
        Assert.Contains(orders.Single(o => o.Status == LabOrderStatus.Verified).Reports, r => r.Results.Count > 0 && r.Notes is not null);
    }
}
