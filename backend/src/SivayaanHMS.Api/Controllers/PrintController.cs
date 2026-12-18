using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Api.Documents;
using SivayaanHMS.Core;
using SivayaanHMS.Data;
using SivayaanHMS.Printing;
using SivayaanHMS.Api.Auth;

namespace SivayaanHMS.Api.Controllers;

/// <summary>
/// Every printable document, as a PDF. Returned inline so the browser's own
/// viewer opens it — that viewer already has print and save, which is what
/// the desktop's print-preview window existed to provide.
///
/// Each endpoint re-reads the record rather than trusting anything posted in:
/// a receipt or a bill is a statutory document, and what it says has to come
/// from what was actually saved.
/// </summary>
[ApiController]
[Authorize]
[Route("api/print")]
public class PrintController(
    SettingsService settings, PediatricsService pediatrics, PathologyLabService lab,
    InpatientService ip, ClinicDocuments documents,
    IDbContextFactory<AppDbContext> factory) : ControllerBase
{
    /// <summary>
    /// The lab report. **Refused until the order is verified** — an
    /// unverified result leaving the building is precisely what the
    /// order's whole status chain exists to prevent, so the guard lives
    /// here, at the one door a browser can reach, rather than in the
    /// document builder.
    /// </summary>
    [HttpGet("lab-report/{orderId:guid}")]
    /// <param name="header">
    /// Whether the clinic's letterhead and footer print on this one copy.
    /// Omitted, the clinic's own setting decides; the counter sends it when
    /// the paper in the tray differs from the usual.
    /// </param>
    /// <param name="tests">
    /// The tests to print (<c>LabOrderReport</c> ids), when the counter ticked some of an order's
    /// tests rather than all. Omitted, every test prints, as before. Each must be on this order
    /// and have results; ticking every test that has results is the same as omitting it.
    /// </param>
    /// <param name="newPage">Each test starts a page of its own, with its own page count.</param>
    public async Task<IActionResult> LabReport(Guid orderId, [FromQuery] bool? header = null,
        [FromQuery] Guid[]? tests = null, [FromQuery] bool newPage = false)
    {
        var order = await lab.GetOrderAsync(orderId);
        if (order is null) return NotFound();

        if (!order.Status.IsReleased())
            return BadRequest($"Order {order.OrderNo} has not been verified — verify it before printing its report.");

        var only = LabReportPrinter.ChooseTests(order, tests);

        var clinic = await settings.GetClinicAsync();
        var theme = await settings.GetDocumentThemeAsync();

        // The patient as on file (age, sex, phone, address), each report's analytes in the
        // order its master lists them, and each report's category for its band.
        await using var db = await factory.CreateDbContextAsync();
        var patient = await db.FindPatientAsync(order.PatientId);
        var reportIds = order.Reports.Where(r => r.ReportId != null).Select(r => r.ReportId!.Value).Distinct().ToList();
        var analyteOrder = await db.LabReportAnalytes.AsNoTracking()
            .Where(x => reportIds.Contains(x.ReportId))
            .Select(x => new { x.ReportId, x.AnalyteId, x.SequenceOrder })
            .ToListAsync();
        var masters = await db.LabReports.IgnoreQueryFilters()
            .Where(r => reportIds.Contains(r.Id) && r.TenantId == db.TenantId)
            .Select(r => new { r.Id, r.Category, r.Department })
            .ToListAsync();
        var categories = masters.ToDictionary(r => r.Id, r => r.Category);
        var departments = masters.Where(r => !string.IsNullOrWhiteSpace(r.Department))
            .ToDictionary(r => r.Id, r => r.Department!);

        // Each analyte's own category and method, for the formats that group
        // rows under a heading or print how a result was measured. Loaded for
        // the analytes on this order only, not the whole master list.
        var analyteIds = analyteOrder.Select(x => x.AnalyteId)
            .Concat(order.Reports.SelectMany(r => r.Results).Where(r => r.AnalyteId != null).Select(r => r.AnalyteId!.Value))
            .Distinct().ToList();
        var analytes = await db.LabAnalytes.AsNoTracking()
            .Where(a => analyteIds.Contains(a.Id))
            .Select(a => new { a.Id, a.Category, a.Method })
            .ToDictionaryAsync(a => a.Id, a => new LabAnalyteInfo(a.Category, a.Method));

        var data = new LabReportData(
            order, patient,
            analyteOrder.GroupBy(x => (x.ReportId, x.AnalyteId)).ToDictionary(g => g.Key, g => g.Min(x => x.SequenceOrder)),
            categories,
            analytes,
            departments) { Only = only, ListNotReported = only is null };

        return Inline(LabReportPrinter.Generate(theme.LabReportFormat, data, clinic, theme, DateTime.Now, header, newPage),
                      $"lab-report-{order.OrderNo}.pdf");
    }

    /// <summary>
    /// The bill for a lab order. Printable at any status: the money is taken when
    /// the order is booked, long before a result exists.
    /// </summary>
    [HttpGet("lab-receipt/{orderId:guid}")]
    public async Task<IActionResult> LabReceipt(Guid orderId, [FromQuery] bool reprint = false)
    {
        var order = await lab.GetOrderAsync(orderId);
        if (order is null) return NotFound();

        var clinic = await settings.GetClinicAsync();
        var theme = await settings.GetDocumentThemeAsync();

        return Inline(LabReceiptDocument.Generate(order, clinic, theme, reprint), $"lab-receipt-{order.OrderNo}.pdf");
    }

    /// <summary>
    /// Receipt for one dental instalment. The case is re-read rather than
    /// taken from the request, because the balance printed on it is the
    /// whole point and has to be the balance as stored.
    /// </summary>
    [HttpGet("dental-receipt/{paymentId:guid}")]
    public Task<IActionResult> DentalReceipt(Guid paymentId, [FromQuery] bool reprint = false) => Render(ClinicDocumentKind.DentalReceipt, paymentId, reprint);

    [HttpGet("procedure-bill/{billId:guid}")]
    public Task<IActionResult> ProcedureBill(Guid billId, [FromQuery] bool reprint = false) => Render(ClinicDocumentKind.ProcedureBill, billId, reprint);

    /// <summary>
    /// The card a parent carries. Printed even with no doses on it — an
    /// empty card is a real answer, and refusing would send them away with
    /// nothing rather than with proof there is nothing.
    /// </summary>
    [HttpGet("vaccination-history/{patientId:guid}")]
    public async Task<IActionResult> VaccinationHistory(Guid patientId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var patient = await db.FindPatientAsync(patientId);
        if (patient is null) return NotFound();

        var records = await pediatrics.GetVaccinationHistoryAsync(patientId);
        var clinic = await settings.GetClinicAsync();
        var theme = await settings.GetDocumentThemeAsync();

        return Inline(VaccinationHistoryDocument.Generate(patient, records, clinic, theme),
                      $"vaccination-record-{patient.PatientNo}.pdf");
    }

    [FrontDesk]
    [HttpGet("diagnostic-bill/{billId:guid}")]
    public Task<IActionResult> DiagnosticBill(Guid billId, [FromQuery] bool reprint = false) => Render(ClinicDocumentKind.DiagnosticBill, billId, reprint);

    /// <summary>
    /// The appointment slip. Reachable for any appointment, not only at the
    /// moment of booking as on the desktop — a patient who loses the slip is
    /// the obvious case, and re-reading the row is what every other document
    /// here already does.
    /// </summary>
    [FrontDesk]
    [HttpGet("appointment/{appointmentId:guid}")]
    public async Task<IActionResult> AppointmentSlip(Guid appointmentId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var appointment = await db.Appointments.AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == appointmentId);
        if (appointment is null) return NotFound();
        // The patient as on file now (see AppointmentsService.GetForDateAsync).
        if (await db.Patients.AsNoTracking().Where(p => p.Id == appointment.PatientId)
                .Select(p => new { p.Name, p.Phone }).FirstOrDefaultAsync() is { } current)
        {
            appointment.PatientName = current.Name;
            appointment.PatientPhone = current.Phone;
        }

        var clinic = await settings.GetClinicAsync();
        var theme = await settings.GetDocumentThemeAsync();

        return Inline(AppointmentSlipDocument.Generate(appointment, clinic, theme),
                      $"appointment-{appointment.AppointmentNo}.pdf");
    }

    [FrontDesk]
    [HttpGet("prescription/{visitId:guid}")]
    public Task<IActionResult> Prescription(Guid visitId) => Render(ClinicDocumentKind.Prescription, visitId);

    [FrontDesk]
    [HttpGet("receipt/{visitId:guid}")]
    public Task<IActionResult> Receipt(Guid visitId, [FromQuery] bool reprint = false) => Render(ClinicDocumentKind.OpdReceipt, visitId, reprint);

    [FrontDesk]
    [HttpGet("bill/{saleId:guid}")]
    public Task<IActionResult> Bill(Guid saleId, [FromQuery] bool reprint = false) => Render(ClinicDocumentKind.PharmacyBill, saleId, reprint);

    // ── In-patient ─────────────────────────────────────────────────────────

    [HttpGet("ip/{admissionId:guid}/slip")]
    public async Task<IActionResult> AdmissionSlip(Guid admissionId)
    {
        var a = await ip.GetAdmissionAsync(admissionId);
        if (a is null) return NotFound();
        var (clinic, theme) = (await settings.GetClinicAsync(), await settings.GetDocumentThemeAsync());
        return Inline(IpDocuments.AdmissionSlip(a, a.Payments, clinic, theme), $"admission-{a.IpNo}.pdf");
    }

    /// <summary>The interim bill while there is no final bill, the final bill once there is.</summary>
    [HttpGet("ip/{admissionId:guid}/bill")]
    public Task<IActionResult> IpBill(Guid admissionId) => Render(ClinicDocumentKind.IpBill, admissionId);

    [HttpGet("ip/{admissionId:guid}/summary")]
    public async Task<IActionResult> DischargeSummary(Guid admissionId)
    {
        var a = await ip.GetAdmissionAsync(admissionId);
        if (a is null) return NotFound();
        var summary = await ip.GetSummaryAsync(admissionId);
        if (summary is null) return BadRequest("Save the discharge summary before printing it.");
        var (clinic, theme) = (await settings.GetClinicAsync(), await settings.GetDocumentThemeAsync());
        return Inline(IpDocuments.Summary(a, summary, clinic, theme), $"discharge-summary-{a.IpNo}.pdf");
    }

    /// <summary>The doctors' progress notes on an admission, as a case sheet.</summary>
    [HttpGet("ip/{admissionId:guid}/notes")]
    public async Task<IActionResult> IpCaseNotes(Guid admissionId)
    {
        var a = await ip.GetAdmissionAsync(admissionId);
        if (a is null) return NotFound();
        var notes = await ip.GetNotesAsync(admissionId);
        var (clinic, theme) = (await settings.GetClinicAsync(), await settings.GetDocumentThemeAsync());
        return Inline(IpDocuments.CaseNotes(a, notes, clinic, theme), $"case-notes-{a.IpNo}.pdf");
    }

    /// <summary>The dental case sheet: the case, its notes, every sitting's work, replacements and money.</summary>
    [HttpGet("dental-case/{caseId:guid}")]
    public async Task<IActionResult> DentalCaseSheet(Guid caseId, [FromServices] DentistService dentist)
    {
        var dentalCase = await dentist.GetCaseAsync(caseId);
        if (dentalCase is null) return NotFound();
        await using var db = await factory.CreateDbContextAsync();
        var patient = await db.FindPatientAsync(dentalCase.PatientId);
        var doctor = await db.DoctorNameAsync(dentalCase.DoctorId);
        var labOrders = await db.LabOrders.AsNoTracking().AsSplitQuery()
            .Include(o => o.Reports).ThenInclude(r => r.Results)
            .Where(o => o.DentalCaseId == caseId).ToListAsync();
        var (clinic, theme) = (await settings.GetClinicAsync(), await settings.GetDocumentThemeAsync());
        return Inline(DentalCaseSheetDocument.Generate(dentalCase, patient, doctor, clinic, theme, labOrders), "dental-case-sheet.pdf");
    }

    /// <summary>A treatment plan as the estimate the patient takes home.</summary>
    [HttpGet("dental-estimate/{planId:guid}")]
    public async Task<IActionResult> DentalEstimate(Guid planId, [FromServices] DentalRecordsService records)
    {
        var plan = await records.GetPlanAsync(planId);
        if (plan is null) return NotFound();
        await using var db = await factory.CreateDbContextAsync();
        var patient = await db.FindPatientAsync(plan.PatientId);
        var doctor = await db.DoctorNameAsync(plan.DoctorId);
        var (clinic, theme) = (await settings.GetClinicAsync(), await settings.GetDocumentThemeAsync());
        return Inline(DentalEstimateDocument.Generate(plan, patient, doctor, clinic, theme), "dental-estimate.pdf");
    }

    /// <summary>The same receipt by payment alone - what a Collections row carries.</summary>
    [HttpGet("ip-receipt/{paymentId:guid}")]
    public Task<IActionResult> IpReceiptById(Guid paymentId) => Render(ClinicDocumentKind.IpReceipt, paymentId);

    [HttpGet("ip/{admissionId:guid}/receipt/{paymentId:guid}")]
    public async Task<IActionResult> IpReceipt(Guid admissionId, Guid paymentId)
        => Result(await documents.IpReceiptAsync(admissionId, paymentId));

    /// <summary>Bills, receipts and the prescription come from <see cref="ClinicDocuments"/>,
    /// which WhatsApp uses too, so the printed copy and the sent copy are one document.</summary>
    private async Task<IActionResult> Render(ClinicDocumentKind kind, Guid id, bool reprint = false)
    {
        return Result(await documents.RenderAsync(kind, id, reprint));
    }

    private IActionResult Result(RenderedDocument? document) =>
        document is null ? NotFound() : Inline(document.Pdf, document.FileName);

    private FileContentResult Inline(byte[] pdf, string fileName)
    {
        Response.Headers.ContentDisposition = $"inline; filename=\"{fileName}\"";
        return File(pdf, "application/pdf");
    }
}
