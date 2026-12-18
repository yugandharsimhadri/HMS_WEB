using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using SivayaanHMS.Api.Auth;
using SivayaanHMS.Api.Controllers;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Tests;

/// <summary>The patient's past, as the consultation screen shows it.</summary>
[Trait("Category", TestCategory.QA)]
public sealed class ClinicalHistoryTests : IAsyncLifetime
{
    private readonly TestDb _db = new();
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly PackageClock _clock = new(new DateTime(2026, 12, 4, 10, 0, 0));
    private readonly Guid _patient = Guid.NewGuid();
    private readonly Guid _doctor = Guid.NewGuid();
    private readonly Guid _today = Guid.NewGuid();
    private readonly Guid _november = Guid.NewGuid();
    private readonly Guid _october = Guid.NewGuid();
    private readonly Guid _cancelled = Guid.NewGuid();

    public async Task InitializeAsync()
    {
        await _db.MigrateAsync();
        await using var db = _db.CreateContext(_tenant);
        db.Patients.Add(new Patient { Id = _patient, PatientNo = "H00001", Name = "Lakshmi Devi", Phone = "9160494929", Age = 36, Gender = Gender.Female, Allergies = "Penicillin", BloodGroup = "B+" });
        db.Doctors.Add(new Doctor { Id = _doctor, Name = "Dr Priya Nair", ConsultationFee = 300m });

        Visit V(Guid id, string no, DateTime on, VisitStatus status = VisitStatus.Completed) =>
            new() { Id = id, VisitNo = no, TokenNo = 1, PatientId = _patient, DoctorId = _doctor, ScheduledOn = on, Status = status };

        db.Visits.Add(V(_today, "V00004", new DateTime(2026, 12, 4, 9, 30, 0), VisitStatus.InConsultation));
        var nov = V(_november, "V00003", new DateTime(2026, 11, 10, 11, 0, 0));
        nov.Complaint = "Fever"; nov.Diagnosis = "Viral fever"; nov.BloodPressure = "118/76"; nov.WeightKg = 61.5m;
        nov.Prescription.Add(new PrescriptionItem { MedicineName = "Paracetamol 650", Frequency = "1-0-1", Days = 3, Quantity = 6 });
        nov.DiagnosticRequests.Add(new VisitDiagnosticRequest { TestName = "CBC" });
        db.Visits.Add(nov);
        db.Visits.Add(V(_october, "V00002", new DateTime(2026, 10, 1, 10, 0, 0)));
        db.Visits.Add(V(_cancelled, "V00001", new DateTime(2026, 9, 1, 10, 0, 0), VisitStatus.Cancelled));

        // A lab order for the November visit, and a walk-in one.
        db.LabOrders.Add(Order("LO0001", _november, new DateTime(2026, 11, 10, 12, 0, 0), "Complete blood count", ("Haemoglobin", "10.2", LabResultFlag.Low)));
        db.LabOrders.Add(Order("LO0002", null, new DateTime(2026, 11, 20, 9, 0, 0), "Thyroid profile", ("TSH", "2.1", LabResultFlag.Normal)));
        // Ordered but no result yet: named as on its way, with no values.
        db.LabOrders.Add(Order("LO0003", null, new DateTime(2026, 12, 1, 9, 0, 0), "Lipid profile", ("Cholesterol", "", LabResultFlag.Normal), LabOrderStatus.Ordered));
        // Typed in but not verified: the value may yet be corrected, so it is not shown either.
        db.LabOrders.Add(Order("LO0004", _november, new DateTime(2026, 11, 11, 9, 0, 0), "Creatinine", ("Creatinine", "9.9", LabResultFlag.High), LabOrderStatus.ResultEntered));
        await db.SaveChangesAsync();
    }

    private LabOrder Order(string no, Guid? visitId, DateTime on, string report, (string Analyte, string Value, LabResultFlag Flag) result,
        LabOrderStatus status = LabOrderStatus.Verified)
    {
        var order = new LabOrder { OrderNo = no, OrderDate = on, PatientId = _patient, PatientName = "Lakshmi Devi", PatientNo = "H00001", VisitId = visitId, Status = status };
        var r = new LabOrderReport { ReportName = report };
        r.Results.Add(new LabResult { AnalyteName = result.Analyte, ResultValue = result.Value, Units = "g/dL", ReferenceRangeDisplay = "12-15", Flag = result.Flag });
        order.Reports.Add(r);
        return order;
    }

    public Task DisposeAsync()
    {
        _db.Dispose();
        return Task.CompletedTask;
    }

    private ClinicalHistoryService Service()
    {
        var factory = _db.CreateFactory(_tenant);
        var settings = new SettingsService(factory);
        return new ClinicalHistoryService(factory, new GynecologyService(factory, _clock), settings);
    }

    [Fact]
    public async Task Earlier_visits_newest_first_without_this_one_or_cancelled_ones()
    {
        var h = (await Service().ForVisitAsync(_today))!;

        Assert.Equal("Penicillin", h.Allergies);
        Assert.Equal("B+", h.BloodGroup);
        Assert.Equal(["V00003", "V00002"], h.Visits.Select(v => v.VisitNo));

        var nov = h.Visits[0];
        Assert.Equal("Viral fever", nov.Diagnosis);
        Assert.Equal("118/76", nov.BloodPressure);
        Assert.Equal("Dr Priya Nair", nov.DoctorName);
        Assert.Equal("Paracetamol 650", Assert.Single(nov.Prescription).MedicineName);
        Assert.Equal(["CBC"], nov.TestsRequested);
    }

    [Fact]
    public async Task Lab_results_sit_with_their_visit_and_the_rest_are_listed_apart()
    {
        var h = (await Service().ForVisitAsync(_today))!;

        var report = Assert.Single(h.Visits[0].LabReports);
        Assert.Equal("Complete blood count", report.ReportName);
        Assert.Equal(LabResultFlag.Low, Assert.Single(report.Results).Flag);

        // The walk-in order with a result; the one still awaiting results is left out.
        Assert.Equal(["Thyroid profile"], h.OtherLabReports.Select(r => r.ReportName));
    }

    [Fact]
    public async Task A_value_the_lab_has_not_verified_is_never_in_the_history_only_that_it_is_coming()
    {
        var h = (await Service().ForVisitAsync(_today))!;

        Assert.Equal(["LO0003", "LO0004"], h.LabInProgress.Select(o => o.OrderNo));
        Assert.Equal(["Creatinine"], h.LabInProgress[1].Tests);
        Assert.Equal(LabOrderStatus.ResultEntered, h.LabInProgress[1].Status);
        Assert.DoesNotContain("9.9", System.Text.Json.JsonSerializer.Serialize(h));
    }

    [Fact]
    public async Task An_ongoing_pregnancy_shows_in_the_banner_only_with_gynecology_on()
    {
        var factory = _db.CreateFactory(_tenant);
        await new GynecologyService(factory, _clock).StartPregnancyAsync(_patient, new DateTime(2026, 9, 1), null, "Twins");

        Assert.Null((await Service().ForVisitAsync(_today))!.Pregnancy);

        await new SettingsService(factory).SaveGeneralAsync(new GeneralSettings { GynecologyEnabled = true });
        var p = (await Service().ForVisitAsync(_today))!.Pregnancy!;
        Assert.Equal(new DateTime(2027, 6, 8), p.Edd);
        Assert.Equal(13, p.Weeks);
        Assert.Contains("Age 35 or over", p.RiskFlags);
        Assert.Equal("Twins", p.RiskNotes);
    }

    [Fact]
    public async Task No_visit_no_history() => Assert.Null(await Service().ForVisitAsync(Guid.NewGuid()));

    [Fact]
    public void The_history_endpoint_is_for_doctors_and_the_admin_only()
    {
        var action = typeof(VisitsController).GetMethod(nameof(VisitsController.History))!;
        Assert.Equal(TenantClaimTypes.ClinicDoctorOrAdminPolicy, Assert.Single(action.GetCustomAttributes<AuthorizeAttribute>()).Policy);
    }
}
