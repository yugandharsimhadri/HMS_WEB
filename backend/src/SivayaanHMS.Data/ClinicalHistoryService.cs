using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;

namespace SivayaanHMS.Data;

public sealed record HistoryRxLine(
    Guid? ProductId, string MedicineName, string? Dosage, string? Frequency, int Days, int Quantity, string? Instructions, RxForm? Form = null);

public sealed record HistoryLabResult(string Analyte, string Value, string Units, string Range, LabResultFlag Flag);

public sealed record HistoryLabReport(string OrderNo, DateTime OrderDate, string ReportName, IReadOnlyList<HistoryLabResult> Results, string? Summary = null);

public sealed record HistoryVisit(
    Guid Id, string VisitNo, DateTime ScheduledOn, string DoctorName, VisitStatus Status,
    string? Complaint, string? Diagnosis, string? Notes,
    decimal? WeightKg, string? BloodPressure, decimal? TemperatureF, decimal? HeightCm, int? HeartRateBpm, int? Spo2Percent,
    DateTime? FollowUpOn,
    IReadOnlyList<HistoryRxLine> Prescription, IReadOnlyList<string> TestsRequested, IReadOnlyList<HistoryLabReport> LabReports);

/// <summary>An ongoing pregnancy's flags, for the banner. Shown to Doctor and Admin only, like the rest.</summary>
public sealed record HistoryPregnancy(DateTime? Edd, int? Weeks, int? Days, IReadOnlyList<string> RiskFlags, string? RiskNotes);

/// <summary>
/// What the consultation screen shows of the patient's past: earlier visits
/// with what was found and prescribed, the lab results that came back for
/// them, lab reports not tied to a visit, and the banner (allergies, blood
/// group, an ongoing pregnancy's risk flags).
/// </summary>
public sealed record ClinicalHistory(
    Guid PatientId, string? Allergies, string? BloodGroup, HistoryPregnancy? Pregnancy,
    IReadOnlyList<HistoryVisit> Visits, IReadOnlyList<HistoryLabReport> OtherLabReports);

/// <summary>Reads a patient's clinical past for the consultation screen. Read-only.</summary>
public class ClinicalHistoryService(IDbContextFactory<AppDbContext> factory, GynecologyService gynecology, SettingsService settings)
{
    /// <summary>The most earlier visits returned: a long-standing patient's whole decade is not one screen.</summary>
    public const int MaxVisits = 30;
    public const int MaxLabOrders = 30;

    /// <summary>The history behind the visit being consulted, which itself is left out. Null when the visit does not exist.</summary>
    public async Task<ClinicalHistory?> ForVisitAsync(Guid visitId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var current = await db.Visits.AsNoTracking().Where(v => v.Id == visitId)
            .Select(v => new { v.PatientId }).FirstOrDefaultAsync();
        if (current is null) return null;
        var patientId = current.PatientId;

        var patient = await db.Patients.AsNoTracking().Where(p => p.Id == patientId)
            .Select(p => new { p.Allergies, p.BloodGroup }).FirstAsync();

        var visits = await db.Visits.AsNoTracking().AsSplitQuery()
            .Where(v => v.PatientId == patientId && v.Id != visitId && v.Status != VisitStatus.Cancelled)
            .OrderByDescending(v => v.ScheduledOn)
            .Take(MaxVisits)
            .Select(v => new
            {
                v.Id, v.VisitNo, v.ScheduledOn, DoctorName = v.Doctor.Name, v.Status,
                v.Complaint, v.Diagnosis, v.Notes,
                v.WeightKg, v.BloodPressure, v.TemperatureF, v.HeightCm, v.HeartRateBpm, v.Spo2Percent, v.FollowUpOn,
                Prescription = v.Prescription.Where(p => !p.IsDeleted)
                    .Select(p => new HistoryRxLine(p.ProductId, p.MedicineName, p.Dosage, p.Frequency, p.Days, p.Quantity, p.Instructions, p.Form))
                    .ToList(),
                Tests = v.DiagnosticRequests.Where(r => !r.IsDeleted).Select(r => r.TestName).ToList(),
            })
            .ToListAsync();

        // Lab results that have come back: reports with at least one value.
        var orders = await db.LabOrders.AsNoTracking().AsSplitQuery()
            .Where(o => o.PatientId == patientId)
            .OrderByDescending(o => o.OrderDate)
            .Take(MaxLabOrders)
            .Select(o => new
            {
                o.VisitId, o.OrderNo, o.OrderDate,
                Reports = o.Reports.Where(r => !r.IsDeleted).Select(r => new
                {
                    r.ReportName,
                    Summary = r.Notes,
                    Results = r.Results.Where(x => !x.IsDeleted && x.ResultValue != "")
                        .Select(x => new HistoryLabResult(x.AnalyteName, x.ResultValue, x.Units, x.ReferenceRangeDisplay, x.Flag))
                        .ToList(),
                }).ToList(),
            })
            .ToListAsync();

        var reports = orders.SelectMany(o => o.Reports.Where(r => r.Results.Count > 0)
                .Select(r => (o.VisitId, Report: new HistoryLabReport(o.OrderNo, o.OrderDate, r.ReportName, r.Results, r.Summary))))
            .ToList();
        var visitIds = visits.Select(v => v.Id).ToHashSet();

        var history = visits.Select(v => new HistoryVisit(
            v.Id, v.VisitNo, v.ScheduledOn, v.DoctorName, v.Status, v.Complaint, v.Diagnosis, v.Notes,
            v.WeightKg, v.BloodPressure, v.TemperatureF, v.HeightCm, v.HeartRateBpm, v.Spo2Percent, v.FollowUpOn,
            v.Prescription, v.Tests,
            reports.Where(r => r.VisitId == v.Id).Select(r => r.Report).ToList())).ToList();

        // Reports for a walk-in order, or for the visit being consulted now.
        var other = reports.Where(r => r.VisitId is not { } id || !visitIds.Contains(id)).Select(r => r.Report).ToList();

        return new ClinicalHistory(patientId, patient.Allergies, patient.BloodGroup,
            await PregnancyAsync(patientId), history, other);
    }

    private async Task<HistoryPregnancy?> PregnancyAsync(Guid patientId)
    {
        if (!(await settings.GetGeneralAsync()).GynecologyEnabled) return null;
        var chart = await gynecology.GetChartAsync(patientId);
        var p = chart?.Pregnancies.FirstOrDefault(x => x.Status == PregnancyStatus.Ongoing);
        return p is null ? null : new HistoryPregnancy(p.Edd, p.GestationalWeeks, p.GestationalDays, p.RiskFlags, p.RiskNotes);
    }
}
