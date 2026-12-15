using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;

namespace SivayaanHMS.Data;

/// <summary>A lab order line as assembled on screen, before it is persisted.</summary>
public class LabOrderLine
{
    public Guid? ReportId { get; set; }
    public string ReportName { get; set; } = string.Empty;
    public decimal Price { get; set; }
}

/// <summary>
/// The Pathology Lab module's data layer: the analyte and panel masters,
/// packages, order billing, and result entry with automatic flagging
/// against the matched reference range. Deliberately separate from
/// <see cref="DiagnosticsService"/> — see the design doc's own note on why.
/// </summary>
public class PathologyLabService(IDbContextFactory<AppDbContext> factory, IClock clock)
{
    // ── Analyte master ─────────────────────────────────────────────────────

    public async Task<List<LabAnalyte>> SearchAnalytesAsync(string? term, bool activeOnly = false)
    {
        await using var db = await factory.CreateDbContextAsync();
        var query = db.LabAnalytes.AsNoTracking().Where(a => !a.IsDeleted);

        if (activeOnly) query = query.Where(a => a.Active);
        if (!string.IsNullOrWhiteSpace(term))
        {
            var pattern = SearchText.Pattern(term);
            query = query.Where(a => EF.Functions.Like(a.Name.ToLower(), pattern) || EF.Functions.Like(a.Category.ToLower(), pattern));
        }

        return await query.OrderBy(a => a.Category).ThenBy(a => a.SequenceOrder).ThenBy(a => a.Name).ToListAsync();
    }

    public async Task<List<string>> GetAnalyteCategoriesAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.LabAnalytes.AsNoTracking().Where(a => !a.IsDeleted)
            .Select(a => a.Category).Distinct().OrderBy(c => c).ToListAsync();
    }

    public async Task SaveAnalyteAsync(LabAnalyte analyte)
    {
        if (string.IsNullOrWhiteSpace(analyte.Name))
            throw new InvalidOperationException("Analyte name is required.");

        await using var db = await factory.CreateDbContextAsync();
        var existing = analyte.Id == Guid.Empty ? null : await db.LabAnalytes.FirstOrDefaultAsync(a => a.Id == analyte.Id);

        if (existing is null)
        {
            if (analyte.Id == Guid.Empty) analyte.Id = Guid.NewGuid();
            db.LabAnalytes.Add(analyte);
        }
        else
        {
            existing.Name = analyte.Name.Trim();
            existing.Category = analyte.Category.Trim();
            existing.Units = analyte.Units.Trim();
            existing.Method = string.IsNullOrWhiteSpace(analyte.Method) ? null : analyte.Method.Trim();
            existing.ResultType = analyte.ResultType;
            existing.DecimalPlaces = analyte.DecimalPlaces;
            existing.SequenceOrder = analyte.SequenceOrder;
            existing.Active = analyte.Active;
        }

        await db.SaveChangesAsync();
    }

    /// <summary>Refuses once used in a report definition or actually
    /// resulted — same guard shape as <see cref="DiagnosticsService.DeleteTestAsync"/>.</summary>
    public async Task DeleteAnalyteAsync(Guid analyteId)
    {
        await using var db = await factory.CreateDbContextAsync();

        if (await db.LabReportAnalytes.AnyAsync(x => x.AnalyteId == analyteId))
            throw new InvalidOperationException(
                "This analyte is used in a report definition and cannot be deleted. Deactivate it instead.");
        if (await db.LabResults.AnyAsync(x => x.AnalyteId == analyteId))
            throw new InvalidOperationException(
                "This analyte already has results on file and cannot be deleted. Deactivate it instead.");

        var analyte = await db.LabAnalytes.FirstOrDefaultAsync(a => a.Id == analyteId);
        if (analyte is null) return;

        db.LabAnalytes.Remove(analyte);
        await db.SaveChangesAsync();
    }

    // ── Reference ranges ───────────────────────────────────────────────────

    public async Task<List<LabAnalyteReferenceRange>> GetReferenceRangesAsync(Guid analyteId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.LabAnalyteReferenceRanges.AsNoTracking()
            .Where(r => r.AnalyteId == analyteId).OrderBy(r => r.Label).ToListAsync();
    }

    public async Task SaveReferenceRangeAsync(LabAnalyteReferenceRange range)
    {
        await using var db = await factory.CreateDbContextAsync();

        // BaseEntity.Id defaults to a fresh random Guid, not Guid.Empty, so
        // "new or existing" is decided by whether that id is actually in
        // the database yet — not by whether it happens to equal Guid.Empty.
        var existing = await db.LabAnalyteReferenceRanges.FirstOrDefaultAsync(r => r.Id == range.Id);

        if (existing is null)
        {
            db.LabAnalyteReferenceRanges.Add(range);
        }
        else
        {
            existing.Gender = range.Gender;
            existing.MinAgeYears = range.MinAgeYears;
            existing.MaxAgeYears = range.MaxAgeYears;
            existing.LowValue = range.LowValue;
            existing.HighValue = range.HighValue;
            existing.TextRange = range.TextRange;
            existing.Label = range.Label;
        }

        await db.SaveChangesAsync();
    }

    public async Task DeleteReferenceRangeAsync(Guid rangeId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var range = await db.LabAnalyteReferenceRanges.FirstOrDefaultAsync(r => r.Id == rangeId);
        if (range is null) return;

        db.LabAnalyteReferenceRanges.Remove(range);
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// One analyte's standard phrases, in the order they are offered.
    /// </summary>
    /// <param name="orderId">
    /// The order the technician is typing into, when there is one. Given it,
    /// each phrase is marked as suggested or not from what has already been
    /// entered on that order - see <see cref="PhraseSuggested"/>. Omitted, as
    /// on the masters screen, nothing is suggested and every phrase comes back
    /// plainly.
    /// </param>
    public async Task<List<(LabResultPhrase Phrase, bool Suggested)>> GetPhrasesAsync(
        Guid analyteId, Guid? orderId = null)
    {
        await using var db = await factory.CreateDbContextAsync();

        var phrases = await db.LabResultPhrases.AsNoTracking()
            .Where(p => p.AnalyteId == analyteId && p.Active)
            .OrderBy(p => p.SequenceOrder).ThenBy(p => p.Text)
            .ToListAsync();

        if (orderId is not { } id || phrases.Count == 0)
            return phrases.Select(p => (p, false)).ToList();

        // Only the guide analytes actually referenced, and only from this
        // order: a phrase is suggested by this patient's numbers or not at all.
        var guides = phrases.Select(p => p.GuideAnalyteId).OfType<Guid>().Distinct().ToList();
        if (guides.Count == 0)
            return phrases.Select(p => (p, false)).ToList();

        var entered = await db.LabResults.AsNoTracking()
            .Where(r => r.OrderReport!.OrderId == id && !r.IsDeleted
                        && r.AnalyteId != null && guides.Contains(r.AnalyteId.Value))
            .Select(r => new { r.AnalyteId, r.ResultValue })
            .ToListAsync();

        var values = new Dictionary<Guid, decimal>();
        foreach (var e in entered)
            if (e.AnalyteId is { } aid && ParseResult(e.ResultValue) is { } value)
                values[aid] = value;

        return phrases
            .Select(p => (p, PhraseSuggested(p, p.GuideAnalyteId is { } g && values.TryGetValue(g, out var v) ? v : null)))
            .ToList();
    }

    /// <summary>
    /// Whether a phrase is the likely one for a guide value.
    ///
    /// False whenever there is nothing to go on - a phrase that names no guide
    /// analyte, or a guide the technician has not entered yet. Suggesting
    /// everything is the same as suggesting nothing, and a phrase wrongly
    /// marked is worse than one not marked, because a technician who learns to
    /// trust the mark stops reading the others.
    ///
    /// Bounds are inclusive, and either may be open: "below 8" is a real band
    /// on a laboratory's sheet.
    /// </summary>
    public static bool PhraseSuggested(LabResultPhrase phrase, decimal? guideValue)
    {
        if (phrase.GuideAnalyteId is null) return false;
        if (phrase.GuideLow is null && phrase.GuideHigh is null) return false;
        if (guideValue is not { } value) return false;

        return (phrase.GuideLow is not { } low || value >= low)
            && (phrase.GuideHigh is not { } high || value <= high);
    }

    /// <summary>
    /// A typed result as a number, or null when it is not one.
    ///
    /// An analyser reports "&lt; 148" below its detection limit and "&gt; 1000"
    /// above its range, and those are kept as typed elsewhere in this module.
    /// Here the bound is taken as the value: a haemoglobin of "&lt; 4" is a
    /// haemoglobin of 4 for the purpose of guessing what the red cells look
    /// like, which is near enough to pick a phrase by.
    /// </summary>
    public static decimal? ParseResult(string? value)
    {
        var text = (value ?? "").Trim().TrimStart('<', '>', '=').Trim();
        return decimal.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : null;
    }

    public async Task<LabResultPhrase> SavePhraseAsync(LabResultPhrase phrase)
    {
        if (string.IsNullOrWhiteSpace(phrase.Text))
            throw new InvalidOperationException("A phrase needs some text.");

        if (phrase.GuideLow is { } low && phrase.GuideHigh is { } high && low > high)
            throw new InvalidOperationException("The guide range starts above where it ends.");

        await using var db = await factory.CreateDbContextAsync();
        var existing = await db.LabResultPhrases.FirstOrDefaultAsync(p => p.Id == phrase.Id);

        if (existing is null)
        {
            phrase.Text = phrase.Text.Trim();
            db.LabResultPhrases.Add(phrase);
            await db.SaveChangesAsync();
            return phrase;
        }

        existing.Text = phrase.Text.Trim();
        existing.GuideAnalyteId = phrase.GuideAnalyteId;
        existing.GuideLow = phrase.GuideLow;
        existing.GuideHigh = phrase.GuideHigh;
        existing.SequenceOrder = phrase.SequenceOrder;
        existing.Active = phrase.Active;
        await db.SaveChangesAsync();
        return existing;
    }

    public async Task DeletePhraseAsync(Guid phraseId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var phrase = await db.LabResultPhrases.FirstOrDefaultAsync(p => p.Id == phraseId);
        if (phrase is null) return;

        db.LabResultPhrases.Remove(phrase);
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// The range that applies to one patient for one analyte, right now —
    /// the first row whose gender (if set) and age band (if set) both admit
    /// the patient. Not ordered by "most specific first"; a clinic with
    /// overlapping ranges for the same analyte should keep them
    /// non-overlapping in the first place.
    /// </summary>
    public async Task<LabAnalyteReferenceRange?> MatchReferenceRangeAsync(Guid analyteId, Gender gender, decimal ageYears)
    {
        await using var db = await factory.CreateDbContextAsync();
        var ranges = await db.LabAnalyteReferenceRanges.AsNoTracking()
            .Where(r => r.AnalyteId == analyteId).ToListAsync();

        return MatchRange(ranges, analyteId, gender, ageYears);
    }

    /// <summary>
    /// Picks an analyte's reference range for one patient out of ranges
    /// already in hand. One place: the result-entry screen, the save and the
    /// single-result save all have to agree on which range applies, or the
    /// range a technician reads is not the range their value is flagged
    /// against.
    /// </summary>
    public static LabAnalyteReferenceRange? MatchRange(
        IEnumerable<LabAnalyteReferenceRange> ranges, Guid analyteId, Gender gender, decimal ageYears) =>
        ranges.FirstOrDefault(r =>
            r.AnalyteId == analyteId &&
            (r.Gender is null || r.Gender == gender) &&
            (r.MinAgeYears is null || ageYears >= r.MinAgeYears) &&
            (r.MaxAgeYears is null || ageYears <= r.MaxAgeYears));

    /// <summary>
    /// The reference range as the screen and the report both show it. One
    /// place, because the lab counter now sees the range before saving and
    /// the saved result keeps its own frozen copy — if these two drifted, a
    /// technician would watch the range change under them on save.
    ///
    /// A plain hyphen, not an en dash. The desktop drew this with WPF and the
    /// system font; the web edition renders it into a PDF whose embedded font
    /// subset has no U+2013, so an en dash printed as a replacement character
    /// on the report itself — the same reason every document here writes
    /// "Rs." rather than the rupee sign.
    ///
    /// One-sided ranges ("< 200" for cholesterol, "> 40" for HDL) print and
    /// flag on their one side; they used to print nothing and never flag.
    /// Trailing zeros go: the column keeps two places, so 13 printed as 13.00.
    /// </summary>
    public static string RangeDisplay(LabAnalyteReferenceRange? range)
    {
        if (range is null) return "";
        if (!string.IsNullOrWhiteSpace(range.TextRange)) return range.TextRange;

        static string Show(decimal v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        return (range.LowValue, range.HighValue) switch
        {
            ({ } low, { } high) => $"{Show(low)} - {Show(high)}",
            ({ } low, null) => $"> {Show(low)}",
            (null, { } high) => $"< {Show(high)}",
            _ => "",
        };
    }

    // ── Report (panel) master ──────────────────────────────────────────────

    public async Task<List<LabReport>> SearchReportsAsync(string? term, bool activeOnly = false)
    {
        await using var db = await factory.CreateDbContextAsync();
        var query = db.LabReports.AsNoTracking().Where(r => !r.IsDeleted);

        if (activeOnly) query = query.Where(r => r.Active);
        if (!string.IsNullOrWhiteSpace(term))
            query = query.Where(r => EF.Functions.Like(r.Name.ToLower(), SearchText.Pattern(term)));

        return await query.OrderBy(r => r.SequenceOrder).ThenBy(r => r.Name).ToListAsync();
    }

    /// <summary>Active reports with no analytes, for Masters to point out: made before
    /// <see cref="SaveReportAsync"/> refused them.</summary>
    public async Task<List<Guid>> GetReportsWithoutAnalytesAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.LabReports.AsNoTracking()
            .Where(r => r.Active && !db.LabReportAnalytes.Any(x => x.ReportId == r.Id))
            .Select(r => r.Id)
            .ToListAsync();
    }

    public async Task<List<LabAnalyte>> GetReportAnalytesAsync(Guid reportId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.LabReportAnalytes.AsNoTracking()
            .Where(x => x.ReportId == reportId)
            .OrderBy(x => x.SequenceOrder)
            .Select(x => x.Analyte)
            .ToListAsync();
    }

    /// <summary>Saves the report header and replaces its analyte membership
    /// wholesale — the membership defines what the panel is, so there is
    /// nothing to preserve line-by-line the way a bill's own items must be.</summary>
    public async Task<LabReport> SaveReportAsync(LabReport report, IReadOnlyList<Guid> analyteIds)
    {
        if (string.IsNullOrWhiteSpace(report.Name))
            throw new InvalidOperationException("Report name is required.");
        // Ordered and billed, it would reach the results screen with no boxes to type in,
        // and the order could then never be verified. An inactive one cannot be ordered.
        if (report.Active && analyteIds.Count == 0)
            throw new InvalidOperationException(
                $"Add at least one analyte to {report.Name.Trim()}. Without one there is nowhere to enter its result.");

        await using var db = await factory.CreateDbContextAsync();
        var existing = report.Id == Guid.Empty ? null : await db.LabReports.FirstOrDefaultAsync(r => r.Id == report.Id);

        LabReport entity;
        if (existing is null)
        {
            entity = report;
            if (entity.Id == Guid.Empty) entity.Id = Guid.NewGuid();
            db.LabReports.Add(entity);
        }
        else
        {
            entity = existing;
            entity.Name = report.Name.Trim();
            entity.Category = report.Category.Trim();
            entity.Department = string.IsNullOrWhiteSpace(report.Department) ? null : report.Department.Trim();
            entity.Price = report.Price;
            entity.SequenceOrder = report.SequenceOrder;
            entity.Active = report.Active;

            db.LabReportAnalytes.RemoveRange(db.LabReportAnalytes.Where(x => x.ReportId == entity.Id));
        }

        var order = 0;
        foreach (var analyteId in analyteIds)
            db.LabReportAnalytes.Add(new LabReportAnalyte { ReportId = entity.Id, AnalyteId = analyteId, SequenceOrder = order++ });

        await db.SaveChangesAsync();
        return entity;
    }

    public async Task DeleteReportAsync(Guid reportId)
    {
        await using var db = await factory.CreateDbContextAsync();

        if (await db.LabOrderReports.AnyAsync(x => x.ReportId == reportId))
            throw new InvalidOperationException(
                "This report has already been ordered and cannot be deleted. Deactivate it instead.");
        if (await db.LabPackageReports.AnyAsync(x => x.ReportId == reportId))
            throw new InvalidOperationException(
                "This report is used in a package and cannot be deleted. Remove it from the package first.");

        var report = await db.LabReports.FirstOrDefaultAsync(r => r.Id == reportId);
        if (report is null) return;

        db.LabReportAnalytes.RemoveRange(db.LabReportAnalytes.Where(x => x.ReportId == reportId));
        db.LabReports.Remove(report);
        await db.SaveChangesAsync();
    }

    // ── Package master ─────────────────────────────────────────────────────

    public async Task<List<LabPackageMaster>> SearchPackagesAsync(string? term, bool activeOnly = false)
    {
        await using var db = await factory.CreateDbContextAsync();
        var query = db.LabPackageMasters.AsNoTracking().Where(p => !p.IsDeleted);

        if (activeOnly) query = query.Where(p => p.Active);
        if (!string.IsNullOrWhiteSpace(term))
            query = query.Where(p => EF.Functions.Like(p.Name.ToLower(), SearchText.Pattern(term)));

        return await query.OrderBy(p => p.Name).ToListAsync();
    }

    public async Task<List<LabReport>> GetPackageReportsAsync(Guid packageId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.LabPackageReports.AsNoTracking()
            .Where(x => x.PackageId == packageId).Select(x => x.Report).ToListAsync();
    }

    public async Task<LabPackageMaster> SavePackageAsync(LabPackageMaster package, IReadOnlyList<Guid> reportIds)
    {
        if (string.IsNullOrWhiteSpace(package.Name))
            throw new InvalidOperationException("Package name is required.");
        if (package.ValidDays < 0)
            throw new InvalidOperationException("Valid days cannot be negative.");
        if (!package.IncludesConsultation) package.ConsultationDoctorId = null;

        await using var db = await factory.CreateDbContextAsync();
        if (package.ConsultationDoctorId is { } doctorId && !await db.Doctors.AnyAsync(d => d.Id == doctorId))
            throw new InvalidOperationException("That doctor is no longer on the list.");

        var existing = package.Id == Guid.Empty ? null : await db.LabPackageMasters.FirstOrDefaultAsync(p => p.Id == package.Id);

        LabPackageMaster entity;
        if (existing is null)
        {
            entity = package;
            if (entity.Id == Guid.Empty) entity.Id = Guid.NewGuid();
            db.LabPackageMasters.Add(entity);
        }
        else
        {
            entity = existing;
            entity.Name = package.Name.Trim();
            entity.PackagePrice = package.PackagePrice;
            entity.Active = package.Active;
            entity.IncludesConsultation = package.IncludesConsultation;
            entity.ConsultationDoctorId = package.ConsultationDoctorId;
            entity.ValidDays = package.ValidDays;

            db.LabPackageReports.RemoveRange(db.LabPackageReports.Where(x => x.PackageId == entity.Id));
        }

        foreach (var reportId in reportIds)
            db.LabPackageReports.Add(new LabPackageReport { PackageId = entity.Id, ReportId = reportId });

        await db.SaveChangesAsync();
        return entity;
    }

    public async Task DeletePackageAsync(Guid packageId)
    {
        await using var db = await factory.CreateDbContextAsync();

        if (await db.LabOrders.AnyAsync(o => o.PackageId == packageId))
            throw new InvalidOperationException(
                "This package has already been ordered and cannot be deleted. Deactivate it instead.");

        var package = await db.LabPackageMasters.FirstOrDefaultAsync(p => p.Id == packageId);
        if (package is null) return;

        db.LabPackageReports.RemoveRange(db.LabPackageReports.Where(x => x.PackageId == packageId));
        db.LabPackageMasters.Remove(package);
        await db.SaveChangesAsync();
    }

    // ── Orders (billing) ───────────────────────────────────────────────────

    /// <param name="concession">The counter's concession, checked against the limit in Settings.
    /// Null keeps whatever the order carries unchecked - for callers inside the server only.</param>
    public async Task<LabOrder> SaveOrderAsync(LabOrder order, IReadOnlyList<LabOrderLine> lines, ConcessionGrant? concession = null)
    {
        if (lines.Count == 0) throw new InvalidOperationException("Add at least one report to the order.");

        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();

        var existing = order.Id == Guid.Empty
            ? null
            : await db.LabOrders.AsSplitQuery().Include(o => o.Reports).ThenInclude(r => r.Results).FirstOrDefaultAsync(o => o.Id == order.Id);

        LabOrder entity;
        var keptConcession = existing is null ? null
            : new ApprovedConcession(existing.Concession, existing.ConcessionReason, existing.ConcessionBy);
        var keptPackageDiscount = existing?.Discount ?? 0;

        // The package's consultation, copied when the package goes on the order
        // and kept as sold after that. Once a visit has used it, the package
        // cannot come off the order: the visit was free because of it.
        var packageChanged = existing is null || existing.PackageId != order.PackageId;
        if (existing is { PackageIncludesConsultation: true } && packageChanged
            && await ConsultationVisitAsync(db, existing.Id) is { } usedOn)
            throw new InvalidOperationException(
                $"This package's consultation has already been used on visit {usedOn}, so the package cannot be taken off this order.");

        LabPackageMaster? package = null;
        if (packageChanged && order.PackageId is { } packageId)
            package = await db.LabPackageMasters.AsNoTracking().FirstOrDefaultAsync(p => p.Id == packageId)
                ?? throw new InvalidOperationException("That package is no longer on the list. Apply it again.");

        if (existing is null)
        {
            entity = order;
            if (entity.Id == Guid.Empty) entity.Id = Guid.NewGuid();
            entity.OrderNo = await NumberService.NextAsync(db, NumberService.LabOrder);
            entity.Status = LabOrderStatus.Ordered;
            db.LabOrders.Add(entity);
        }
        else
        {
            if (existing.Status is LabOrderStatus.Verified or LabOrderStatus.Completed)
                throw new InvalidOperationException($"This order is {existing.Status} and can no longer be edited.");
            if (existing.DentalCaseId is not null)
                throw new InvalidOperationException("This order was placed from the Dentist screen and is billed on the dental case. The dentist changes or cancels it there.");
            if (existing.DiagnosticBillId is not null)
                throw new InvalidOperationException($"This order was billed at Diagnostics on {existing.DiagnosticBillNo}. Change its tests on that bill.");
            await IpLink.EnsureOpenAsync(db, existing.AdmissionId);

            entity = existing;
            entity.PatientId = order.PatientId;
            entity.PatientName = order.PatientName;
            entity.PatientNo = order.PatientNo;
            entity.PackageId = order.PackageId;
            entity.VisitId = order.VisitId;
            entity.ReferredBy = order.ReferredBy;
            entity.SpecimenId = order.SpecimenId;
            entity.CollectedOn = order.CollectedOn;
            entity.ReceivedOn = order.ReceivedOn;
            entity.PaymentMode = order.PaymentMode;
            entity.TransactionNo = order.TransactionNo;
            entity.Remarks = order.Remarks;
            entity.AdmissionId = order.AdmissionId;

            db.LabOrderReports.RemoveRange(existing.Reports);
            entity.Reports.Clear();
        }

        if (packageChanged)
        {
            entity.PackageName = package?.Name;
            entity.PackageIncludesConsultation = package?.IncludesConsultation ?? false;
            entity.PackageDoctorId = package is { IncludesConsultation: true } ? package.ConsultationDoctorId : null;
            entity.PackageValidUntil = package is { IncludesConsultation: true, ValidDays: > 0 }
                ? entity.OrderDate.Date.AddDays(package.ValidDays)
                : null;
        }

        decimal total = 0;
        foreach (var line in lines)
        {
            total += line.Price;
            db.LabOrderReports.Add(new LabOrderReport
            {
                OrderId = entity.Id, ReportId = line.ReportId, ReportName = line.ReportName, Price = line.Price, Amount = line.Price
            });
        }

        entity.TotalAmount = total;

        if (concession is not null)
        {
            // The package discount is worked out here, never taken from the counter: it is the
            // package's reports at their own prices less the package price. Kept as sold while
            // the package stays on the order. A concession is separate, and is what the limit caps.
            if (entity.PackageId is null)
                entity.Discount = 0;
            else if (package is not null)
            {
                var packageReports = await db.LabPackageReports.AsNoTracking()
                    .Where(r => r.PackageId == package.Id).Select(r => r.ReportId).ToListAsync();
                var listed = lines.Where(l => l.ReportId is { } id && packageReports.Contains(id)).Sum(l => l.Price);
                entity.Discount = Math.Max(0, listed - package.PackagePrice);
            }
            else
                entity.Discount = keptPackageDiscount;
            entity.Discount = Math.Min(entity.Discount, total);

            var approved = ConcessionRules.Check(concession, total - entity.Discount, keptConcession);
            entity.Concession = approved.Amount;
            entity.ConcessionReason = approved.Reason;
            entity.ConcessionBy = approved.By;
        }
        else if (existing is not null)
            entity.Discount = order.Discount;

        entity.FinalAmount = Math.Max(0, total - entity.Discount - entity.Concession);

        await db.SaveChangesAsync();
        await tx.CommitAsync();

        return entity;
    }

    /// <summary>The visit number that used this lab order's package consultation, or null while it is unused.</summary>
    private static Task<string?> ConsultationVisitAsync(AppDbContext db, Guid orderId) =>
        db.Visits.Where(v => v.PackageLabOrderId == orderId && v.Status != VisitStatus.Cancelled)
            .Select(v => v.VisitNo).FirstOrDefaultAsync();

    /// <summary>What a lab order's package consultation is doing: unused, or used on which visit and when.</summary>
    public async Task<(string? UsedOnVisit, DateTime? UsedOn)> PackageConsultationAsync(Guid orderId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var visit = await db.Visits.AsNoTracking()
            .Where(v => v.PackageLabOrderId == orderId && v.Status != VisitStatus.Cancelled)
            .Select(v => new { v.VisitNo, v.ScheduledOn }).FirstOrDefaultAsync();
        return (visit?.VisitNo, visit?.ScheduledOn);
    }

    public async Task<LabOrder?> GetOrderAsync(Guid orderId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.LabOrders.AsNoTracking()
            .AsSplitQuery().Include(o => o.Reports).ThenInclude(r => r.Results)
            .FirstOrDefaultAsync(o => o.Id == orderId);
    }

    public async Task<List<LabOrder>> GetOrdersByPatientAsync(Guid patientId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.LabOrders.AsNoTracking()
            .AsSplitQuery().Include(o => o.Reports).ThenInclude(r => r.Results)
            .Where(o => o.PatientId == patientId)
            .OrderByDescending(o => o.OrderDate)
            .ToListAsync();
    }

    public async Task<List<LabOrder>> SearchOrdersAsync(DateTime from, DateTime to)
    {
        await using var db = await factory.CreateDbContextAsync();
        var toExclusive = to.Date.AddDays(1);

        return await db.LabOrders.AsNoTracking()
            .AsSplitQuery().Include(o => o.Reports).ThenInclude(r => r.Results)
            .Where(o => o.OrderDate >= from.Date && o.OrderDate < toExclusive)
            .OrderByDescending(o => o.OrderDate)
            .ToListAsync();
    }

    /// <summary>
    /// Tests asked for elsewhere that the lab has not finished - by a doctor from their own
    /// screen, or billed at the Diagnostics desk: the lab's worklist, oldest first so nobody
    /// waits longest.
    /// </summary>
    public async Task<List<LabOrder>> GetRequestedOrdersAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.LabOrders.AsNoTracking()
            .Include(o => o.Reports)
            .Where(o => (o.RequestedByDoctorId != null || o.DiagnosticBillId != null)
                && (o.Status == LabOrderStatus.Ordered || o.Status == LabOrderStatus.SampleCollected || o.Status == LabOrderStatus.ResultEntered))
            .OrderBy(o => o.OrderDate)
            .ToListAsync();
    }

    public async Task UpdateOrderStatusAsync(Guid orderId, LabOrderStatus status)
    {
        await using var db = await factory.CreateDbContextAsync();
        var order = await db.LabOrders.FirstOrDefaultAsync(o => o.Id == orderId);
        if (order is null) return;

        order.Status = status;
        await DiagnosticsLabLink.AdvanceBillAsync(db, order);
        await db.SaveChangesAsync();
    }

    // ── Result entry ───────────────────────────────────────────────────────

    /// <summary>
    /// One analyte on one ordered panel, with everything the result-entry
    /// screen needs to show the row before anything is typed into it.
    /// </summary>
    public sealed record LabResultRow(
        Guid OrderReportId,
        string ReportName,
        bool Cancelled,
        Guid AnalyteId,
        string AnalyteName,
        string Units,
        LabResultType ResultType,
        string Value,
        string ReferenceRange,
        LabResultFlag? Flag,
        /// <summary>
        /// Whether this analyte has standard phrases to offer. Sent so the
        /// screen can show the button only where it leads somewhere - most
        /// descriptive analytes have none, and a button that usually opens an
        /// empty list is worse than no button.
        /// </summary>
        bool HasPhrases = false);

    /// <summary>
    /// Every row of an order's result-entry screen, in one pass.
    ///
    /// The reference range comes back whether or not a result has been saved,
    /// matched to this patient's gender and age. It used to arrive only on the
    /// saved result, so a technician worked down a long panel with nothing to
    /// check each value against and found out what was abnormal only after
    /// saving — on a 27-panel order, 88 values entered blind.
    ///
    /// Four queries whatever the order's size. The screen used to fetch each
    /// panel's analytes separately, which was 27 round trips on that order,
    /// each holding a pooled connection.
    /// </summary>
    public async Task<List<LabResultRow>> GetResultRowsAsync(Guid orderId)
    {
        await using var db = await factory.CreateDbContextAsync();

        var order = await db.LabOrders.AsNoTracking().AsSplitQuery()
            .Include(o => o.Reports).ThenInclude(r => r.Results)
            .FirstOrDefaultAsync(o => o.Id == orderId);
        if (order is null) return [];

        var patient = await db.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.Id == order.PatientId);

        var lines = order.Reports.Where(r => !r.IsDeleted && r.ReportId is not null).ToList();
        var reportIds = lines.Select(r => r.ReportId!.Value).Distinct().ToList();

        var membership = await db.LabReportAnalytes.AsNoTracking()
            .Where(x => reportIds.Contains(x.ReportId))
            .OrderBy(x => x.SequenceOrder)
            .Select(x => new { x.ReportId, x.SequenceOrder, x.Analyte })
            .ToListAsync();

        var analyteIds = membership.Select(x => x.Analyte.Id).Distinct().ToList();
        var ranges = await db.LabAnalyteReferenceRanges.AsNoTracking()
            .Where(r => analyteIds.Contains(r.AnalyteId))
            .ToListAsync();

        // Which analytes have phrases at all, in one query rather than one a
        // row - the ids, not the phrases, because the picker fetches those
        // only when it is opened.
        var withPhrases = (await db.LabResultPhrases.AsNoTracking()
            .Where(p => analyteIds.Contains(p.AnalyteId) && p.Active)
            .Select(p => p.AnalyteId)
            .Distinct()
            .ToListAsync()).ToHashSet();

        // Matched here rather than per analyte: the rows are already in hand,
        // and one round trip each would be the very thing this method exists
        // to stop.
        // A result entered before its analyte was taken off the report still prints, so it
        // stays on the screen where it can be seen and corrected.
        bool OffReport(LabOrderReport line, LabResult r) =>
            !r.IsDeleted && r.AnalyteId is { } id && !string.IsNullOrWhiteSpace(r.ResultValue)
            && !membership.Any(m => m.ReportId == line.ReportId!.Value && m.Analyte.Id == id);
        var offIds = lines.SelectMany(l => l.Results.Where(r => OffReport(l, r))).Select(r => r.AnalyteId!.Value).Distinct().ToList();
        var offTypes = offIds.Count == 0 ? [] : await db.LabAnalytes.AsNoTracking()
            .Where(a => offIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.ResultType);

        string RangeFor(Guid analyteId) => patient is null
            ? ""
            : RangeDisplay(MatchRange(ranges, analyteId, patient.Gender, patient.Age));

        var rows = new List<LabResultRow>();
        foreach (var line in lines)
        {
            foreach (var entry in membership.Where(m => m.ReportId == line.ReportId!.Value).OrderBy(m => m.SequenceOrder))
            {
                var saved = line.Results.FirstOrDefault(r => !r.IsDeleted && r.AnalyteId == entry.Analyte.Id);
                rows.Add(new LabResultRow(
                    line.Id, line.ReportName, line.IsCancelled,
                    entry.Analyte.Id, entry.Analyte.Name, entry.Analyte.Units, entry.Analyte.ResultType,
                    saved?.ResultValue ?? "",
                    // A saved result keeps the range it was filed against, so an
                    // edit to the master later does not rewrite history. Only an
                    // unsaved row asks the master what it says today.
                    saved is not null ? saved.ReferenceRangeDisplay : RangeFor(entry.Analyte.Id),
                    saved?.Flag,
                    withPhrases.Contains(entry.Analyte.Id)));
            }

            foreach (var off in line.Results.Where(r => OffReport(line, r)).OrderBy(r => r.AnalyteName))
                rows.Add(new LabResultRow(
                    line.Id, line.ReportName, line.IsCancelled, off.AnalyteId!.Value, off.AnalyteName, off.Units,
                    offTypes.GetValueOrDefault(off.AnalyteId.Value, LabResultType.Text),
                    off.ResultValue, off.ReferenceRangeDisplay, off.Flag));
        }

        return rows;
    }


    /// <summary>How far an analyser could pin a numeric result down.</summary>
    public enum NumericBound
    {
        /// <summary>A read value: 12.5.</summary>
        Exact,
        /// <summary>Below the analyser's detection limit: "< 148".</summary>
        Below,
        /// <summary>Above its linear range: "> 1000".</summary>
        Above,
    }

    /// <summary>A numeric result, with the bound the analyser could give it.</summary>
    public readonly record struct NumericResult(NumericBound Bound, decimal Value);

    /// <summary>
    /// Reads a numeric analyte's result. Takes a plain number, and a bounded
    /// one the instrument could not read past — "< 148" below its detection
    /// limit, "> 1000" above its linear range. Real reports carry these, so
    /// the result column has to take them; it used to refuse, because the box
    /// on screen was an HTML number input and would not hold the "<".
    ///
    /// "<=" and ">=" are accepted as typed on a plain keyboard, as well as
    /// the ≤ and ≥ a technician may paste in.
    ///
    /// Returns null when the text is not a number at all. The caller refuses
    /// that rather than storing it: free text in a numeric analyte makes its
    /// flag, its reference range and every report built on them meaningless.
    /// </summary>
    public static NumericResult? ParseNumeric(string? text)
    {
        var s = (text ?? string.Empty).Trim();
        if (s.Length == 0) return null;

        var bound = NumericBound.Exact;
        if (s[0] is '<' or '\u2264') { bound = NumericBound.Below; s = s[1..]; }
        else if (s[0] is '>' or '\u2265') { bound = NumericBound.Above; s = s[1..]; }
        if (bound != NumericBound.Exact && s.StartsWith('=')) s = s[1..];

        return decimal.TryParse(s.Trim(), System.Globalization.NumberStyles.Number,
                                System.Globalization.CultureInfo.InvariantCulture, out var value)
            ? new NumericResult(bound, value)
            : null;
    }

    /// <summary>
    /// Flags a numeric result against its reference range, and only where the
    /// comparison is certain. "< 148" against 211 - 911 is Low whatever the
    /// true value turns out to be, so it flags; "< 148" against 10 - 100
    /// could be either side, so it is left unflagged rather than guessed at.
    /// A clinician reading a flag has to be able to trust it.
    /// </summary>
    public static LabResultFlag FlagFor(NumericResult result, decimal? low, decimal? high) => result.Bound switch
    {
        NumericBound.Exact => result.Value < low ? LabResultFlag.Low
                            : result.Value > high ? LabResultFlag.High
                            : LabResultFlag.Normal,
        NumericBound.Below when low is { } l && result.Value <= l => LabResultFlag.Low,
        NumericBound.Above when high is { } h && result.Value >= h => LabResultFlag.High,
        _ => LabResultFlag.Normal,
    };


    /// <summary>
    /// Records or updates one analyte's result within an ordered panel.
    /// Computes <see cref="LabResult.Flag"/> automatically for a numeric
    /// result against the patient's matched reference range; a qualitative
    /// result's flag is left as given, since "Reactive" has no numeric
    /// range to compare against.
    /// </summary>
    /// <summary>One analyte's value, as the result-entry screen sends it.</summary>
    public sealed record LabResultEntry(
        Guid? AnalyteId, string AnalyteName, string Units, string ResultValue, LabResultType ResultType);

    /// <summary>
    /// A numeric analyte takes a number, bounded or not. Blank is fine - that
    /// is how a wrongly entered result is cleared - but free text is refused
    /// rather than stored, because nothing downstream could use it.
    /// </summary>
    private static void RequireNumberOrBlank(LabResultEntry entry)
    {
        if (entry.ResultType == LabResultType.Numeric
            && !string.IsNullOrWhiteSpace(entry.ResultValue)
            && ParseNumeric(entry.ResultValue) is null)
            throw new InvalidOperationException(
                $"{entry.AnalyteName} takes a number. Enter a value like 12.5, or \"< 148\" when the analyser could not read past its limit.");
    }

    /// <summary>
    /// Writes one analyte's value onto an ordered test, working out its
    /// reference range and flag from ranges already loaded. Shared by the
    /// single save and the per-test save so the two cannot compute a result
    /// differently - the same reason <see cref="RangeDisplay"/> is shared.
    /// Does not save: the caller owns the transaction.
    /// </summary>
    private LabResult ApplyResult(
        AppDbContext db, Guid orderReportId, List<LabResult> existing,
        Patient? patient, IReadOnlyList<LabAnalyteReferenceRange> ranges,
        LabResultEntry entry, string? by)
    {
        var rangeDisplay = "";
        var flag = LabResultFlag.Normal;

        if (entry.AnalyteId is { } id && patient is not null
            && MatchRange(ranges, id, patient.Gender, patient.Age) is { } range)
        {
            rangeDisplay = RangeDisplay(range);

            if (string.IsNullOrWhiteSpace(range.TextRange)
                && entry.ResultType == LabResultType.Numeric
                && ParseNumeric(entry.ResultValue) is { } numeric)
                flag = FlagFor(numeric, range.LowValue, range.HighValue);
        }

        // A result with no analyte behind it (a dentist's free-text line) has
        // nothing to match on, so it always lands as a new row.
        var row = entry.AnalyteId is null
            ? null
            : existing.FirstOrDefault(r => r.AnalyteId == entry.AnalyteId);

        if (row is null)
        {
            row = new LabResult
            {
                OrderReportId = orderReportId, AnalyteId = entry.AnalyteId,
                AnalyteName = entry.AnalyteName, Units = entry.Units,
            };
            db.LabResults.Add(row);
            existing.Add(row);
        }

        row.ResultValue = entry.ResultValue;
        row.ReferenceRangeDisplay = rangeDisplay;
        row.Flag = flag;
        row.EnteredOn = clock.Now;
        row.EnteredBy = by;
        return row;
    }

    public async Task<LabResult> SaveResultAsync(
        Guid orderReportId, Guid? analyteId, string analyteName, string units,
        string resultValue, LabResultType resultType, string? enteredBy)
    {
        var entry = new LabResultEntry(analyteId, analyteName, units, resultValue, resultType);
        RequireNumberOrBlank(entry);

        await using var db = await factory.CreateDbContextAsync();

        var orderReport = await db.LabOrderReports.Include(r => r.Order)
            .FirstOrDefaultAsync(r => r.Id == orderReportId);
        if (orderReport is null) throw new InvalidOperationException("That ordered report no longer exists.");

        var patient = await db.Patients.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == orderReport.Order.PatientId);
        var ranges = analyteId is { } id
            ? await db.LabAnalyteReferenceRanges.AsNoTracking().Where(r => r.AnalyteId == id).ToListAsync()
            : [];
        var existing = await db.LabResults.Where(r => r.OrderReportId == orderReportId).ToListAsync();

        var row = ApplyResult(db, orderReportId, existing, patient, ranges, entry, enteredBy);
        await db.SaveChangesAsync();
        return row;
    }

    /// <summary>
    /// Saves one ordered test's results together, in one transaction - the
    /// unit the lab counter actually works in. A panel used to be written an
    /// analyte at a time, each on its own connection and with no transaction,
    /// so a rejected row left the rest half-saved.
    ///
    /// A blank value CLEARS a stored result rather than being skipped. The
    /// bulk save dropped blanks before writing, which meant a saved result
    /// could never be taken back - and "clear the results before cancelling
    /// this test", which the screen and the guide both instruct, could not be
    /// carried out at all. Every guard downstream already reads a blank as
    /// unreported: the verify guard, the cancel guard and the report's
    /// NOT REPORTED block all test the value for blankness.
    ///
    /// Returns how many values were written and how many were cleared.
    /// </summary>
    /// <param name="reason">
    /// Why a report that has already been verified is being changed. Required
    /// once the order is Verified or Completed and the save actually changes
    /// something: that report has gone to the patient, so the correction is
    /// an amendment to a released record and is logged as one. Ignored before
    /// verification, where entering results is simply the job.
    /// </param>
    public async Task<(int Saved, int Cleared)> SaveReportResultsAsync(
        Guid orderReportId, IReadOnlyList<LabResultEntry> entries, string? by, string? reason = null)
    {
        var result = await SaveTestAsync(orderReportId, entries, summary: null, by, reason);
        return (result.Saved, result.Cleared);
    }

    /// <summary>What one test's save moved: values written, values cleared,
    /// and whether its summary changed.</summary>
    public sealed record TestSaveResult(int Saved, int Cleared, bool SummaryChanged);

    /// <summary>
    /// <see cref="SaveReportResultsAsync"/>, with the test's summary saved in
    /// the same transaction. <paramref name="summary"/> null leaves the stored
    /// summary as it is (an older screen that does not send one); blank clears
    /// it. Once the order is verified, a changed summary is an amendment to a
    /// released report just as a changed value is: it needs a reason and is
    /// logged.
    /// </summary>
    public async Task<TestSaveResult> SaveTestAsync(
        Guid orderReportId, IReadOnlyList<LabResultEntry> entries, string? summary, string? by, string? reason = null)
    {
        foreach (var entry in entries) RequireNumberOrBlank(entry);

        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();

        var orderReport = await db.LabOrderReports.Include(r => r.Order)
            .FirstOrDefaultAsync(r => r.Id == orderReportId)
            ?? throw new InvalidOperationException("That test is no longer on this order.");

        if (orderReport.IsCancelled)
            throw new InvalidOperationException(
                $"{orderReport.ReportName} was cancelled as not reported, so results cannot be entered against it.");

        // A value may only be written against the test it belongs to. The
        // screen sends one test at a time; anything else is a client out of
        // step with the order, and writing it would put a result on a panel
        // that never contained that analyte.
        if (orderReport.ReportId is { } reportId)
        {
            var onPanel = await db.LabReportAnalytes.AsNoTracking()
                .Where(x => x.ReportId == reportId).Select(x => x.AnalyteId).ToListAsync();
            // One already resulted here stays correctable after it leaves the report's master.
            onPanel.AddRange(await db.LabResults.AsNoTracking()
                .Where(r => r.OrderReportId == orderReportId && r.AnalyteId != null).Select(r => r.AnalyteId!.Value).ToListAsync());
            var stray = entries.FirstOrDefault(e => e.AnalyteId is { } a && !onPanel.Contains(a));
            if (stray is not null)
                throw new InvalidOperationException($"{stray.AnalyteName} is not part of {orderReport.ReportName}.");
        }

        var patient = await db.Patients.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == orderReport.Order.PatientId);
        var analyteIds = entries.Where(e => e.AnalyteId is not null).Select(e => e.AnalyteId!.Value).Distinct().ToList();
        var ranges = await db.LabAnalyteReferenceRanges.AsNoTracking()
            .Where(r => analyteIds.Contains(r.AnalyteId)).ToListAsync();
        var existing = await db.LabResults.Where(r => r.OrderReportId == orderReportId).ToListAsync();

        // What the stored values were before this save, so an amendment to a
        // released report can say what actually changed rather than just that
        // somebody pressed Save.
        var before = existing.Where(r => !r.IsDeleted)
            .ToDictionary(r => r.Id, r => r.ResultValue ?? "");

        foreach (var entry in entries)
            ApplyResult(db, orderReportId, existing, patient, ranges, entry, by);

        var order = orderReport.Order;
        var released = order.Status is LabOrderStatus.Verified or LabOrderStatus.Completed;

        // What this save actually moved. The screen sends every analyte on the
        // panel, most of them blank, and a blank analyte with no row yet is
        // written as a blank row - so counting what was *sent* reported "6
        // saved, 16 cleared" for a save that changed one value and cleared
        // nothing. Both the count the screen reports and the audit entry come
        // from here, so they cannot disagree.
        var changes = db.ChangeTracker.Entries<LabResult>()
            .Where(e => e.State is EntityState.Added or EntityState.Modified)
            .Select(e => new { e.State, Row = e.Entity })
            .Where(x => x.State == EntityState.Added
                ? !string.IsNullOrWhiteSpace(x.Row.ResultValue)
                : before.TryGetValue(x.Row.Id, out var was) && was != (x.Row.ResultValue ?? ""))
            .Select(x => x.Row)
            .ToList();

        // The summary, compared as it would be stored: trimmed, and blank as
        // none, so re-saving the same text is not counted as a change (nor,
        // on a verified report, asked to justify itself).
        var summaryChanged = false;
        if (summary is not null)
        {
            var newSummary = string.IsNullOrWhiteSpace(summary) ? null : summary.Trim();
            if ((orderReport.Notes ?? "") != (newSummary ?? ""))
            {
                orderReport.Notes = newSummary;
                summaryChanged = true;
            }
        }

        if (released)
        {
            if (changes.Count > 0 || summaryChanged)
            {
                // The report is already with the patient. Changing it is not
                // undoable, which is exactly what this clinic's audit rule is
                // for - the same reason-and-entry every cancellation writes.
                var why = AuditLog.RequireReason(reason, $"{orderReport.ReportName} is being changed after its report was verified");

                var parts = changes
                    .OrderBy(r => r.AnalyteName)
                    .Select(r => string.IsNullOrWhiteSpace(r.ResultValue)
                        ? $"{r.AnalyteName} cleared"
                        : $"{r.AnalyteName} = {r.ResultValue.Trim()}")
                    .ToList();
                if (summaryChanged)
                    parts.Add(orderReport.Notes is null ? "summary cleared" : "summary changed");

                AuditLog.Cancelled(db, clock.Now, by, "Pathology Lab",
                    $"Verified result amended — {string.Join(", ", parts)}",
                    order.Id, order.OrderNo, order.PatientId, order.PatientName, 0m, why);
            }
        }

        await db.SaveChangesAsync();
        await tx.CommitAsync();

        var saved = changes.Count(r => !string.IsNullOrWhiteSpace(r.ResultValue));
        return new TestSaveResult(saved, changes.Count - saved, summaryChanged);
    }

    // ── Test summaries ─────────────────────────────────────────────────────

    /// <summary>One test's ready summaries, in the order they are offered.</summary>
    public async Task<List<LabReportSummary>> GetSummariesAsync(Guid reportId, bool activeOnly = false)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.LabReportSummaries.AsNoTracking()
            .Where(s => s.ReportId == reportId && (!activeOnly || s.Active))
            .OrderBy(s => s.SequenceOrder).ThenBy(s => s.Text)
            .ToListAsync();
    }

    public async Task<LabReportSummary> SaveSummaryAsync(LabReportSummary summary)
    {
        if (string.IsNullOrWhiteSpace(summary.Text))
            throw new InvalidOperationException("A summary needs some text.");

        await using var db = await factory.CreateDbContextAsync();
        if (!await db.LabReports.AnyAsync(r => r.Id == summary.ReportId))
            throw new InvalidOperationException("That test is no longer in the master.");

        var existing = await db.LabReportSummaries.FirstOrDefaultAsync(s => s.Id == summary.Id);
        if (existing is null)
        {
            summary.Text = summary.Text.Trim();
            db.LabReportSummaries.Add(summary);
            await db.SaveChangesAsync();
            return summary;
        }

        // A summary stays on the test it was written for: a stale id from
        // another test's list is refused rather than quietly moved.
        if (existing.ReportId != summary.ReportId)
            throw new InvalidOperationException("That summary belongs to a different test.");

        existing.Text = summary.Text.Trim();
        existing.SequenceOrder = summary.SequenceOrder;
        existing.Active = summary.Active;
        await db.SaveChangesAsync();
        return existing;
    }

    /// <summary>Soft delete, so the catalogue script does not bring a starter
    /// summary back (it matches on text and counts a deleted row).</summary>
    public async Task DeleteSummaryAsync(Guid summaryId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var summary = await db.LabReportSummaries.FirstOrDefaultAsync(s => s.Id == summaryId);
        if (summary is null) return;

        summary.IsDeleted = true;
        await db.SaveChangesAsync();
    }

    /// <summary>One entered line, as the summary draft reads it.</summary>
    public sealed record DraftLine(
        string AnalyteName, string Value, string Units, LabResultType Type,
        LabAnalyteReferenceRange? Range, bool HasPhrases);

    /// <summary>
    /// Drafts a test's summary from the results on screen, for the counter to
    /// edit - the "Suggest" button. Uses the values as typed, saved or not,
    /// against this patient's own reference ranges.
    /// </summary>
    public async Task<string> DraftSummaryAsync(Guid orderReportId, IReadOnlyList<LabResultEntry> entries)
    {
        await using var db = await factory.CreateDbContextAsync();

        var orderReport = await db.LabOrderReports.AsNoTracking().Include(r => r.Order)
            .FirstOrDefaultAsync(r => r.Id == orderReportId)
            ?? throw new InvalidOperationException("That test is no longer on this order.");

        if (entries.All(e => string.IsNullOrWhiteSpace(e.ResultValue)))
            throw new InvalidOperationException(
                $"Enter the results for {orderReport.ReportName} first - the suggestion is written from them.");

        var patient = await db.Patients.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == orderReport.Order.PatientId);
        var analyteIds = entries.Where(e => e.AnalyteId is not null).Select(e => e.AnalyteId!.Value).Distinct().ToList();
        var ranges = await db.LabAnalyteReferenceRanges.AsNoTracking()
            .Where(r => analyteIds.Contains(r.AnalyteId)).ToListAsync();
        var withPhrases = (await db.LabResultPhrases.AsNoTracking()
            .Where(p => analyteIds.Contains(p.AnalyteId) && p.Active)
            .Select(p => p.AnalyteId).Distinct().ToListAsync()).ToHashSet();

        var lines = entries.Select(e => new DraftLine(
            e.AnalyteName, e.ResultValue ?? "", e.Units, e.ResultType,
            e.AnalyteId is { } id && patient is not null ? MatchRange(ranges, id, patient.Gender, patient.Age) : null,
            e.AnalyteId is { } a && withPhrases.Contains(a))).ToList();

        return DraftSummary(lines);
    }

    /// <summary>
    /// The draft summary for a test, from its entered lines. Factual only: it
    /// says which results sit outside this patient's reference range and by
    /// how much, never what that might mean - a diagnosis is the doctor's, and
    /// the counter edits the draft before it is saved.
    ///
    /// - A numeric result outside its range: "Hemoglobin is low (9.2 g/dL;
    ///   reference 13 - 17)." Flagged only where certain (<see cref="FlagFor"/>).
    /// - A worded result that differs from its expected wording: "Dengue NS1
    ///   Antigen: Positive (reference Negative)."
    /// - A reading the analyser could not pin down, which may or may not be
    ///   inside ("&lt; 148" against 10 - 100), is stated as it is, never called
    ///   normal.
    /// - The rest: "All parameters are within the reference range.", or "All
    ///   other parameters ..." after a finding. With a result still blank, or
    ///   a number that has no range, it claims only the results reported.
    /// - A worded analyte that has standard phrases (the peripheral smear) is
    ///   reported as "RBC: NORMOCYTIC NORMOCHROMIC RBCS." - the lab's own
    ///   sheet layout, with "Morphology" / "on Smear" dropped from the name.
    /// - A worded result with no range and no phrases (a blood group) is
    ///   listed as "ABO Blood Group: B." - there is nothing to compare it to.
    ///
    /// One finding per line. Blank results are skipped; an empty string comes
    /// back only when nothing is entered.
    /// </summary>
    public static string DraftSummary(IReadOnlyList<DraftLine> lines)
    {
        var findings = new List<string>();
        var smear = new List<string>();
        var listed = new List<string>();
        var inside = 0;
        // Something on the test that the draft cannot speak for.
        var partial = false;

        foreach (var line in lines)
        {
            var value = line.Value.Trim();
            if (value.Length == 0)
            {
                partial = true;
                continue;
            }

            if (line.Type != LabResultType.Numeric && line.HasPhrases)
            {
                smear.Add($"{ShortLabel(line.AnalyteName)}: {value}");
                continue;
            }

            var range = line.Range;
            if (line.Type == LabResultType.Numeric)
            {
                if (range is null || !string.IsNullOrWhiteSpace(range.TextRange)
                    || (range.LowValue is null && range.HighValue is null)
                    || ParseNumeric(value) is not { } numeric)
                {
                    partial = true;
                    continue;
                }

                var units = string.IsNullOrWhiteSpace(line.Units) ? "" : $" {line.Units.Trim()}";
                var flag = FlagFor(numeric, range.LowValue, range.HighValue);
                if (flag is LabResultFlag.Low or LabResultFlag.High)
                    findings.Add($"{line.AnalyteName} is {(flag == LabResultFlag.Low ? "low" : "high")} ({value}{units}; reference {RangeDisplay(range)}).");
                else if (CertainlyInside(numeric, range.LowValue, range.HighValue))
                    inside++;
                else
                    findings.Add($"{line.AnalyteName}: {value}{units} (reference {RangeDisplay(range)}).");
                continue;
            }

            if (range is not null && !string.IsNullOrWhiteSpace(range.TextRange))
            {
                if (SameWording(value, range.TextRange)) inside++;
                else findings.Add($"{line.AnalyteName}: {value} (reference {range.TextRange.Trim()}).");
                continue;
            }

            listed.Add($"{line.AnalyteName}: {value}{(value.EndsWith('.') ? "" : ".")}");
        }

        findings.AddRange(listed);
        findings.AddRange(smear);
        if (inside > 0)
            findings.Add((findings.Count > 0, partial) switch
            {
                (false, false) => "All parameters are within the reference range.",
                (true, false) => "All other parameters are within the reference range.",
                (false, true) => "The results reported are within the reference range.",
                (true, true) => "The other results reported are within the reference range.",
            });

        return string.Join("\n", findings);
    }

    /// <summary>
    /// Whether an unflagged result is known to be inside its range. An exact
    /// reading that was not flagged is; a bounded one only when the open side
    /// of the range covers it ("&lt; 5" against "&lt; 20").
    /// </summary>
    private static bool CertainlyInside(NumericResult result, decimal? low, decimal? high) => result.Bound switch
    {
        NumericBound.Exact => true,
        NumericBound.Below => low is null && high is { } h && result.Value <= h,
        _ => high is null && low is { } l && result.Value >= l,
    };

    /// <summary>"RBC Morphology" → "RBC", "Platelets on Smear" → "Platelets".</summary>
    private static string ShortLabel(string analyteName)
    {
        var name = analyteName.Trim();
        foreach (var suffix in new[] { " Morphology", " on Smear" })
            if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                return name[..^suffix.Length];
        return name;
    }

    /// <summary>"Negative" and "negative." read the same.</summary>
    private static bool SameWording(string a, string b) =>
        string.Equals(a.Trim().TrimEnd('.'), b.Trim().TrimEnd('.'), StringComparison.OrdinalIgnoreCase);

    // ── Cancelling a test ──────────────────────────────────────────────────

    /// <summary>
    /// Marks one ordered test as not reported — a haemolysed or insufficient
    /// sample, a failed run — with a reason, and takes its charge off the
    /// order. The line is kept, not deleted: the receipt already lists the
    /// test, so the printed report has to account for it rather than quietly
    /// drop it. Writes the cancellation <see cref="AuditEntry"/> in the same
    /// save, and returns the amount that actually came off.
    /// </summary>
    public async Task<decimal> CancelOrderReportAsync(Guid orderReportId, string? reason, string? by)
    {
        var why = AuditLog.RequireReason(reason, "this test is not being reported");

        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();

        var line = await db.LabOrderReports.Include(r => r.Order).Include(r => r.Results)
            .FirstOrDefaultAsync(r => r.Id == orderReportId)
            ?? throw new InvalidOperationException("That test is no longer on this order.");
        var order = line.Order;

        if (line.IsCancelled)
            throw new InvalidOperationException($"{line.ReportName} is already cancelled on this order.");
        if (order.DentalCaseId is not null)
            throw new InvalidOperationException("This order was placed from the Dentist screen and is billed on the dental case. The dentist changes or cancels it there.");
        if (order.Status is LabOrderStatus.Verified or LabOrderStatus.Completed)
            throw new InvalidOperationException($"This order is {order.Status} and its report has been released, so a test can no longer be cancelled on it.");
        if (line.Results.Any(r => !r.IsDeleted && !string.IsNullOrWhiteSpace(r.ResultValue)))
            throw new InvalidOperationException($"Results have already been entered for {line.ReportName}. Clear them before cancelling the test.");

        var now = clock.Now;
        line.CancelledOn = now;
        line.CancelledBy = by;
        line.CancelReason = why;

        // The charge comes off the same way a dentist's cancelled tests come off
        // the case: a test the lab did not run is not billed for. Discount and
        // concession are left as they were sold.
        var wasPayable = order.FinalAmount;
        order.TotalAmount = Math.Max(0, order.TotalAmount - line.Amount);
        order.FinalAmount = Math.Max(0, order.TotalAmount - order.Discount - order.Concession);
        // Billed at Diagnostics: the money is on that bill, and nothing comes off it here. The
        // desk can now take the test off the bill (a test not reported is allowed to go).
        var cameOff = order.DiagnosticBillId is null ? wasPayable - order.FinalAmount : 0;

        AuditLog.Cancelled(db, now, by, "Pathology Lab", "Lab test cancelled", line.Id,
            $"{order.OrderNo} · {line.ReportName}", order.PatientId, order.PatientName, cameOff, why);

        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return cameOff;
    }

    /// <summary>
    /// Verifies every result on an order and moves it to
    /// <see cref="LabOrderStatus.Verified"/> — a report does not print
    /// until this has happened.
    /// </summary>
    public async Task VerifyOrderAsync(Guid orderId, string verifiedBy)
    {
        await using var db = await factory.CreateDbContextAsync();

        var order = await db.LabOrders.AsSplitQuery().Include(o => o.Reports).ThenInclude(r => r.Results)
            .FirstOrDefaultAsync(o => o.Id == orderId);
        if (order is null) return;

        var results = order.Reports.SelectMany(r => r.Results).ToList();
        if (results.Count == 0)
            throw new InvalidOperationException("Enter at least one result before verifying this order.");

        // Nothing may be left unaccounted for on a released report: every test the
        // patient was billed for either has results or says why it was not reported.
        var silent = order.Reports
            .Where(r => !r.IsCancelled && !r.Results.Any(x => !x.IsDeleted && !string.IsNullOrWhiteSpace(x.ResultValue)))
            .Select(r => r.ReportName).Order().ToList();
        if (silent.Count > 0)
            throw new InvalidOperationException(
                $"Enter results for {string.Join(", ", silent)}, or cancel {(silent.Count == 1 ? "it" : "them")} with a reason, before verifying this order.");

        var now = clock.Now;
        foreach (var result in results)
        {
            result.VerifiedOn = now;
            result.VerifiedBy = verifiedBy;
        }

        order.Status = LabOrderStatus.Verified;
        await DiagnosticsLabLink.AdvanceBillAsync(db, order);
        await db.SaveChangesAsync();
    }
}
