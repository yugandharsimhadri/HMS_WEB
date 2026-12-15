using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Api.Controllers;

public record LabOrderLineRequest(Guid? ReportId, string ReportName, decimal Price);

/// <summary>
/// Everything the order builder writes. Absent by design, as everywhere
/// else: OrderNo, Status and the totals.
///
/// `Discount` **is** accepted, because applying a package is expressed as a
/// discount rather than by rewriting each report's price — the printed
/// report still has to show what each report is individually worth, and
/// each report's own analytes still have to be known for result entry, so a
/// package cannot collapse into one opaque line.
/// </summary>
public record SaveLabOrderRequest(
    Guid? Id, Guid PatientId, Guid? PackageId, Guid? VisitId, string? ReferredBy,
    string? SpecimenId, decimal Discount, PaymentMode PaymentMode, string? TransactionNo,
    string? Remarks, List<LabOrderLineRequest> Lines, bool ChargeToIp = false,
    decimal Concession = 0, string? ConcessionReason = null);

public record SetLabOrderStatusRequest(LabOrderStatus Status);

/// <summary>Why the lab could not report this test. Required — a cancellation
/// without a reason is what the audit log exists to prevent.</summary>
public record CancelLabTestRequest(string? Reason);

/// <summary>One analyte's entered value. A blank CLEARS the stored result —
/// that is how a wrongly entered value is taken back, and what makes
/// cancelling an already-entered test possible.</summary>
public record LabResultRequest(
    Guid? AnalyteId, string AnalyteName, string Units,
    string ResultValue, LabResultType ResultType);

/// <summary>One ordered test's results, saved together. The lab counter works
/// a test at a time, so that is the unit that is sent and saved.
/// <paramref name="Summary"/> is the test's summary: null leaves the stored one
/// alone, blank clears it.</summary>
public record SaveLabResultsRequest(List<LabResultRequest> Results, string? Reason = null, string? Summary = null);

/// <summary>What the per-test save did, so the screen can say it.</summary>
public record SaveLabResultsResponse(int Saved, int Cleared, bool SummaryChanged = false);

/// <summary>A ready summary for a test, as the masters screen edits it.</summary>
public record SaveLabReportSummaryRequest(Guid? Id, string Text, int SequenceOrder, bool Active);

/// <summary>A ready summary for a test, as a screen reads it.</summary>
public record LabReportSummaryDto(Guid Id, Guid ReportId, string Text, int SequenceOrder, bool Active);

/// <summary>A drafted summary for the counter to edit; empty when the results
/// give it nothing to say.</summary>
public record LabSummaryDraft(string Text);

/// <summary>
/// One measurable quantity — haemoglobin, TSH. <paramref name="DecimalPlaces"/>
/// is how the value prints: haemoglobin to one place, a differential count to
/// none. Getting it wrong makes a report look wrong to a clinician even when
/// the number itself is right.
/// </summary>
/// <param name="Method">
/// How the analyte is measured. Printed under its name by report formats that
/// show it; blank prints nothing.
/// </param>
public record SaveLabAnalyteRequest(
    Guid? Id, string Name, string? Category, string? Units,
    int DecimalPlaces, int SequenceOrder, bool Active, string? Method = null);

/// <summary>
/// One reference range for an analyte. Every bound is optional because real
/// ranges are ragged: some apply to one sex, some only above an age, and some
/// are not numeric at all — <paramref name="TextRange"/> ("Non-reactive")
/// takes over the printed range column for those.
///
/// <paramref name="Label"/> is what a human reads on the report — "Adult
/// male", "Child 1–5y" — and is worth setting even when the bounds look
/// self-explanatory, because the bounds are never printed alone.
/// </summary>
public record SaveReferenceRangeRequest(
    Guid? Id, Gender? Gender, decimal? MinAgeYears, decimal? MaxAgeYears,
    decimal? LowValue, decimal? HighValue, string? TextRange, string? Label);

/// <summary>
/// One standard phrase for a descriptive analyte, as the masters screen edits
/// it. <paramref name="GuideAnalyteId"/> with a bound or two marks the phrase
/// as the likely one while that analyte's result sits in the band.
/// </summary>
public record SaveLabResultPhraseRequest(
    Guid? Id, string Text, Guid? GuideAnalyteId, decimal? GuideLow, decimal? GuideHigh,
    int SequenceOrder, bool Active);

/// <summary>A phrase as a screen reads it, with the mark the order earned it.</summary>
public record LabResultPhraseDto(
    Guid Id, Guid AnalyteId, string Text, Guid? GuideAnalyteId, string? GuideAnalyteName,
    decimal? GuideLow, decimal? GuideHigh, int SequenceOrder, bool Active, bool Suggested);

/// <summary>
/// A report is a panel of analytes at a price — "Complete Blood Count" is one
/// report holding a dozen. <paramref name="AnalyteIds"/> is ordered, and that
/// order is the order results are entered and printed in, which is why it is
/// a list rather than a set.
/// </summary>
/// <param name="Department">
/// The laboratory department the test is reported from, printed as the
/// "DEPARTMENT OF ..." heading by formats that show it. Blank falls back to
/// the department the category implies.
/// </param>
public record SaveLabReportRequest(
    Guid? Id, string Name, string? Category, decimal Price, int SequenceOrder,
    bool Active, List<Guid> AnalyteIds, string? Department = null);

/// <summary>A bundle of reports at one price — a health-check package. As
/// with a dental package the price is quoted rather than summed, because the
/// discount is the point of having one.</summary>
public record SaveLabPackageRequest(
    Guid? Id, string Name, decimal PackagePrice, bool Active, List<Guid> ReportIds,
    bool IncludesConsultation = false, Guid? ConsultationDoctorId = null, int ValidDays = 30);

/// <summary>A lab order's package consultation: used on which visit, or still open and until when.</summary>
public record LabPackageConsultationStatus(
    bool Included, string? UsedOnVisit, DateTime? UsedOn, DateTime? ValidUntil, string? DoctorName);

/// <summary>
/// The Pathology Lab module: orders billed against reports or a package,
/// per-analyte result entry with server-matched reference ranges, and the
/// verification a report cannot print without.
///
/// The three lab masters — analyte, report, package — live here too, since a
/// lab that cannot define its own analytes and reference ranges is not a lab.
/// They are edited from the Masters screen, which composes them alongside the
/// pediatric and dental masters.
/// </summary>
[ApiController]
[Authorize]
[Route("api/lab")]
public class PathologyLabController(
    PathologyLabService lab,
    IDbContextFactory<AppDbContext> factory,
    SettingsService settings) : ControllerBase
{
    // ── Masters, read-only ─────────────────────────────────────────────────

    [HttpGet("reports")]
    public async Task<ActionResult<List<LabReport>>> Reports([FromQuery] string? term)
        => Ok(await lab.SearchReportsAsync(term, activeOnly: true));

    /// <summary>Ids of the active reports no result can be entered on, for Masters to mark.</summary>
    [HttpGet("reports/without-analytes")]
    public async Task<ActionResult<List<Guid>>> ReportsWithoutAnalytes()
        => Ok(await lab.GetReportsWithoutAnalytesAsync());

    [HttpGet("reports/{reportId:guid}/analytes")]
    public async Task<ActionResult<List<LabAnalyte>>> ReportAnalytes(Guid reportId)
        => Ok(await lab.GetReportAnalytesAsync(reportId));

    [HttpGet("analytes")]
    public async Task<ActionResult<List<LabAnalyte>>> Analytes(
        [FromQuery] string? term, [FromQuery] bool activeOnly = false)
        => Ok(await lab.SearchAnalytesAsync(term, activeOnly));

    [HttpGet("analytes/categories")]
    public async Task<ActionResult<List<string>>> AnalyteCategories()
    {
        string[] examples =
            ["Hematology", "Biochemistry", "Urine", "Serology", "Hormones", "Others"];

        var used = await lab.GetAnalyteCategoriesAsync();
        return Ok(examples.Union(used).OrderBy(c => c).ToList());
    }

    [HttpPost("analytes")]
    public async Task<ActionResult<LabAnalyte>> SaveAnalyte(SaveLabAnalyteRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return BadRequest("Analyte name is required.");

        await using var db = await factory.CreateDbContextAsync();

        var analyte = request.Id is { } id
            ? await db.LabAnalytes.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id)
            : null;

        analyte ??= new LabAnalyte();

        analyte.Name = request.Name.Trim();
        analyte.Category = string.IsNullOrWhiteSpace(request.Category) ? "Others" : request.Category.Trim();
        analyte.Units = (request.Units ?? string.Empty).Trim();
        analyte.Method = string.IsNullOrWhiteSpace(request.Method) ? null : request.Method.Trim();

        // Clamped: a negative place count is meaningless, and beyond about
        // four the printed value is noise rather than precision.
        analyte.DecimalPlaces = Math.Clamp(request.DecimalPlaces, 0, 4);
        analyte.SequenceOrder = request.SequenceOrder;
        analyte.Active = request.Active;

        try
        {
            await lab.SaveAnalyteAsync(analyte);
            return Ok(analyte);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpPost("analytes/{id:guid}/remove")]
    public async Task<IActionResult> DeleteAnalyte(Guid id)
    {
        try
        {
            await lab.DeleteAnalyteAsync(id);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    // ── Reference ranges ───────────────────────────────────────────────────
    // Kept under their analyte rather than as a top-level resource: a range
    // has no meaning apart from the analyte it bounds.

    [HttpGet("analytes/{id:guid}/ranges")]
    public async Task<ActionResult<List<LabAnalyteReferenceRange>>> ReferenceRanges(Guid id)
        => Ok(await lab.GetReferenceRangesAsync(id));

    [HttpPost("analytes/{id:guid}/ranges")]
    public async Task<ActionResult<LabAnalyteReferenceRange>> SaveReferenceRange(
        Guid id, SaveReferenceRangeRequest request)
    {
        await using var db = await factory.CreateDbContextAsync();

        var range = request.Id is { } rangeId
            ? await db.LabAnalyteReferenceRanges.AsNoTracking().FirstOrDefaultAsync(r => r.Id == rangeId)
            : null;

        // A range always belongs to the analyte in the route, never to one
        // named in the body — otherwise editing haemoglobin's range could
        // rewrite TSH's.
        range ??= new LabAnalyteReferenceRange();
        range.AnalyteId = id;

        range.Gender = request.Gender;
        range.MinAgeYears = request.MinAgeYears;
        range.MaxAgeYears = request.MaxAgeYears;
        range.LowValue = request.LowValue;
        range.HighValue = request.HighValue;
        range.TextRange = string.IsNullOrWhiteSpace(request.TextRange) ? null : request.TextRange.Trim();
        range.Label = (request.Label ?? string.Empty).Trim();

        try
        {
            await lab.SaveReferenceRangeAsync(range);
            return Ok(range);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpPost("ranges/{rangeId:guid}/remove")]
    public async Task<IActionResult> DeleteReferenceRange(Guid rangeId)
    {
        await lab.DeleteReferenceRangeAsync(rangeId);
        return NoContent();
    }

    /// <summary>
    /// One analyte's standard phrases. Pass the order being typed into and
    /// each phrase comes back marked as suggested or not from what is already
    /// entered on it; leave it off, as the masters screen does, and nothing is
    /// marked.
    /// </summary>
    [HttpGet("analytes/{id:guid}/phrases")]
    public async Task<ActionResult<List<LabResultPhraseDto>>> Phrases(Guid id, [FromQuery] Guid? orderId = null)
    {
        var phrases = await lab.GetPhrasesAsync(id, orderId);

        await using var db = await factory.CreateDbContextAsync();
        var guideIds = phrases.Select(p => p.Phrase.GuideAnalyteId).OfType<Guid>().Distinct().ToList();
        var guideNames = guideIds.Count == 0
            ? []
            : await db.LabAnalytes.AsNoTracking()
                .Where(a => guideIds.Contains(a.Id))
                .ToDictionaryAsync(a => a.Id, a => a.Name);

        return Ok(phrases.Select(p => new LabResultPhraseDto(
            p.Phrase.Id, p.Phrase.AnalyteId, p.Phrase.Text, p.Phrase.GuideAnalyteId,
            p.Phrase.GuideAnalyteId is { } g && guideNames.TryGetValue(g, out var name) ? name : null,
            p.Phrase.GuideLow, p.Phrase.GuideHigh, p.Phrase.SequenceOrder, p.Phrase.Active,
            p.Suggested)).ToList());
    }

    [HttpPost("analytes/{id:guid}/phrases")]
    public async Task<ActionResult<LabResultPhrase>> SavePhrase(Guid id, SaveLabResultPhraseRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Text))
            return BadRequest("A phrase needs some text.");

        await using var db = await factory.CreateDbContextAsync();

        var phrase = request.Id is { } phraseId
            ? await db.LabResultPhrases.AsNoTracking().FirstOrDefaultAsync(p => p.Id == phraseId)
            : null;

        // A phrase always belongs to the analyte in the route, never to one
        // named in the body - otherwise editing the red-cell phrases could
        // rewrite the platelet ones. An edit cannot move one between analytes
        // either: a stale id from another analyte's list is refused rather
        // than quietly reassigned.
        if (phrase is not null && phrase.AnalyteId != id)
            return BadRequest("That phrase belongs to a different analyte.");

        phrase ??= new LabResultPhrase();
        phrase.AnalyteId = id;

        phrase.Text = request.Text.Trim();
        phrase.GuideAnalyteId = request.GuideAnalyteId;
        phrase.GuideLow = request.GuideLow;
        phrase.GuideHigh = request.GuideHigh;
        phrase.SequenceOrder = request.SequenceOrder;
        phrase.Active = request.Active;

        try
        {
            await lab.SavePhraseAsync(phrase);
            return Ok(phrase);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpPost("phrases/{phraseId:guid}/remove")]
    public async Task<IActionResult> DeletePhrase(Guid phraseId)
    {
        await lab.DeletePhraseAsync(phraseId);
        return NoContent();
    }

    /// <summary>
    /// One test's ready summaries. <paramref name="activeOnly"/> for the
    /// result screen's picker; the masters screen lists them all.
    /// </summary>
    [HttpGet("reports/{id:guid}/summaries")]
    public async Task<ActionResult<List<LabReportSummaryDto>>> Summaries(Guid id, [FromQuery] bool activeOnly = false)
    {
        var summaries = await lab.GetSummariesAsync(id, activeOnly);
        return Ok(summaries.Select(s => new LabReportSummaryDto(s.Id, s.ReportId, s.Text, s.SequenceOrder, s.Active)).ToList());
    }

    /// <summary>Adds or edits a ready summary. It always belongs to the test
    /// in the route, never to one named in the body.</summary>
    [HttpPost("reports/{id:guid}/summaries")]
    public async Task<ActionResult<LabReportSummaryDto>> SaveSummary(Guid id, SaveLabReportSummaryRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Text))
            return BadRequest("A summary needs some text.");

        try
        {
            var saved = await lab.SaveSummaryAsync(new LabReportSummary
            {
                Id = request.Id ?? Guid.Empty,
                ReportId = id,
                Text = request.Text,
                SequenceOrder = request.SequenceOrder,
                Active = request.Active,
            });
            return Ok(new LabReportSummaryDto(saved.Id, saved.ReportId, saved.Text, saved.SequenceOrder, saved.Active));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpPost("summaries/{summaryId:guid}/remove")]
    public async Task<IActionResult> DeleteSummary(Guid summaryId)
    {
        await lab.DeleteSummaryAsync(summaryId);
        return NoContent();
    }

    /// <summary>
    /// A draft summary for one test, written from the values on screen -
    /// saved or not - against this patient's reference ranges. Nothing is
    /// stored; the counter edits the draft and saves it with the results.
    /// </summary>
    [HttpPost("orders/{id:guid}/reports/{orderReportId:guid}/summary-draft")]
    public async Task<ActionResult<LabSummaryDraft>> DraftSummary(Guid id, Guid orderReportId, SaveLabResultsRequest request)
    {
        var entries = request.Results
            .Select(r => new PathologyLabService.LabResultEntry(
                r.AnalyteId, r.AnalyteName, r.Units, (r.ResultValue ?? "").Trim(), r.ResultType))
            .ToList();

        try
        {
            return Ok(new LabSummaryDraft(await lab.DraftSummaryAsync(orderReportId, entries)));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpPost("reports")]
    public async Task<ActionResult<LabReport>> SaveReport(SaveLabReportRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return BadRequest("Report name is required.");

        await using var db = await factory.CreateDbContextAsync();

        var report = request.Id is { } id
            ? await db.LabReports.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id)
            : null;

        report ??= new LabReport();

        report.Name = request.Name.Trim();
        report.Category = string.IsNullOrWhiteSpace(request.Category) ? "Others" : request.Category.Trim();
        report.Department = string.IsNullOrWhiteSpace(request.Department) ? null : request.Department.Trim();
        report.Price = request.Price;
        report.SequenceOrder = request.SequenceOrder;
        report.Active = request.Active;

        // Distinct, order preserved: the same analyte twice in one panel
        // would print twice and be entered twice.
        var analyteIds = (request.AnalyteIds ?? []).Distinct().ToList();

        try
        {
            return Ok(await lab.SaveReportAsync(report, analyteIds));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpPost("reports/{id:guid}/remove")]
    public async Task<IActionResult> DeleteReport(Guid id)
    {
        try
        {
            await lab.DeleteReportAsync(id);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpPost("packages")]
    public async Task<ActionResult<LabPackageMaster>> SavePackage(SaveLabPackageRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return BadRequest("Package name is required.");

        await using var db = await factory.CreateDbContextAsync();

        var package = request.Id is { } id
            ? await db.LabPackageMasters.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id)
            : null;

        package ??= new LabPackageMaster();

        package.Name = request.Name.Trim();
        package.PackagePrice = request.PackagePrice;
        package.Active = request.Active;
        package.IncludesConsultation = request.IncludesConsultation;
        package.ConsultationDoctorId = request.IncludesConsultation ? request.ConsultationDoctorId : null;
        package.ValidDays = request.ValidDays;

        var reportIds = (request.ReportIds ?? []).Distinct().ToList();

        try
        {
            return Ok(await lab.SavePackageAsync(package, reportIds));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpPost("packages/{id:guid}/remove")]
    public async Task<IActionResult> DeletePackage(Guid id)
    {
        try
        {
            await lab.DeletePackageAsync(id);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpGet("packages")]
    public async Task<ActionResult<List<LabPackageMaster>>> Packages([FromQuery] string? term)
        => Ok(await lab.SearchPackagesAsync(term, activeOnly: true));

    [HttpGet("packages/{packageId:guid}/reports")]
    public async Task<ActionResult<List<LabReport>>> PackageReports(Guid packageId)
        => Ok(await lab.GetPackageReportsAsync(packageId));

    // ── Orders ─────────────────────────────────────────────────────────────

    [HttpGet("orders/by-patient/{patientId:guid}")]
    public async Task<ActionResult<List<LabOrder>>> OrdersByPatient(Guid patientId)
        => Ok(await lab.GetOrdersByPatientAsync(patientId));

    /// <summary>Tests doctors asked for from their own screens, still to be done.</summary>
    [HttpGet("orders/requested")]
    public async Task<ActionResult<List<LabOrder>>> Requested() => Ok(await lab.GetRequestedOrdersAsync());

    [HttpGet("orders/{id:guid}")]
    public async Task<ActionResult<LabOrder>> Order(Guid id)
    {
        var order = await lab.GetOrderAsync(id);
        return order is null ? NotFound() : Ok(order);
    }

    [HttpGet("orders")]
    public async Task<ActionResult<List<LabOrder>>> Orders(
        [FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => Ok(await lab.SearchOrdersAsync(from ?? DateTime.Today, to ?? DateTime.Today));

    [HttpPost("orders")]
    public async Task<ActionResult<LabOrder>> SaveOrder(SaveLabOrderRequest request)
    {
        if (request.Lines.Count == 0)
            return BadRequest("Add at least one report, or apply a package.");

        await using var db = await factory.CreateDbContextAsync();

        var patient = await db.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.Id == request.PatientId);
        if (patient is null) return BadRequest("Select a patient first.");

        try
        {
            var admissionId = await IpLink.ResolveAsync(db, settings, patient.Id, request.ChargeToIp);
            var concession = await this.ConcessionAsync(ConcessionBill.Lab, request.Concession, request.ConcessionReason);

            return Ok(await lab.SaveOrderAsync(new LabOrder
            {
                AdmissionId = admissionId,
                Id = request.Id ?? Guid.Empty,
                PatientId = patient.Id,
                PatientName = patient.Name,
                PatientNo = patient.PatientNo,
                PackageId = request.PackageId,
                VisitId = request.VisitId,
                ReferredBy = request.VisitId is null ? NullIfBlank(request.ReferredBy) : null,
                SpecimenId = NullIfBlank(request.SpecimenId),
                Discount = request.Discount,
                PaymentMode = request.PaymentMode,
                TransactionNo = admissionId is null ? NullIfBlank(request.TransactionNo) : null,
                Remarks = NullIfBlank(request.Remarks)
            },
            request.Lines
                .Select(l => new LabOrderLine { ReportId = l.ReportId, ReportName = l.ReportName, Price = l.Price })
                .ToList(),
            concession));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    /// <summary>Whether a lab order's package consultation has been used, for the lab screen.</summary>
    [HttpGet("orders/{id:guid}/package-consultation")]
    public async Task<ActionResult<LabPackageConsultationStatus>> PackageConsultation(Guid id)
    {
        await using var db = await factory.CreateDbContextAsync();
        var order = await db.LabOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == id);
        if (order is null) return NotFound();
        if (!order.PackageIncludesConsultation) return Ok(new LabPackageConsultationStatus(false, null, null, null, null));

        var doctor = order.PackageDoctorId is { } d
            ? await db.Doctors.AsNoTracking().Where(x => x.Id == d).Select(x => x.Name).FirstOrDefaultAsync()
            : null;
        var (visitNo, usedOn) = await lab.PackageConsultationAsync(id);
        return Ok(new LabPackageConsultationStatus(true, visitNo, usedOn, order.PackageValidUntil, doctor));
    }

    [HttpPost("orders/{id:guid}/status")]
    public async Task<IActionResult> SetStatus(Guid id, SetLabOrderStatusRequest request)
    {
        await lab.UpdateOrderStatusAsync(id, request.Status);
        return NoContent();
    }

    /// <summary>
    /// Marks one ordered test as not reported, with a reason, and takes its
    /// charge off the order. The line stays on the order: the report prints it
    /// under "Not reported" so a patient holding the receipt can account for
    /// every test they paid for. Returns the amount that came off.
    /// </summary>
    [HttpPost("orders/{id:guid}/reports/{orderReportId:guid}/cancel")]
    public async Task<ActionResult<decimal>> CancelTest(Guid id, Guid orderReportId, CancelLabTestRequest request)
    {
        try
        {
            return Ok(await lab.CancelOrderReportAsync(orderReportId, request.Reason, User.Identity?.Name));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    /// <summary>
    /// Every row of the result-entry screen in one call, with the reference
    /// range matched to this patient whether or not a result has been saved.
    /// The screen used to fetch each panel's analytes on its own and had no
    /// range to show until after a save.
    /// </summary>
    [HttpGet("orders/{id:guid}/result-rows")]
    public async Task<ActionResult<List<PathologyLabService.LabResultRow>>> ResultRows(Guid id)
        => Ok(await lab.GetResultRowsAsync(id));

    // ── Results ────────────────────────────────────────────────────────────

    /// <summary>
    /// Saves every entered result on the order in one call.
    ///
    /// Blank values are dropped here rather than written — a panel is often
    /// half-run, and an empty string stored as a result would print as one.
    /// The reference range and the Low/Normal/High flag are **not** accepted
    /// from the client: the service matches the range against this patient's
    /// own gender and age and computes the flag from it. The range for a
    /// six-year-old girl is not the range for a grown man, and that is not a
    /// decision a browser gets to make.
    /// </summary>
    /// <summary>
    /// Saves one ordered test's results. A blank value clears that analyte
    /// rather than being skipped, so a wrongly entered result can be taken
    /// back and the test then cancelled.
    /// </summary>
    [HttpPost("orders/{id:guid}/reports/{orderReportId:guid}/results")]
    public async Task<ActionResult<SaveLabResultsResponse>> SaveTestResults(
        Guid id, Guid orderReportId, SaveLabResultsRequest request)
    {
        if (request.Results.Count == 0)
            return BadRequest("Nothing to save for this test.");

        var entries = request.Results
            .Select(r => new PathologyLabService.LabResultEntry(
                r.AnalyteId, r.AnalyteName, r.Units, (r.ResultValue ?? "").Trim(), r.ResultType))
            .ToList();

        int saved, cleared;
        bool summaryChanged;
        try
        {
            (saved, cleared, summaryChanged) = await lab.SaveTestAsync(
                orderReportId, entries, request.Summary, User.Identity?.Name, request.Reason);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }

        // Entering results moves the order along — but never backwards, and
        // never on a save that only cleared values. An order already Verified
        // or Completed stays where it is; a correction to one result must not
        // un-verify the rest.
        if (saved > 0)
        {
            var order = await lab.GetOrderAsync(id);
            if (order is { Status: LabOrderStatus.Ordered or LabOrderStatus.SampleCollected })
                await lab.UpdateOrderStatusAsync(id, LabOrderStatus.ResultEntered);
        }

        return Ok(new SaveLabResultsResponse(saved, cleared, summaryChanged));
    }

    /// <summary>
    /// Verifies every result and moves the order to Verified. Refused with
    /// nothing entered — verifying an empty order is the one action that
    /// would let a blank report print.
    /// </summary>
    [HttpPost("orders/{id:guid}/verify")]
    public async Task<IActionResult> Verify(Guid id)
    {
        try
        {
            await lab.VerifyOrderAsync(id, User.Identity?.Name ?? "Staff");
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
