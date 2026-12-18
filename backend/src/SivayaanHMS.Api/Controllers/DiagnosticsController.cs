using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;
using SivayaanHMS.Data;
using static SivayaanHMS.Core.TextRules;
using SivayaanHMS.Api.Auth;

namespace SivayaanHMS.Api.Controllers;

/// <summary>
/// What the test editor may actually set. Not the <see cref="DiagnosticTest"/>
/// entity — the same reasoning as <see cref="SavePatientRequest"/>.
/// </summary>
public record SaveDiagnosticTestRequest(
    Guid? Id, string Name, string? Category, decimal Price, bool Active, Guid? LabReportId = null);

public record SetTestActiveRequest(bool Active);

/// <summary>One line as the bill screen has it. `TestId` is nullable because
/// a test requested as free text during a consultation — one we do not run
/// in-house — still bills on its own name.</summary>
public record DiagnosticBillLineRequest(Guid? TestId, string TestName, decimal Price, int Quantity);

/// <summary>
/// Everything the bill screen writes in one go. The lines replace whatever
/// was there rather than merging, matching the service.
///
/// Note what is absent: BillNo, Status, TotalAmount and FinalAmount. The
/// number and status are the server's to allocate and move, and the totals
/// are recomputed from the lines — a bill whose total came from the client
/// is a bill the client can understate.
/// </summary>
public record SaveDiagnosticBillRequest(
    Guid? Id, Guid PatientId, PaymentMode PaymentMode, string? TransactionNo,
    decimal Discount, string? Remarks, Guid? VisitId, string? ReferredBy,
    List<DiagnosticBillLineRequest> Lines, bool ChargeToIp = false, Guid? PackageId = null,
    string? ConcessionReason = null);

public record SetBillStatusRequest(DiagnosticBillStatus Status);

/// <summary>A Diagnostics bill's tests at the Pathology Lab: the order, how far it has got, and
/// which tests it runs (and any it could not report).</summary>
public record DiagnosticBillLab(Guid OrderId, string OrderNo, LabOrderStatus Status, List<string> Tests, List<string> NotReported);

/// <summary>What the Diagnostics desk opens on: today's bills, and the OPD visits whose tests are
/// waiting to be billed.</summary>
public record DiagnosticsWorkspace(List<DiagnosticBill>? Bills, List<Visit>? PendingVisits, IReadOnlyList<string> NotLoaded);

/// <summary>What the desk can bill. A list that could not be read is null and named.</summary>
public record DiagnosticsLists(List<DiagnosticTest>? Tests, List<HealthPackage>? Packages, IReadOnlyList<string> NotLoaded);

/// <summary>A saved bill as the desk reopens it: with its patient, where its tests are at the lab
/// (null when none went there) and its package's consultation (null when it has none).</summary>
public record DiagnosticBillView(
    DiagnosticBill Bill, Patient? Patient, DiagnosticBillLab? Lab, PackageConsultationStatus? Consultation,
    IReadOnlyList<string> NotLoaded);

/// <summary>What the package editor may set. The tests are ids from the test master.</summary>
public record SaveHealthPackageRequest(
    Guid? Id, string Name, decimal Price, bool IncludesConsultation, Guid? ConsultationDoctorId,
    int ValidDays, string? Description, bool Active, List<Guid> TestIds);

/// <summary>A package bill's consultation: used on which visit, or still open and until when.</summary>
public record PackageConsultationStatus(
    bool Included, string? UsedOnVisit, DateTime? UsedOn, DateTime? ValidUntil, string? DoctorName);

/// <summary>
/// The Diagnostics module: the test master billing draws from, and the bills
/// themselves. Thin — <see cref="DiagnosticsService"/> already holds every
/// rule (the never-billed delete guard, the Completed edit refusal, the
/// server-side totals).
/// </summary>
[ApiController]
[Authorize]
[Route("api/diagnostics")]
public class DiagnosticsController(
    DiagnosticsService diagnostics,
    IDbContextFactory<AppDbContext> factory,
    SettingsService settings) : ControllerBase
{
    // ── Test master ────────────────────────────────────────────────────────

    /// <summary>Every test and every package, in one answer.</summary>
    [HttpGet("lists")]
    public async Task<ActionResult<DiagnosticsLists>> Lists([FromServices] ILogger<DiagnosticsController> logger)
    {
        using var parts = new ScreenParts(logger);
        var tests = parts.ReadAsync("tests", async () => (List<DiagnosticTest>?)await diagnostics.SearchTestsAsync(null, activeOnly: false));
        var packages = parts.ReadAsync("packages", async () => (List<HealthPackage>?)await diagnostics.GetPackagesAsync(activeOnly: false));
        await Task.WhenAll(tests, packages);
        return Ok(new DiagnosticsLists(tests.Result, packages.Result, parts.NotLoaded()));
    }

    /// <summary>
    /// The master search returns inactive tests too; the picker passes
    /// <c>activeOnly</c>. The master is where a retired test is found again
    /// to bring it back, so hiding it there would make that impossible.
    /// </summary>
    [HttpGet("tests")]
    public async Task<ActionResult<List<DiagnosticTest>>> Tests(
        [FromQuery] string? term, [FromQuery] bool activeOnly = false)
        => Ok(await diagnostics.SearchTestsAsync(term, activeOnly));

    /// <summary>
    /// The categories already in use, unioned with a seeded set of examples.
    /// A closed list would not survive one clinic's own vocabulary; a blank
    /// box invites eight spellings of "Hematology".
    /// </summary>
    [HttpGet("tests/categories")]
    public async Task<ActionResult<List<string>>> Categories()
    {
        string[] examples =
            ["Hematology", "Biochemistry", "Urine", "Stool", "Serology", "Thyroid", "Vitamins", "Others"];

        var used = await diagnostics.GetCategoriesAsync();
        return Ok(examples.Union(used).OrderBy(c => c).ToList());
    }

    [HttpPost("tests")]
    public async Task<ActionResult<DiagnosticTest>> SaveTest(SaveDiagnosticTestRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return BadRequest("Test name is required.");

        await using var db = await factory.CreateDbContextAsync();

        var test = request.Id is { } id
            ? await db.DiagnosticTests.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id)
            : null;

        test ??= new DiagnosticTest();

        test.Name = request.Name.Trim();
        // Blank falls back rather than being refused — a test nobody has
        // categorised is still a test, and "Others" is where it belongs.
        test.Category = string.IsNullOrWhiteSpace(request.Category) ? "Others" : request.Category.Trim();
        test.Price = request.Price;
        test.Active = request.Active;
        // The lab report it runs as; checked, since it is an id from the screen.
        if (request.LabReportId is { } reportId
            && !await db.LabReports.AsNoTracking().AnyAsync(r => r.Id == reportId))
            return BadRequest("That lab report is no longer on the list. Choose it again.");
        test.LabReportId = request.LabReportId;

        await diagnostics.SaveTestAsync(test);
        return Ok(test);
    }

    [HttpPost("tests/{id:guid}/active")]
    public async Task<IActionResult> SetTestActive(Guid id, SetTestActiveRequest request)
    {
        await diagnostics.SetActiveAsync(id, request.Active);
        return NoContent();
    }

    /// <summary>
    /// Refused once the test has ever been billed. The bill keeps its own
    /// denormalised name and price either way, but deleting the master row
    /// is still the one action that strips a historic line of the test it
    /// points at. Deactivating is the supported alternative.
    /// </summary>
    [HttpPost("tests/{id:guid}/remove")]
    public async Task<IActionResult> DeleteTest(Guid id)
    {
        await diagnostics.DeleteTestAsync(id);
        return NoContent();
    }

    // ── Health packages ────────────────────────────────────────────────────

    [HttpGet("packages")]
    public async Task<ActionResult<List<HealthPackage>>> Packages([FromQuery] bool activeOnly = false)
        => Ok(await diagnostics.GetPackagesAsync(activeOnly));

    [HttpPost("packages")]
    public async Task<ActionResult<HealthPackage>> SavePackage(SaveHealthPackageRequest request)
    {
        return Ok(await diagnostics.SavePackageAsync(new HealthPackage
        {
            Id = request.Id ?? Guid.Empty,
            Name = request.Name ?? "",
            Price = request.Price,
            IncludesConsultation = request.IncludesConsultation,
            ConsultationDoctorId = request.ConsultationDoctorId,
            ValidDays = request.ValidDays,
            Description = request.Description,
            Active = request.Active,
        }, request.TestIds ?? []));
    }

    [HttpPost("packages/{id:guid}/active")]
    public async Task<IActionResult> SetPackageActive(Guid id, SetTestActiveRequest request)
    {
        await diagnostics.SetPackageActiveAsync(id, request.Active);
        return NoContent();
    }

    [HttpPost("packages/{id:guid}/remove")]
    public async Task<IActionResult> DeletePackage(Guid id)
    {
        await diagnostics.DeletePackageAsync(id);
        return NoContent();
    }

    /// <summary>Whether a package bill's consultation has been used, for the bill screen.</summary>
    [HttpGet("bills/{id:guid}/package-consultation")]
    public async Task<ActionResult<PackageConsultationStatus>> PackageConsultation(Guid id)
        => await diagnostics.GetBillAsync(id) is { } bill ? Ok(await ConsultationOfAsync(bill)) : NotFound();

    private async Task<PackageConsultationStatus> ConsultationOfAsync(DiagnosticBill bill)
    {
        if (!bill.PackageIncludesConsultation) return new PackageConsultationStatus(false, null, null, null, null);

        await using var db = await factory.CreateDbContextAsync();
        var doctor = await db.DoctorNameAsync(bill.PackageDoctorId);
        var (visitNo, usedOn) = await diagnostics.PackageConsultationAsync(bill.Id);
        return new PackageConsultationStatus(true, visitNo, usedOn, bill.PackageValidUntil, doctor);
    }

    // ── Tests requested during a consultation ──────────────────────────────

    /// <summary>Visits that requested tests and have not been billed yet —
    /// the diagnostics equivalent of the counter's "load prescription".</summary>
    [HttpGet("pending-requests")]
    public async Task<ActionResult<List<Visit>>> PendingRequests([FromQuery] DateTime? date)
        => Ok(await diagnostics.GetVisitsWithPendingRequestsAsync(date ?? DateTime.Today));

    // ── Bills ──────────────────────────────────────────────────────────────

    [HttpGet("bills/{id:guid}")]
    public async Task<ActionResult<DiagnosticBill>> Bill(Guid id)
    {
        var bill = await diagnostics.GetBillAsync(id);
        return bill is null ? NotFound() : Ok(bill);
    }

    /// <summary>The bill with everything the screen shows beside it, in one answer.</summary>
    [HttpGet("bills/{id:guid}/full")]
    public async Task<ActionResult<DiagnosticBillView>> FullBill(Guid id, [FromServices] ILogger<DiagnosticsController> logger)
    {
        var bill = await diagnostics.GetBillAsync(id);
        if (bill is null) return NotFound();

        using var parts = new ScreenParts(logger);
        var patient = parts.ReadAsync("patient", async () =>
        {
            await using var db = await factory.CreateDbContextAsync();
            return await db.FindPatientAsync(bill.PatientId);
        });
        var lab = parts.ReadAsync("lab", () => LabOfAsync(id));
        var consultation = parts.ReadAsync("consultation", async () => (PackageConsultationStatus?)await ConsultationOfAsync(bill),
            wanted: bill.PackageIncludesConsultation);
        await Task.WhenAll(patient, lab, consultation);
        return Ok(new DiagnosticBillView(bill, patient.Result, lab.Result, consultation.Result, parts.NotLoaded()));
    }

    /// <summary>Today's bills and the visits waiting to be billed, in one answer.</summary>
    [HttpGet("workspace")]
    public async Task<ActionResult<DiagnosticsWorkspace>> Workspace([FromServices] ILogger<DiagnosticsController> logger)
    {
        var today = DateTime.Today;
        using var parts = new ScreenParts(logger);
        var bills = parts.ReadAsync("bills", async () => (List<DiagnosticBill>?)await diagnostics.SearchBillsAsync(today, today));
        var pending = parts.ReadAsync("pendingVisits", async () => (List<Visit>?)await diagnostics.GetVisitsWithPendingRequestsAsync(today));
        await Task.WhenAll(bills, pending);
        return Ok(new DiagnosticsWorkspace(bills.Result, pending.Result, parts.NotLoaded()));
    }

    [HttpGet("bills")]
    public async Task<ActionResult<List<DiagnosticBill>>> Bills(
        [FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => Ok(await diagnostics.SearchBillsAsync(from ?? DateTime.Today, to ?? DateTime.Today));

    [FrontDesk]
    [HttpGet("bills/by-patient/{patientId:guid}")]
    public async Task<ActionResult<List<DiagnosticBill>>> BillsByPatient(Guid patientId)
        => Ok(await diagnostics.GetBillsByPatientAsync(patientId));

    [HttpPost("bills")]
    public async Task<ActionResult<DiagnosticBill>> SaveBill(SaveDiagnosticBillRequest request)
    {
        if ((request.Lines?.Count ?? 0) == 0 && request.PackageId is null)
            return BadRequest("Add at least one test or a package to the bill.");

        await using var db = await factory.CreateDbContextAsync();

        var start = await this.StartCounterBillAsync(db, settings, ConcessionBill.Diagnostics,
            request.PatientId, request.ChargeToIp, request.TransactionNo, request.Discount, request.ConcessionReason);
        var patient = start.Patient;

        var bill = new DiagnosticBill
        {
            Id = request.Id ?? Guid.Empty,
            PatientId = patient.Id,
            PatientName = patient.Name,
            PatientNo = patient.PatientNo,
            PaymentMode = request.PaymentMode,
            AdmissionId = start.AdmissionId,
            TransactionNo = start.TransactionNo,
            Discount = request.Discount,
            Remarks = NullIfBlank(request.Remarks),
            VisitId = request.VisitId,
            // A patient who came through our own OPD was referred by the
            // clinic itself; the field only means anything for one who did not.
            ReferredBy = request.VisitId is null ? NullIfBlank(request.ReferredBy) : null
        };

        var lines = (request.Lines ?? [])
            .Select(l => new DiagnosticBillLine
            {
                TestId = l.TestId,
                TestName = l.TestName,
                Price = l.Price,
                Quantity = l.Quantity
            })
            .ToList();

        var sendToLab = (await settings.GetGeneralAsync()).PathologyLabEnabled;
        return Ok(await diagnostics.SaveBillAsync(bill, lines, request.PackageId, start.Concession, sendToLab));
    }

    /// <summary>Where the bill's lab tests are in the Pathology Lab, or 204 when none went there.</summary>
    [HttpGet("bills/{id:guid}/lab")]
    public async Task<ActionResult<DiagnosticBillLab>> BillLab(Guid id)
    {
        var lab = await LabOfAsync(id);
        return lab is null ? NoContent() : Ok(lab);
    }

    private async Task<DiagnosticBillLab?> LabOfAsync(Guid billId)
        => await diagnostics.GetLabOrderForBillAsync(billId) is not { } order ? null
            : new DiagnosticBillLab(order.Id, order.OrderNo, order.Status,
                order.Reports.Where(r => !r.IsCancelled).Select(r => r.ReportName).ToList(),
                order.Reports.Where(r => r.IsCancelled).Select(r => r.ReportName).ToList());

    [HttpPost("bills/{id:guid}/status")]
    public async Task<IActionResult> SetBillStatus(Guid id, SetBillStatusRequest request)
    {
        await diagnostics.UpdateStatusAsync(id, request.Status);
        return NoContent();
    }

    [HttpPost("bills/{id:guid}/remove")]
    public async Task<IActionResult> DeleteBill(Guid id)
    {
        await diagnostics.DeleteBillAsync(id);
        return NoContent();
    }
}
