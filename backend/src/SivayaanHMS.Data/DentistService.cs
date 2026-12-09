using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;

namespace SivayaanHMS.Data;

/// <summary>
/// The Dentist module's data layer: cases (one procedure or package, tracked
/// across however many sittings and payments it takes), the sittings and
/// replacement lines billed against them, and the four masters behind it all
/// — procedures (shared with Pediatrics via <see cref="ProcedureBillsService"/>),
/// replacements, anesthesia types, and packages.
/// </summary>
public class DentistService(IDbContextFactory<AppDbContext> factory, IClock clock)
{
    // ── Cases ──────────────────────────────────────────────────────────────

    /// <summary>One procedure to put on a case; a null price takes the master price. With no
    /// procedure it is an "Other" line: what was done is typed as <paramref name="Name"/> and
    /// the amount must be given.</summary>
    public record CaseProcedureLine(Guid? ProcedureId, string? Teeth, decimal? Price, string? Name = null);

    /// <summary>Opens a case against one or more procedures, or against a package - never
    /// both, never neither. A case started from a treatment plan passes the price the
    /// patient was quoted, which then stands instead of the master price.</summary>
    public async Task<DentalCase> OpenCaseAsync(
        DentalCase dentalCase, decimal? quotedPrice = null, IReadOnlyList<CaseProcedureLine>? procedures = null)
    {
        if (quotedPrice is < 0) throw new InvalidOperationException("A quoted price cannot be negative.");
        if (dentalCase.PatientId == Guid.Empty) throw new InvalidOperationException("Pick a patient before opening a case.");
        if (dentalCase.DoctorId == Guid.Empty) throw new InvalidOperationException("Pick a doctor before opening a case.");

        IReadOnlyList<CaseProcedureLine> lines = procedures is { Count: > 0 }
            ? procedures
            : dentalCase.ProcedureId is { } single ? [new CaseProcedureLine(single, dentalCase.ToothNumber, quotedPrice)] : [];
        var hasProcedure = lines.Count > 0;
        var hasPackage = dentalCase.PackageId is not null;
        if (hasProcedure == hasPackage)
            throw new InvalidOperationException("A case is opened against procedures or a package, not both.");

        await using var db = await factory.CreateDbContextAsync();

        var entity = new DentalCase
        {
            Id = dentalCase.Id == Guid.Empty ? Guid.NewGuid() : dentalCase.Id,
            PatientId = dentalCase.PatientId,
            PatientName = dentalCase.PatientName,
            ToothNumber = Trim(dentalCase.ToothNumber),
            DoctorId = dentalCase.DoctorId,
            Status = DentalCaseStatus.Planned,
            StartedOn = dentalCase.StartedOn == default ? clock.Now.Date : dentalCase.StartedOn,
            Notes = dentalCase.Notes,
        };

        if (hasProcedure)
        {
            var sequence = 0;
            foreach (var line in lines)
                entity.Procedures.Add(await NewProcedureLineAsync(db, entity.Id, line, ++sequence));
            ApplyProcedures(entity);
        }
        else
        {
            var package = await db.DentalPackageMasters.AsNoTracking().FirstOrDefaultAsync(p => p.Id == dentalCase.PackageId)
                ?? throw new InvalidOperationException("That package no longer exists.");
            entity.PackageId = package.Id;
            entity.PackageName = package.Name;
            entity.BaseCost = quotedPrice ?? package.PackagePrice;
        }

        db.DentalCases.Add(entity);
        await db.SaveChangesAsync();

        return entity;
    }

    /// <summary>Adds another procedure to a case still open - the root canal turns out to
    /// need a crown as well. The case total moves with it.</summary>
    public async Task<DentalCase> AddCaseProcedureAsync(Guid caseId, CaseProcedureLine line)
    {
        await using (var db = await factory.CreateDbContextAsync())
        {
            var dentalCase = await LoadEditableAsync(db, caseId);
            var next = dentalCase.Procedures.Where(p => !p.IsDeleted).Select(p => p.Sequence).DefaultIfEmpty(0).Max() + 1;
            var added = await NewProcedureLineAsync(db, dentalCase.Id, line, next);
            db.DentalCaseProcedures.Add(added); // EF puts it in dentalCase.Procedures as well
            ApplyProcedures(dentalCase);
            await db.SaveChangesAsync();
        }
        return (await GetCaseAsync(caseId))!;
    }

    /// <summary>Changes the teeth or the agreed price of one procedure on an open case.</summary>
    public async Task<DentalCase> UpdateCaseProcedureAsync(Guid caseId, Guid lineId, string? teeth, decimal price)
    {
        if (price < 0) throw new InvalidOperationException("A price cannot be negative.");
        await using (var db = await factory.CreateDbContextAsync())
        {
            var dentalCase = await LoadEditableAsync(db, caseId);
            var line = dentalCase.Procedures.FirstOrDefault(p => p.Id == lineId && !p.IsDeleted)
                ?? throw new InvalidOperationException("That procedure is no longer on the case.");
            line.Teeth = Trim(teeth);
            line.Price = price;
            ApplyProcedures(dentalCase);
            await db.SaveChangesAsync();
        }
        return (await GetCaseAsync(caseId))!;
    }

    /// <summary>Takes a procedure off an open case. The last one stays: cancel the case instead.</summary>
    /// <param name="cancelLabTests">Also cancel the case's lab tests the lab has not yet taken a
    /// sample for - when they were ordered for the procedure coming off.</param>
    public async Task<DentalCase> RemoveCaseProcedureAsync(Guid caseId, Guid lineId, bool cancelLabTests = false,
        string? reason = null, string? by = null)
    {
        var why = AuditLog.RequireReason(reason, "the procedure is coming off the case");
        await using (var db = await factory.CreateDbContextAsync())
        {
            var dentalCase = await LoadEditableAsync(db, caseId);
            var live = dentalCase.Procedures.Where(p => !p.IsDeleted).ToList();
            var line = live.FirstOrDefault(p => p.Id == lineId)
                ?? throw new InvalidOperationException("That procedure is no longer on the case.");
            if (live.Count == 1)
                throw new InvalidOperationException("A case needs at least one procedure - cancel the case instead.");
            line.IsDeleted = true;
            ApplyProcedures(dentalCase);
            var now = clock.Now;
            AuditLog.Cancelled(db, now, by, "Dentist", "Procedure taken off", line.Id,
                $"{line.ProcedureName}{(string.IsNullOrWhiteSpace(line.Teeth) ? "" : $" · {line.Teeth}")}",
                dentalCase.PatientId, dentalCase.PatientName, line.Price, why);
            if (cancelLabTests) await CancelPendingLabTestsAsync(db, caseId, why, by, now);
            await db.SaveChangesAsync();
        }
        return (await GetCaseAsync(caseId))!;
    }

    /// <summary>A procedure case still open, with its lines. A case from before cases held
    /// several procedures is given its one line here first, so adding a second keeps the first.</summary>
    private static async Task<DentalCase> LoadEditableAsync(AppDbContext db, Guid caseId)
    {
        var dentalCase = await db.DentalCases.Include(c => c.Procedures).FirstOrDefaultAsync(c => c.Id == caseId)
            ?? throw new InvalidOperationException("That case no longer exists.");
        if (dentalCase.Status is not (DentalCaseStatus.Planned or DentalCaseStatus.InProgress))
            throw new InvalidOperationException("This case is closed - reopen it to change its procedures.");
        if (dentalCase.PackageId is not null)
            throw new InvalidOperationException("A package case keeps the package's procedures.");

        if (!dentalCase.Procedures.Any(p => !p.IsDeleted) && !string.IsNullOrWhiteSpace(dentalCase.ProcedureName))
        {
            var first = new DentalCaseProcedure
            {
                DentalCaseId = dentalCase.Id, Sequence = 1, ProcedureId = dentalCase.ProcedureId,
                ProcedureName = dentalCase.ProcedureName!, Teeth = dentalCase.ToothNumber, Price = dentalCase.BaseCost,
            };
            db.DentalCaseProcedures.Add(first); // EF puts it in dentalCase.Procedures as well
        }
        return dentalCase;
    }

    private static async Task<DentalCaseProcedure> NewProcedureLineAsync(AppDbContext db, Guid caseId, CaseProcedureLine line, int sequence)
    {
        if (line.Price is < 0) throw new InvalidOperationException("A price cannot be negative.");
        if (line.ProcedureId is null)
        {
            // Other: something not in the procedure list, described and priced by hand.
            var name = Trim(line.Name) ?? throw new InvalidOperationException("Say what the other procedure is.");
            if (line.Price is null) throw new InvalidOperationException($"Enter the amount for {name}.");
            return new DentalCaseProcedure
            {
                DentalCaseId = caseId, Sequence = sequence, ProcedureId = null,
                ProcedureName = name.Length > 200 ? name[..200] : name, Teeth = Trim(line.Teeth), Price = line.Price.Value,
            };
        }
        var procedure = await db.Procedures.AsNoTracking().FirstOrDefaultAsync(p => p.Id == line.ProcedureId)
            ?? throw new InvalidOperationException("That procedure no longer exists.");
        return new DentalCaseProcedure
        {
            DentalCaseId = caseId, Sequence = sequence, ProcedureId = procedure.Id, ProcedureName = procedure.Name,
            Teeth = Trim(line.Teeth), Price = line.Price ?? procedure.Price,
        };
    }

    /// <summary>Keeps the case's own procedure, name, teeth and base cost in step with its lines.</summary>
    private static void ApplyProcedures(DentalCase dentalCase)
    {
        var live = dentalCase.Procedures.Where(p => !p.IsDeleted).OrderBy(p => p.Sequence).ToList();
        if (live.Count == 0) return;
        dentalCase.ProcedureId = live[0].ProcedureId;
        dentalCase.ProcedureName = string.Join(" + ", live.Select(p => p.ProcedureName));
        dentalCase.BaseCost = live.Sum(p => p.Price);
        var teeth = live.SelectMany(p => (p.Teeth ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Distinct().ToList();
        if (teeth.Count > 0) dentalCase.ToothNumber = string.Join(", ", teeth);
    }

    private static string? Trim(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <returns>How many lab test orders went with the case when it was cancelled.</returns>
    /// <param name="reason">Required to cancel: it goes on the case and into the audit log.</param>
    public async Task<int> UpdateCaseStatusAsync(Guid caseId, DentalCaseStatus status, string? reason = null, string? by = null)
    {
        await using var db = await factory.CreateDbContextAsync();
        var dentalCase = await db.DentalCases.AsSplitQuery()
            .Include(c => c.Procedures).Include(c => c.Sittings).Include(c => c.Replacements).Include(c => c.Payments)
            .FirstOrDefaultAsync(c => c.Id == caseId);
        if (dentalCase is null) return 0;

        // A cancelled case takes no payments, so tests still waiting for their sample go with
        // it, charge and all. Tests the lab has already started on stay - the work is done.
        var labTestsCancelled = 0;
        if (status == DentalCaseStatus.Cancelled && dentalCase.Status != DentalCaseStatus.Cancelled)
        {
            var why = AuditLog.RequireReason(reason, "the case is being cancelled");
            var now = clock.Now;
            // The tests first: their charges come off the case (and each gets its own entry),
            // so the case's entry carries only what is left and nothing is counted twice.
            labTestsCancelled = await CancelPendingLabTestsAsync(db, caseId, why, by, now);
            AuditLog.Cancelled(db, now, by, "Dentist", "Case cancelled", dentalCase.Id,
                $"{dentalCase.ProcedureName ?? dentalCase.PackageName}{(string.IsNullOrWhiteSpace(dentalCase.ToothNumber) ? "" : $" · {dentalCase.ToothNumber}")}",
                dentalCase.PatientId, dentalCase.PatientName, dentalCase.TotalCost, why);
            dentalCase.CancelReason = why;
            dentalCase.CancelledOn = now;
        }
        else if (status != DentalCaseStatus.Cancelled)
        {
            dentalCase.CancelReason = null;
            dentalCase.CancelledOn = null;
        }

        dentalCase.Status = status;
        // Reopening a case (back to Planned or In progress) takes its completion date away,
        // so the case sheet does not print a "Completed" date for a case still being worked on.
        dentalCase.CompletedOn = status == DentalCaseStatus.Completed ? clock.Now.Date : null;

        await db.SaveChangesAsync();
        return labTestsCancelled;
    }

    /// <summary>Cancels the case's lab tests the lab has not yet taken a sample for, and takes
    /// their charges off the case. Saved by the caller, with whatever else it is changing.</summary>
    private static async Task<int> CancelPendingLabTestsAsync(AppDbContext db, Guid caseId, string reason, string? by, DateTime now)
    {
        var pending = await db.LabOrders
            .Where(o => o.DentalCaseId == caseId && o.Status == LabOrderStatus.Ordered).ToListAsync();
        var lineIds = pending.Where(o => o.DentalChargeLineId != null).Select(o => o.DentalChargeLineId!.Value).ToList();
        var lines = await db.DentalCaseReplacements.Where(r => lineIds.Contains(r.Id)).ToListAsync();
        foreach (var line in lines) line.IsDeleted = true;
        foreach (var order in pending)
        {
            order.IsDeleted = true;
            order.CancelReason = reason;
            AuditLog.Cancelled(db, now, by, "Dentist", "Lab tests cancelled", order.Id, order.OrderNo,
                order.PatientId, order.PatientName, order.FinalAmount, reason);
        }
        return pending.Count;
    }

    public async Task<DentalCase?> GetCaseAsync(Guid caseId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.DentalCases.AsNoTracking()
            .AsSplitQuery()
            .Include(c => c.Procedures)
            .Include(c => c.Sittings)
            .Include(c => c.Replacements)
            .Include(c => c.Payments)
            .FirstOrDefaultAsync(c => c.Id == caseId);
    }

    public async Task<List<DentalCase>> GetCasesByPatientAsync(Guid patientId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.DentalCases.AsNoTracking()
            .AsSplitQuery().Include(c => c.Procedures).Include(c => c.Sittings).Include(c => c.Replacements).Include(c => c.Payments)
            .Where(c => c.PatientId == patientId)
            .OrderByDescending(c => c.StartedOn)
            .ToListAsync();
    }

    /// <summary>Every case still open — Planned or InProgress — for the
    /// Cases tab's default list.</summary>
    public async Task<List<DentalCase>> GetOpenCasesAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.DentalCases.AsNoTracking()
            .AsSplitQuery().Include(c => c.Procedures).Include(c => c.Sittings).Include(c => c.Replacements).Include(c => c.Payments)
            .Where(c => !c.IsDeleted && (c.Status == DentalCaseStatus.Planned || c.Status == DentalCaseStatus.InProgress))
            .OrderBy(c => c.StartedOn)
            .ToListAsync();
    }

    // ── Sittings ───────────────────────────────────────────────────────────

    /// <summary>Adds the next sitting to a case, numbering it in sequence,
    /// and moves the case to InProgress if it was still only Planned.</summary>
    public async Task<DentalSitting> AddSittingAsync(DentalSitting sitting)
    {
        await using var db = await factory.CreateDbContextAsync();

        var dentalCase = await db.DentalCases.Include(c => c.Sittings)
            .FirstOrDefaultAsync(c => c.Id == sitting.DentalCaseId);
        if (dentalCase is null) throw new InvalidOperationException("That case no longer exists.");

        if (dentalCase.Status is DentalCaseStatus.Completed or DentalCaseStatus.Cancelled)
            throw new InvalidOperationException($"This case is {dentalCase.Status} — no more sittings can be added.");

        var nextNumber = dentalCase.Sittings.Where(s => !s.IsDeleted).Select(s => s.SittingNumber).DefaultIfEmpty(0).Max() + 1;

        var entity = new DentalSitting
        {
            Id = sitting.Id == Guid.Empty ? Guid.NewGuid() : sitting.Id,
            DentalCaseId = sitting.DentalCaseId,
            SittingNumber = nextNumber,
            SittingDate = sitting.SittingDate == default ? clock.Now.Date : sitting.SittingDate,
            DoctorId = sitting.DoctorId == Guid.Empty ? dentalCase.DoctorId : sitting.DoctorId,
            WorkDone = sitting.WorkDone,
            AnesthesiaTypeId = sitting.AnesthesiaTypeId,
            AnesthesiaTypeName = sitting.AnesthesiaTypeName,
            AnesthesiaCost = sitting.AnesthesiaCost,
            NextSittingOn = sitting.NextSittingOn
        };

        db.DentalSittings.Add(entity);

        if (dentalCase.Status == DentalCaseStatus.Planned) dentalCase.Status = DentalCaseStatus.InProgress;

        await db.SaveChangesAsync();
        return entity;
    }

    // ── Replacements ───────────────────────────────────────────────────────

    public async Task<DentalCaseReplacement> AddReplacementAsync(Guid caseId, Guid? replacementId, string name, decimal unitCost, int quantity)
    {
        if (quantity <= 0) throw new InvalidOperationException("Quantity must be at least 1.");

        await using var db = await factory.CreateDbContextAsync();

        var dentalCase = await db.DentalCases.FirstOrDefaultAsync(c => c.Id == caseId);
        if (dentalCase is null) throw new InvalidOperationException("That case no longer exists.");
        if (dentalCase.Status is DentalCaseStatus.Completed or DentalCaseStatus.Cancelled)
            throw new InvalidOperationException($"This case is {dentalCase.Status} — no more replacements can be added.");

        var entity = new DentalCaseReplacement
        {
            DentalCaseId = caseId, ReplacementId = replacementId, Name = name,
            UnitCost = unitCost, Quantity = quantity, Amount = unitCost * quantity
        };

        db.DentalCaseReplacements.Add(entity);
        await db.SaveChangesAsync();
        return entity;
    }

    // ── Payments ───────────────────────────────────────────────────────────

    /// <summary>Records one payment against a case's running balance —
    /// never the whole bill in one shot. Allowed even once a case is
    /// Completed (a late payment is still a payment); refused once
    /// Cancelled.</summary>
    public async Task<DentalPayment> RecordPaymentAsync(DentalPayment payment)
    {
        if (payment.Amount <= 0) throw new InvalidOperationException("Enter an amount greater than zero.");

        await using var db = await factory.CreateDbContextAsync();

        var dentalCase = await db.DentalCases.FirstOrDefaultAsync(c => c.Id == payment.DentalCaseId);
        if (dentalCase is null) throw new InvalidOperationException("That case no longer exists.");
        if (dentalCase.Status == DentalCaseStatus.Cancelled)
            throw new InvalidOperationException("This case is cancelled — no further payment can be taken against it.");

        var entity = new DentalPayment
        {
            Id = payment.Id == Guid.Empty ? Guid.NewGuid() : payment.Id,
            DentalCaseId = payment.DentalCaseId,
            ReceiptNo = await NumberService.NextAsync(db, NumberService.DentalPayment),
            PaidOn = payment.PaidOn == default ? clock.Now : payment.PaidOn,
            Amount = payment.Amount,
            PaymentMode = payment.PaymentMode,
            TransactionNo = payment.TransactionNo
        };

        db.DentalPayments.Add(entity);
        await db.SaveChangesAsync();

        return entity;
    }

    /// <summary>
    /// Sets the concession on a case: one amount off the whole case, checked against the
    /// dental limit in Settings, with a reason. Setting it again replaces it; 0 removes it.
    /// It cannot take the case below what has already been paid - that would be a refund.
    /// </summary>
    public async Task<DentalCase> SetConcessionAsync(Guid caseId, ConcessionGrant concession)
    {
        await using var db = await factory.CreateDbContextAsync();

        var dentalCase = await db.DentalCases.AsSplitQuery()
            .Include(c => c.Sittings).Include(c => c.Replacements).Include(c => c.Payments)
            .FirstOrDefaultAsync(c => c.Id == caseId)
            ?? throw new InvalidOperationException("That case no longer exists.");
        if (dentalCase.Status == DentalCaseStatus.Cancelled)
            throw new InvalidOperationException("This case is cancelled - a concession cannot be given on it.");

        var approved = ConcessionRules.Check(concession, dentalCase.GrossCost,
            new ApprovedConcession(dentalCase.Concession, dentalCase.ConcessionReason, dentalCase.ConcessionBy));
        if (dentalCase.GrossCost - approved.Amount < dentalCase.AmountPaid)
            throw new InvalidOperationException(
                $"{dentalCase.AmountPaid:0.00} has already been paid on this case, so the concession can be at most {dentalCase.GrossCost - dentalCase.AmountPaid:0.00}.");

        dentalCase.Concession = approved.Amount;
        dentalCase.ConcessionReason = approved.Reason;
        dentalCase.ConcessionBy = approved.By;
        await db.SaveChangesAsync();
        return dentalCase;
    }

    /// <summary>Every payment recorded in a date range (inclusive), for the
    /// Dashboard's revenue split — a payment does not carry the patient's
    /// name itself, only its case does, so that is included.</summary>
    public async Task<List<DentalPayment>> SearchPaymentsAsync(DateTime from, DateTime to)
    {
        await using var db = await factory.CreateDbContextAsync();
        var toExclusive = to.Date.AddDays(1);

        return await db.DentalPayments.AsNoTracking().Include(p => p.DentalCase)
            .Where(p => p.PaidOn >= from.Date && p.PaidOn < toExclusive)
            .OrderByDescending(p => p.PaidOn)
            .ToListAsync();
    }

    // ── Replacement master ─────────────────────────────────────────────────

    public async Task<List<DentalReplacementMaster>> SearchReplacementsAsync(string? term, bool activeOnly = false)
    {
        await using var db = await factory.CreateDbContextAsync();
        var query = db.DentalReplacementMasters.AsNoTracking().Where(r => !r.IsDeleted);

        if (activeOnly) query = query.Where(r => r.Active);
        if (!string.IsNullOrWhiteSpace(term))
        {
            var pattern = SearchText.Pattern(term);
            query = query.Where(r => EF.Functions.Like(r.Name.ToLower(), pattern) || EF.Functions.Like(r.Category.ToLower(), pattern));
        }

        return await query.OrderBy(r => r.Category).ThenBy(r => r.Name).ToListAsync();
    }

    public async Task SaveReplacementAsync(DentalReplacementMaster replacement)
    {
        if (string.IsNullOrWhiteSpace(replacement.Name))
            throw new InvalidOperationException("Replacement name is required.");

        await using var db = await factory.CreateDbContextAsync();
        var existing = replacement.Id == Guid.Empty ? null : await db.DentalReplacementMasters.FirstOrDefaultAsync(r => r.Id == replacement.Id);

        if (existing is null)
        {
            if (replacement.Id == Guid.Empty) replacement.Id = Guid.NewGuid();
            db.DentalReplacementMasters.Add(replacement);
        }
        else
        {
            existing.Name = replacement.Name.Trim();
            existing.Category = replacement.Category.Trim();
            existing.UnitCost = replacement.UnitCost;
            existing.Active = replacement.Active;
        }

        await db.SaveChangesAsync();
    }

    public async Task DeleteReplacementAsync(Guid replacementId)
    {
        await using var db = await factory.CreateDbContextAsync();

        if (await db.DentalCaseReplacements.AnyAsync(r => r.ReplacementId == replacementId))
            throw new InvalidOperationException(
                "This replacement has already been billed on a case and cannot be deleted. Deactivate it instead.");

        var replacement = await db.DentalReplacementMasters.FirstOrDefaultAsync(r => r.Id == replacementId);
        if (replacement is null) return;

        db.DentalReplacementMasters.Remove(replacement);
        await db.SaveChangesAsync();
    }

    // ── Anesthesia type master ─────────────────────────────────────────────

    public async Task<List<AnesthesiaTypeMaster>> SearchAnesthesiaTypesAsync(bool activeOnly = false)
    {
        await using var db = await factory.CreateDbContextAsync();
        var query = db.AnesthesiaTypeMasters.AsNoTracking().Where(a => !a.IsDeleted);
        if (activeOnly) query = query.Where(a => a.Active);
        return await query.OrderBy(a => a.Name).ToListAsync();
    }

    public async Task SaveAnesthesiaTypeAsync(AnesthesiaTypeMaster type)
    {
        if (string.IsNullOrWhiteSpace(type.Name))
            throw new InvalidOperationException("Anesthesia type name is required.");

        await using var db = await factory.CreateDbContextAsync();
        var existing = type.Id == Guid.Empty ? null : await db.AnesthesiaTypeMasters.FirstOrDefaultAsync(a => a.Id == type.Id);

        if (existing is null)
        {
            if (type.Id == Guid.Empty) type.Id = Guid.NewGuid();
            db.AnesthesiaTypeMasters.Add(type);
        }
        else
        {
            existing.Name = type.Name.Trim();
            existing.DefaultCost = type.DefaultCost;
            existing.Active = type.Active;
        }

        await db.SaveChangesAsync();
    }

    // ── Package master ─────────────────────────────────────────────────────

    public async Task<List<DentalPackageMaster>> SearchPackagesAsync(string? term, bool activeOnly = false)
    {
        await using var db = await factory.CreateDbContextAsync();
        var query = db.DentalPackageMasters.AsNoTracking().Where(p => !p.IsDeleted);

        if (activeOnly) query = query.Where(p => p.Active);
        if (!string.IsNullOrWhiteSpace(term))
            query = query.Where(p => EF.Functions.Like(p.Name.ToLower(), SearchText.Pattern(term)));

        return await query.OrderBy(p => p.Name).ToListAsync();
    }

    public async Task<List<DentalPackageItem>> GetPackageItemsAsync(Guid packageId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.DentalPackageItems.AsNoTracking().Where(i => i.PackageId == packageId).ToListAsync();
    }

    /// <summary>Saves the package header and replaces its item breakdown
    /// wholesale — the breakdown is reference-only, never billed from
    /// directly, so there is nothing to preserve line-by-line the way a
    /// bill's own items must be.</summary>
    public async Task<DentalPackageMaster> SavePackageAsync(DentalPackageMaster package, IReadOnlyList<DentalPackageItem> items)
    {
        if (string.IsNullOrWhiteSpace(package.Name))
            throw new InvalidOperationException("Package name is required.");

        await using var db = await factory.CreateDbContextAsync();
        var existing = package.Id == Guid.Empty ? null : await db.DentalPackageMasters.FirstOrDefaultAsync(p => p.Id == package.Id);

        DentalPackageMaster entity;
        if (existing is null)
        {
            entity = package;
            if (entity.Id == Guid.Empty) entity.Id = Guid.NewGuid();
            db.DentalPackageMasters.Add(entity);
        }
        else
        {
            entity = existing;
            entity.Name = package.Name.Trim();
            entity.Description = package.Description;
            entity.PackagePrice = package.PackagePrice;
            entity.Active = package.Active;

            var oldItems = db.DentalPackageItems.Where(i => i.PackageId == entity.Id);
            db.DentalPackageItems.RemoveRange(oldItems);
        }

        foreach (var item in items)
            db.DentalPackageItems.Add(new DentalPackageItem
            {
                PackageId = entity.Id, ProcedureId = item.ProcedureId,
                ProcedureName = item.ProcedureName, Quantity = item.Quantity
            });

        await db.SaveChangesAsync();
        return entity;
    }

    public async Task DeletePackageAsync(Guid packageId)
    {
        await using var db = await factory.CreateDbContextAsync();

        if (await db.DentalCases.AnyAsync(c => c.PackageId == packageId))
            throw new InvalidOperationException(
                "This package has already been used to open a case and cannot be deleted. Deactivate it instead.");

        var package = await db.DentalPackageMasters.FirstOrDefaultAsync(p => p.Id == packageId);
        if (package is null) return;

        db.DentalPackageItems.RemoveRange(db.DentalPackageItems.Where(i => i.PackageId == packageId));
        db.DentalPackageMasters.Remove(package);
        await db.SaveChangesAsync();
    }
}
