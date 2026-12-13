using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;

namespace SivayaanHMS.Data;

/// <summary>A diagnostic bill line as assembled on screen, before it is persisted.</summary>
public class DiagnosticBillLine
{
    public Guid? TestId { get; set; }
    public string TestName { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public int Quantity { get; set; } = 1;
}

/// <summary>
/// Lab test master and diagnostic billing — the Diagnostics module's data
/// layer. Deliberately small next to <see cref="PharmacyService"/>: no
/// batches, no stock, no GST — a diagnostic bill is a patient, a list of
/// priced tests, and a status.
/// </summary>
public class DiagnosticsService(IDbContextFactory<AppDbContext> factory)
{
    // ── Test master ────────────────────────────────────────────────────────

    public async Task<List<DiagnosticTest>> SearchTestsAsync(string? term, bool activeOnly = false)
    {
        await using var db = await factory.CreateDbContextAsync();
        var query = db.DiagnosticTests.AsNoTracking().Where(t => !t.IsDeleted);

        if (activeOnly) query = query.Where(t => t.Active);
        if (!string.IsNullOrWhiteSpace(term))
        {
            // Case folded on both sides so "crp" finds "CRP"; see SearchText.
            var pattern = SearchText.Pattern(term);
            query = query.Where(t => EF.Functions.Like(t.Name.ToLower(), pattern) || EF.Functions.Like(t.Category.ToLower(), pattern));
        }

        return await query.OrderBy(t => t.Category).ThenBy(t => t.Name).ToListAsync();
    }

    /// <summary>Every category already in use, so the Test Master combo offers
    /// what staff have already typed as well as the built-in examples.</summary>
    public async Task<List<string>> GetCategoriesAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.DiagnosticTests.AsNoTracking().Where(t => !t.IsDeleted)
            .Select(t => t.Category).Distinct().OrderBy(c => c).ToListAsync();
    }

    public async Task SaveTestAsync(DiagnosticTest test)
    {
        if (string.IsNullOrWhiteSpace(test.Name))
            throw new InvalidOperationException("Test name is required.");

        await using var db = await factory.CreateDbContextAsync();
        var existing = test.Id == Guid.Empty ? null : await db.DiagnosticTests.FirstOrDefaultAsync(t => t.Id == test.Id);

        if (existing is null)
        {
            if (test.Id == Guid.Empty) test.Id = Guid.NewGuid();
            db.DiagnosticTests.Add(test);
        }
        else
        {
            existing.Name = test.Name.Trim();
            existing.Category = test.Category.Trim();
            existing.Price = test.Price;
            existing.Active = test.Active;
            existing.LabReportId = test.LabReportId;
        }

        await db.SaveChangesAsync();
    }

    public async Task SetActiveAsync(Guid testId, bool active)
    {
        await using var db = await factory.CreateDbContextAsync();
        var test = await db.DiagnosticTests.FirstOrDefaultAsync(t => t.Id == testId);
        if (test is null) return;

        test.Active = active;
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Deletes a test outright, but only if it has never been billed — one
    /// that has is left alone so <see cref="DeleteTestAsync"/> can never be
    /// the reason a past bill's line loses its test reference at the same
    /// moment it loses its price; the bill already carries both as its own
    /// denormalised copy regardless. Deactivate instead.
    /// </summary>
    public async Task DeleteTestAsync(Guid testId)
    {
        await using var db = await factory.CreateDbContextAsync();

        if (await db.DiagnosticBillItems.AnyAsync(i => i.TestId == testId))
            throw new InvalidOperationException(
                "This test has already been billed and cannot be deleted. Deactivate it instead.");

        var test = await db.DiagnosticTests.FirstOrDefaultAsync(t => t.Id == testId);
        if (test is null) return;

        if (await db.HealthPackageTests.Where(t => t.TestId == testId).Select(t => t.Package.Name).FirstOrDefaultAsync() is { } package)
            throw new InvalidOperationException(
                $"This test is part of {package}. Take it out of the package first, or deactivate the test instead.");

        db.DiagnosticTests.Remove(test);
        await db.SaveChangesAsync();
    }

    // ── Health packages ────────────────────────────────────────────────────

    /// <summary>Every package with its tests, by name. The master lists inactive
    /// ones too; the bill screen asks for active ones only.</summary>
    public async Task<List<HealthPackage>> GetPackagesAsync(bool activeOnly = false)
    {
        await using var db = await factory.CreateDbContextAsync();
        var query = db.HealthPackages.AsNoTracking().Include(p => p.Tests).AsQueryable();
        if (activeOnly) query = query.Where(p => p.Active);
        var packages = await query.OrderBy(p => p.Name).ToListAsync();
        foreach (var p in packages)
        {
            p.Tests = p.Tests.OrderBy(t => t.TestName).ToList();
            foreach (var t in p.Tests) t.Package = null!;   // no cycle in the JSON
        }
        return packages;
    }

    /// <summary>
    /// Adds a package, or updates one when its id names an existing row. The
    /// tests are replaced by <paramref name="testIds"/>, each read from the test
    /// master. Bills already raised keep the package as it was sold.
    /// </summary>
    public async Task<HealthPackage> SavePackageAsync(HealthPackage package, IReadOnlyCollection<Guid> testIds)
    {
        if (string.IsNullOrWhiteSpace(package.Name))
            throw new InvalidOperationException("Package name is required.");
        if (package.Price < 0)
            throw new InvalidOperationException("The package price cannot be negative.");
        if (package.ValidDays < 0)
            throw new InvalidOperationException("Valid days cannot be negative.");
        if (testIds.Count == 0 && !package.IncludesConsultation)
            throw new InvalidOperationException("Add at least one test, or include a consultation.");

        await using var db = await factory.CreateDbContextAsync();

        var ids = testIds.Distinct().ToList();
        var tests = await db.DiagnosticTests.AsNoTracking().Where(t => ids.Contains(t.Id)).ToListAsync();
        if (tests.Count != ids.Count)
            throw new InvalidOperationException("One of the tests is no longer in the test master. Pick the tests again.");

        if (package.IncludesConsultation && package.ConsultationDoctorId is { } doctorId
            && !await db.Doctors.AnyAsync(d => d.Id == doctorId))
            throw new InvalidOperationException("That doctor is no longer on the list.");

        var name = package.Name.Trim();
        if (await db.HealthPackages.AnyAsync(p => p.Id != package.Id && p.Name.ToLower() == name.ToLower()))
            throw new InvalidOperationException($"There is already a package called {name}.");

        var entity = package.Id == Guid.Empty ? null
            : await db.HealthPackages.Include(p => p.Tests).FirstOrDefaultAsync(p => p.Id == package.Id);
        if (entity is null)
        {
            entity = new HealthPackage { Id = package.Id == Guid.Empty ? Guid.NewGuid() : package.Id };
            db.HealthPackages.Add(entity);
        }
        else
        {
            db.HealthPackageTests.RemoveRange(entity.Tests);
            entity.Tests.Clear();
        }

        entity.Name = name;
        entity.Price = package.Price;
        entity.IncludesConsultation = package.IncludesConsultation;
        entity.ConsultationDoctorId = package.IncludesConsultation ? package.ConsultationDoctorId : null;
        entity.ValidDays = package.ValidDays;
        entity.Description = string.IsNullOrWhiteSpace(package.Description) ? null : package.Description.Trim();
        entity.Active = package.Active;

        foreach (var t in tests.OrderBy(t => t.Name))
            db.HealthPackageTests.Add(new HealthPackageTest { PackageId = entity.Id, TestId = t.Id, TestName = t.Name });

        await db.SaveChangesAsync();
        return (await GetPackagesAsync()).First(p => p.Id == entity.Id);
    }

    public async Task SetPackageActiveAsync(Guid packageId, bool active)
    {
        await using var db = await factory.CreateDbContextAsync();
        var package = await db.HealthPackages.FirstOrDefaultAsync(p => p.Id == packageId);
        if (package is null) return;
        package.Active = active;
        await db.SaveChangesAsync();
    }

    /// <summary>Refused once the package has been sold: deactivate it instead, so
    /// the bills that sold it still say what it was.</summary>
    public async Task DeletePackageAsync(Guid packageId)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (await db.DiagnosticBills.AnyAsync(b => b.PackageId == packageId))
            throw new InvalidOperationException("This package has already been sold and cannot be deleted. Deactivate it instead.");

        var package = await db.HealthPackages.Include(p => p.Tests).FirstOrDefaultAsync(p => p.Id == packageId);
        if (package is null) return;
        db.HealthPackageTests.RemoveRange(package.Tests);
        db.HealthPackages.Remove(package);
        await db.SaveChangesAsync();
    }

    /// <summary>The visit number that used this package bill's consultation, or null while it is unused.</summary>
    private static Task<string?> ConsultationVisitAsync(AppDbContext db, Guid billId) =>
        db.Visits.Where(v => v.PackageBillId == billId && v.Status != VisitStatus.Cancelled)
            .Select(v => v.VisitNo).FirstOrDefaultAsync();

    /// <summary>What a package bill's consultation is doing: unused (and until when), or used on which visit.</summary>
    public async Task<(string? UsedOnVisit, DateTime? UsedOn)> PackageConsultationAsync(Guid billId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var visit = await db.Visits.AsNoTracking()
            .Where(v => v.PackageBillId == billId && v.Status != VisitStatus.Cancelled)
            .Select(v => new { v.VisitNo, v.ScheduledOn }).FirstOrDefaultAsync();
        return (visit?.VisitNo, visit?.ScheduledOn);
    }

    // ── Billing ────────────────────────────────────────────────────────────

    /// <summary>
    /// Saves a diagnostic bill: totals are recomputed from the lines rather
    /// than trusted from the screen. A new bill gets the next DX number and
    /// starts life <see cref="DiagnosticBillStatus.Ordered"/>; an existing one
    /// keeps both, and is refused once it has reached
    /// <see cref="DiagnosticBillStatus.Completed"/> — editing it after that
    /// point is exactly what the status exists to prevent.
    /// </summary>
    /// <param name="lines">The tests billed on their own. A package's tests are not
    /// among them: the server adds those from the package.</param>
    /// <param name="packageId">The health package sold on this bill, if any. Its
    /// price is charged once and its tests are added as included lines.</param>
    /// <param name="concession">The counter's concession, checked against the limit in Settings.
    /// Null keeps the bill's Discount unchecked - for callers inside the server only.</param>
    /// <param name="sendToLab">The Pathology Lab is switched on: the bill's lab tests go on the
    /// lab's worklist (<see cref="DiagnosticsLabLink"/>).</param>
    public async Task<DiagnosticBill> SaveBillAsync(DiagnosticBill bill, IReadOnlyList<DiagnosticBillLine> lines, Guid? packageId = null,
        ConcessionGrant? concession = null, bool sendToLab = false)
    {
        if (lines.Count == 0 && packageId is null) throw new InvalidOperationException("Add at least one test or a package to the bill.");

        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();

        var existing = bill.Id == Guid.Empty
            ? null
            : await db.DiagnosticBills.Include(b => b.Items).FirstOrDefaultAsync(b => b.Id == bill.Id);
        var keptConcession = existing is null ? null
            : new ApprovedConcession(existing.Discount, existing.ConcessionReason, existing.ConcessionBy);

        // The package's lines as already billed, kept when the bill is saved
        // again with the same package: what was sold does not change because
        // the package master did.
        var keptPackageLines = existing is not null && existing.PackageId == packageId && packageId is not null
            ? existing.Items.Where(i => i.InPackage).Select(i => (i.TestId, i.TestName, i.Price)).ToList()
            : null;

        if (existing?.PackageId is { } soldPackage && soldPackage != packageId
            && await ConsultationVisitAsync(db, existing.Id) is { } usedBy)
            throw new InvalidOperationException(
                $"The consultation in {existing.PackageName} on this bill was used on visit {usedBy}, so the package cannot be removed or changed.");

        HealthPackage? package = null;
        if (packageId is { } pid && keptPackageLines is null)
        {
            package = await db.HealthPackages.AsNoTracking().Include(p => p.Tests).FirstOrDefaultAsync(p => p.Id == pid)
                ?? throw new InvalidOperationException("That package no longer exists.");
            if (!package.Active)
                throw new InvalidOperationException($"{package.Name} is inactive. Reactivate it under Diagnostics > Packages to sell it.");
        }

        DiagnosticBill entity;

        if (existing is null)
        {
            entity = bill;
            if (entity.Id == Guid.Empty) entity.Id = Guid.NewGuid();
            entity.BillNo = await NumberService.NextAsync(db, NumberService.DiagnosticBill);
            entity.Status = DiagnosticBillStatus.Ordered;
            db.DiagnosticBills.Add(entity);
        }
        else
        {
            if (existing.Status == DiagnosticBillStatus.Completed)
                throw new InvalidOperationException("This bill is Completed and can no longer be edited.");
            await IpLink.EnsureOpenAsync(db, existing.AdmissionId);

            entity = existing;
            entity.PatientId = bill.PatientId;
            entity.PatientName = bill.PatientName;
            entity.PatientNo = bill.PatientNo;
            entity.PaymentMode = bill.PaymentMode;
            entity.TransactionNo = bill.TransactionNo;
            entity.Discount = bill.Discount;
            entity.Remarks = bill.Remarks;
            entity.VisitId = bill.VisitId;
            entity.ReferredBy = bill.ReferredBy;
            entity.AdmissionId = bill.AdmissionId;

            db.DiagnosticBillItems.RemoveRange(entity.Items);
            entity.Items.Clear();
        }

        // The package: copied onto the bill when first sold, kept as sold after that.
        if (package is not null)
        {
            entity.PackageId = package.Id;
            entity.PackageName = package.Name;
            entity.PackagePrice = package.Price;
            entity.PackageIncludesConsultation = package.IncludesConsultation;
            entity.PackageDoctorId = package.IncludesConsultation ? package.ConsultationDoctorId : null;
            entity.PackageValidUntil = package.IncludesConsultation && package.ValidDays > 0
                ? entity.BillDate.Date.AddDays(package.ValidDays)
                : null;
        }
        else if (packageId is null)
        {
            entity.PackageId = null;
            entity.PackageName = null;
            entity.PackagePrice = 0;
            entity.PackageIncludesConsultation = false;
            entity.PackageDoctorId = null;
            entity.PackageValidUntil = null;
        }

        var packageLines = keptPackageLines
            ?? package?.Tests.Select(t => ((Guid?)t.TestId, t.TestName, 0m)).ToList()
            ?? [];
        if (package is not null)
        {
            // The list price of each included test, for reference on the bill.
            var ids = package.Tests.Select(t => t.TestId).ToList();
            var prices = await db.DiagnosticTests.AsNoTracking().Where(t => ids.Contains(t.Id))
                .ToDictionaryAsync(t => t.Id, t => t.Price);
            packageLines = packageLines.Select(l => (l.Item1, l.Item2, l.Item1 is { } id ? prices.GetValueOrDefault(id) : 0m)).ToList();
        }

        var items = new List<DiagnosticBillItem>();
        foreach (var (testId, testName, price) in packageLines)
            items.Add(new DiagnosticBillItem
            {
                BillId = entity.Id,
                TestId = testId,
                TestName = testName,
                Price = price,
                Quantity = 1,
                Amount = 0,
                InPackage = true
            });

        var inPackage = packageLines.Where(l => l.Item1 is not null).Select(l => l.Item1!.Value).ToHashSet();
        decimal total = entity.PackageId is null ? 0 : entity.PackagePrice;
        foreach (var line in lines)
        {
            // Already included in the package: not charged a second time.
            if (line.TestId is { } tid && inPackage.Contains(tid)) continue;

            if (line.Quantity <= 0)
                throw new InvalidOperationException($"Quantity must be at least 1 for {line.TestName}.");
            if (line.Price < 0)
                throw new InvalidOperationException($"The price of {line.TestName} cannot be negative.");

            var amount = line.Price * line.Quantity;
            total += amount;

            items.Add(new DiagnosticBillItem
            {
                BillId = entity.Id,
                TestId = line.TestId,
                TestName = line.TestName,
                Price = line.Price,
                Quantity = line.Quantity,
                Amount = amount
            });
        }

        entity.TotalAmount = total;
        if (concession is not null)
        {
            var approved = ConcessionRules.Check(concession, total, keptConcession);
            entity.Discount = approved.Amount;
            entity.ConcessionReason = approved.Reason;
            entity.ConcessionBy = approved.By;
        }
        entity.FinalAmount = Math.Max(0, total - entity.Discount);
        db.DiagnosticBillItems.AddRange(items);

        await DiagnosticsLabLink.SyncAsync(db, entity, items, sendToLab);

        await db.SaveChangesAsync();
        await tx.CommitAsync();

        return entity;
    }

    /// <summary>The lab order a bill's tests went to, if the clinic's Pathology Lab runs any of them.</summary>
    public async Task<LabOrder?> GetLabOrderForBillAsync(Guid billId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.LabOrders.AsNoTracking().Include(o => o.Reports)
            .FirstOrDefaultAsync(o => o.DiagnosticBillId == billId);
    }

    /// <summary>Moves a bill along the lab workflow.</summary>
    public async Task UpdateStatusAsync(Guid billId, DiagnosticBillStatus status)
    {
        await using var db = await factory.CreateDbContextAsync();
        var bill = await db.DiagnosticBills.FirstOrDefaultAsync(b => b.Id == billId);
        if (bill is null) return;

        bill.Status = status;
        await db.SaveChangesAsync();
    }

    /// <summary>Refuses once Completed — the same rule <see cref="SaveBillAsync"/>
    /// enforces for edits.</summary>
    public async Task DeleteBillAsync(Guid billId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var bill = await db.DiagnosticBills.FirstOrDefaultAsync(b => b.Id == billId);
        if (bill is null) return;

        if (bill.Status == DiagnosticBillStatus.Completed)
            throw new InvalidOperationException("This bill is Completed and can no longer be deleted.");
        if (await ConsultationVisitAsync(db, bill.Id) is { } usedBy)
            throw new InvalidOperationException(
                $"The consultation in {bill.PackageName} on this bill was used on visit {usedBy}, so the bill cannot be deleted.");
        await IpLink.EnsureOpenAsync(db, bill.AdmissionId);
        await DiagnosticsLabLink.ReleaseAsync(db, bill);

        db.DiagnosticBills.Remove(bill);
        await db.SaveChangesAsync();
    }

    public async Task<DiagnosticBill?> GetBillAsync(Guid billId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.DiagnosticBills.AsNoTracking().Include(b => b.Items).FirstOrDefaultAsync(b => b.Id == billId);
    }

    /// <summary>Every diagnostic bill for a patient, newest first.</summary>
    public async Task<List<DiagnosticBill>> GetBillsByPatientAsync(Guid patientId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.DiagnosticBills.AsNoTracking().Include(b => b.Items)
            .Where(b => b.PatientId == patientId)
            .OrderByDescending(b => b.BillDate)
            .ToListAsync();
    }

    /// <summary>
    /// The day's OPD visits that requested tests during consultation and have
    /// not yet been turned into a bill — what "Load diagnostic tests" on the
    /// Billing tab picks from. The diagnostics equivalent of
    /// <c>PharmacyService</c>'s "today's OPD prescription" list at the counter.
    /// </summary>
    public async Task<List<Visit>> GetVisitsWithPendingRequestsAsync(DateTime date)
    {
        await using var db = await factory.CreateDbContextAsync();
        var from = date.Date;
        var to = from.AddDays(1);

        var billedVisitIds = db.DiagnosticBills.Where(b => b.VisitId != null).Select(b => b.VisitId!.Value);

        return await db.Visits
            .AsNoTracking()
            .Include(v => v.Patient)
            .Include(v => v.DiagnosticRequests)
            .Where(v => !v.IsDeleted && v.ScheduledOn >= from && v.ScheduledOn < to
                     && v.DiagnosticRequests.Any(r => !r.IsDeleted)
                     && !billedVisitIds.Contains(v.Id))
            .OrderBy(v => v.CreatedAt)
            .ToListAsync();
    }

    // ── Reports ────────────────────────────────────────────────────────────

    /// <summary>Bills and revenue per day over [from, to] inclusive, summed in
    /// the database — the Reports "revenue by day" grid, which wants two
    /// numbers a day, not the period's bills.</summary>
    public async Task<List<(DateTime Day, int Bills, decimal Amount)>> GetRevenueByDayAsync(DateTime from, DateTime to)
    {
        await using var db = await factory.CreateDbContextAsync();
        var start = from.Date;
        var end = to.Date.AddDays(1);

        var rows = await db.DiagnosticBills.AsNoTracking()
            .Where(b => !b.IsDeleted && b.BillDate >= start && b.BillDate < end)
            .GroupBy(b => b.BillDate.Date)
            .Select(g => new { Day = g.Key, Bills = g.Count(), Amount = g.Sum(b => b.FinalAmount) })
            .OrderByDescending(g => g.Day)
            .ToListAsync();

        return rows.Select(r => (r.Day, r.Bills, r.Amount)).ToList();
    }

    /// <summary>The most frequently ordered tests over [from, to], counted in
    /// the database. Grouping the period's bill items in memory meant loading
    /// every one of them to rank fifteen rows.</summary>
    public async Task<List<(string Test, int Times, decimal Amount)>> GetTopTestsAsync(DateTime from, DateTime to, int take = 15)
    {
        await using var db = await factory.CreateDbContextAsync();
        var start = from.Date;
        var end = to.Date.AddDays(1);

        var rows = await db.DiagnosticBillItems.AsNoTracking()
            .Where(i => !i.IsDeleted && i.Bill.BillDate >= start && i.Bill.BillDate < end)
            .GroupBy(i => i.TestName)
            .Select(g => new { Test = g.Key, Times = g.Sum(i => i.Quantity), Amount = g.Sum(i => i.Amount) })
            .OrderByDescending(g => g.Times)
            .Take(take)
            .ToListAsync();

        return rows.Select(r => (r.Test, r.Times, r.Amount)).ToList();
    }

    /// <summary>Diagnostic revenue per day over [from, to] inclusive, summed
    /// in the database — for the dashboard trend, which wants the figures. Bills on an IP bill are
    /// left out: their money arrives as IP payments.</summary>
    public async Task<Dictionary<DateTime, decimal>> GetDailyRevenueAsync(DateTime from, DateTime to)
    {
        await using var db = await factory.CreateDbContextAsync();
        var start = from.Date;
        var end = to.Date.AddDays(1);

        var rows = await db.DiagnosticBills.AsNoTracking()
            .Where(b => !b.IsDeleted && b.BillDate >= start && b.BillDate < end && b.AdmissionId == null)
            .GroupBy(b => b.BillDate.Date)
            .Select(g => new { Day = g.Key, Amount = g.Sum(b => b.FinalAmount) })
            .ToListAsync();

        return rows.ToDictionary(r => r.Day, r => r.Amount);
    }

    /// <summary>Every bill raised in a date range (inclusive), for Reports.</summary>
    public async Task<List<DiagnosticBill>> SearchBillsAsync(DateTime from, DateTime to)
    {
        await using var db = await factory.CreateDbContextAsync();
        var toExclusive = to.Date.AddDays(1);

        return await db.DiagnosticBills.AsNoTracking().Include(b => b.Items)
            .Where(b => b.BillDate >= from.Date && b.BillDate < toExclusive)
            .OrderByDescending(b => b.BillDate)
            .ToListAsync();
    }
}
