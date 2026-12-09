using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;

namespace SivayaanHMS.Data;

/// <summary>A dental case with balance due, with the patient's phone to call about it.</summary>
public sealed record DentalDueRow(DentalCase Case, string Phone, string DoctorName);

/// <summary>The next sitting a case is waiting for - the date the last sitting set.</summary>
public sealed record DentalSittingDueRow(DentalCase Case, DentalSitting LastSitting, string Phone, string DoctorName);

/// <summary>One dental payment with what it was for and which doctor's case it was.</summary>
public sealed record DentalTakingRow(DentalPayment Payment, string PatientName, string Against, string DoctorName);

/// <summary>
/// The dental records around the cases: the tooth chart, the medical alerts, treatment plans
/// (estimates), work sent to outside labs, and the clinic's own X-rays. Cases, sittings and
/// payments stay in <see cref="DentistService"/>.
/// </summary>
public class DentalRecordsService(IDbContextFactory<AppDbContext> factory, DentistService dentist, IClock clock)
{
    /// <summary>The conditions the medical alert offers - a fixed list, so the alert on the
    /// case reads the same for every doctor.</summary>
    public static readonly IReadOnlyList<string> MedicalConditions =
    [
        "Diabetes", "Hypertension", "HeartDisease", "BloodThinners", "BleedingDisorder",
        "Asthma", "Epilepsy", "Pregnancy", "Thyroid", "KidneyDisease", "Hepatitis",
        "HivPositive", "Bisphosphonates", "Smoker",
    ];

    /// <summary>FDI numbering: quadrants 1-4 hold permanent teeth 1-8, 5-8 milk teeth 1-5.</summary>
    public static bool IsTooth(string? tooth)
    {
        if (tooth is not { Length: 2 } || !char.IsAsciiDigit(tooth[0]) || !char.IsAsciiDigit(tooth[1])) return false;
        var quadrant = tooth[0] - '0';
        var number = tooth[1] - '0';
        return quadrant switch
        {
            >= 1 and <= 4 => number is >= 1 and <= 8,
            >= 5 and <= 8 => number is >= 1 and <= 5,
            _ => false,
        };
    }

    /// <summary>"36, 37" from whatever was typed or picked - a comma list of valid teeth,
    /// in chart order. Anything that is not a tooth number is refused rather than kept.</summary>
    public static string? NormaliseTeeth(string? teeth)
    {
        if (string.IsNullOrWhiteSpace(teeth)) return null;
        var parts = teeth.Split([',', ' ', ';', '/'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var p in parts)
            if (!IsTooth(p)) throw new InvalidOperationException($"\"{p}\" is not a tooth number (FDI: 11-48, milk teeth 51-85).");
        return string.Join(", ", parts.Distinct().OrderBy(p => p, StringComparer.Ordinal));
    }

    // ── Tooth chart ─────────────────────────────────────────────────────────

    public async Task<List<DentalToothRecord>> GetChartAsync(Guid patientId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.DentalToothRecords.AsNoTracking()
            .Where(t => t.PatientId == patientId)
            .OrderBy(t => t.Tooth)
            .ToListAsync();
    }

    /// <summary>Sets what the chart says about one tooth; no condition means healthy, which
    /// removes the record.</summary>
    public async Task SetToothAsync(Guid patientId, string tooth, DentalToothCondition? condition, string? note)
    {
        if (!IsTooth(tooth)) throw new InvalidOperationException($"\"{tooth}\" is not a tooth number.");

        await using var db = await factory.CreateDbContextAsync();
        if (!await db.Patients.AnyAsync(p => p.Id == patientId)) throw new InvalidOperationException("That patient no longer exists.");

        var existing = await db.DentalToothRecords.FirstOrDefaultAsync(t => t.PatientId == patientId && t.Tooth == tooth);
        if (condition is null)
        {
            if (existing is not null) db.DentalToothRecords.Remove(existing);
        }
        else if (existing is null)
        {
            db.DentalToothRecords.Add(new DentalToothRecord
            {
                PatientId = patientId, Tooth = tooth, Condition = condition.Value,
                Note = NullIfBlank(note), RecordedOn = clock.Now.Date,
            });
        }
        else
        {
            existing.Condition = condition.Value;
            existing.Note = NullIfBlank(note);
            existing.RecordedOn = clock.Now.Date;
        }
        await db.SaveChangesAsync();
    }

    // ── Medical alerts ──────────────────────────────────────────────────────

    public async Task<PatientMedicalHistory?> GetMedicalHistoryAsync(Guid patientId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.PatientMedicalHistories.AsNoTracking().FirstOrDefaultAsync(h => h.PatientId == patientId);
    }

    public async Task<PatientMedicalHistory> SaveMedicalHistoryAsync(Guid patientId, IEnumerable<string> conditions, string? notes, string? by)
    {
        var chosen = conditions.Select(c => c.Trim()).Where(c => c.Length > 0).Distinct().ToList();
        var unknown = chosen.FirstOrDefault(c => !MedicalConditions.Contains(c));
        if (unknown is not null) throw new InvalidOperationException($"\"{unknown}\" is not one of the listed conditions.");

        await using var db = await factory.CreateDbContextAsync();
        if (!await db.Patients.AnyAsync(p => p.Id == patientId)) throw new InvalidOperationException("That patient no longer exists.");

        var history = await db.PatientMedicalHistories.FirstOrDefaultAsync(h => h.PatientId == patientId);
        if (history is null)
        {
            history = new PatientMedicalHistory { PatientId = patientId };
            db.PatientMedicalHistories.Add(history);
        }
        // Kept in the list's own order, so the alert always reads the same way round.
        history.Conditions = string.Join(",", MedicalConditions.Where(chosen.Contains));
        history.Notes = NullIfBlank(notes);
        history.UpdatedOn = clock.Now;
        history.UpdatedBy = by;
        await db.SaveChangesAsync();
        return history;
    }

    // ── Treatment plans ─────────────────────────────────────────────────────

    public async Task<List<DentalTreatmentPlan>> GetPlansAsync(Guid patientId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var plans = await db.DentalTreatmentPlans.AsNoTracking()
            .Include(p => p.Items)
            .Where(p => p.PatientId == patientId)
            .OrderByDescending(p => p.CreatedOn).ThenByDescending(p => p.Id)
            .ToListAsync();
        foreach (var plan in plans) plan.Items = plan.Items.OrderBy(i => i.Sequence).ToList();
        return plans;
    }

    public async Task<DentalTreatmentPlan?> GetPlanAsync(Guid planId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var plan = await db.DentalTreatmentPlans.AsNoTracking().Include(p => p.Items).FirstOrDefaultAsync(p => p.Id == planId);
        if (plan is not null) plan.Items = plan.Items.OrderBy(i => i.Sequence).ToList();
        return plan;
    }

    /// <summary>One line as the screen sends it: <c>Id</c> is set for a line already saved.</summary>
    /// <remarks>No procedure: an "Other" line, described by <c>Name</c>.</remarks>
    public sealed record PlanLine(Guid? Id, Guid? ProcedureId, string? Teeth, decimal Price, string? Notes, string? Name = null);

    /// <summary>
    /// Creates a plan, or rewrites one. Lines already started as cases stay exactly as they
    /// are - the case is what the patient is now paying for - and keep their place; every
    /// other line is replaced by what was sent.
    /// </summary>
    public async Task<DentalTreatmentPlan> SavePlanAsync(
        Guid? planId, Guid patientId, Guid doctorId, string? title, string? notes, IReadOnlyList<PlanLine> lines)
    {
        if (doctorId == Guid.Empty) throw new InvalidOperationException("Pick a doctor for the plan.");
        if (lines.Count == 0) throw new InvalidOperationException("Add at least one procedure to the plan.");
        if (lines.Any(l => l.Price < 0)) throw new InvalidOperationException("A price cannot be negative.");

        await using var db = await factory.CreateDbContextAsync();
        var patient = await db.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.Id == patientId)
            ?? throw new InvalidOperationException("That patient no longer exists.");

        if (lines.Any(l => l.ProcedureId is null && string.IsNullOrWhiteSpace(l.Name)))
            throw new InvalidOperationException("Say what each other procedure is.");
        var procedureIds = lines.Where(l => l.ProcedureId is not null).Select(l => l.ProcedureId!.Value).Distinct().ToList();
        var procedures = await db.Procedures.AsNoTracking().Where(p => procedureIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
        if (procedures.Count != procedureIds.Count) throw new InvalidOperationException("One of the procedures no longer exists.");

        DentalTreatmentPlan plan;
        if (planId is { } id)
        {
            plan = await db.DentalTreatmentPlans.Include(p => p.Items).FirstOrDefaultAsync(p => p.Id == id)
                ?? throw new InvalidOperationException("That plan no longer exists.");
            if (plan.PatientId != patientId) throw new InvalidOperationException("That plan belongs to another patient.");
            foreach (var old in plan.Items.Where(i => i.CaseId is null).ToList()) db.DentalTreatmentPlanItems.Remove(old);
        }
        else
        {
            plan = new DentalTreatmentPlan { PatientId = patientId, PatientName = patient.Name, CreatedOn = clock.Now.Date };
            db.DentalTreatmentPlans.Add(plan);
        }

        plan.DoctorId = doctorId;
        plan.Title = string.IsNullOrWhiteSpace(title) ? $"Treatment plan {clock.Now:dd MMM yyyy}" : title.Trim();
        plan.Notes = NullIfBlank(notes);

        var started = plan.Items.Where(i => i.CaseId is not null).ToList();
        var startedIds = started.Select(i => i.Id).ToHashSet();
        var sequence = 1;
        foreach (var line in lines)
        {
            // A started line comes back with its id and is left alone, only renumbered.
            if (line.Id is { } lineId && startedIds.Contains(lineId))
            {
                started.First(i => i.Id == lineId).Sequence = sequence++;
                continue;
            }
            db.DentalTreatmentPlanItems.Add(new DentalTreatmentPlanItem
            {
                PlanId = plan.Id, Sequence = sequence++, ProcedureId = line.ProcedureId,
                ProcedureName = line.ProcedureId is { } pid ? procedures[pid].Name : line.Name!.Trim(),
                Teeth = NormaliseTeeth(line.Teeth),
                Price = line.Price, Notes = NullIfBlank(line.Notes),
            });
        }
        // A started line the screen left out is still kept, at the end.
        foreach (var item in started.Where(i => lines.All(l => l.Id != i.Id))) item.Sequence = sequence++;

        await db.SaveChangesAsync();
        return (await GetPlanAsync(plan.Id))!;
    }

    public async Task SetPlanStatusAsync(Guid planId, DentalPlanStatus status)
    {
        await using var db = await factory.CreateDbContextAsync();
        var plan = await db.DentalTreatmentPlans.Include(p => p.Items).FirstOrDefaultAsync(p => p.Id == planId)
            ?? throw new InvalidOperationException("That plan no longer exists.");
        if (status == DentalPlanStatus.Declined && plan.Items.Any(i => i.CaseId is not null))
            throw new InvalidOperationException("Part of this plan has already been started as cases, so it cannot be declined.");
        plan.Status = status;
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Starts plan lines as cases - each at its quoted price, on its teeth, under the plan's
    /// doctor - and marks the plan accepted. Lines already started are skipped.
    /// </summary>
    public async Task<List<DentalCase>> StartPlanItemsAsync(Guid planId, IReadOnlyCollection<Guid> itemIds, bool together = false)
    {
        if (itemIds.Count == 0) throw new InvalidOperationException("Choose the lines to start.");

        await using var db = await factory.CreateDbContextAsync();
        var plan = await db.DentalTreatmentPlans.Include(p => p.Items).FirstOrDefaultAsync(p => p.Id == planId)
            ?? throw new InvalidOperationException("That plan no longer exists.");
        if (plan.Status == DentalPlanStatus.Declined) throw new InvalidOperationException("This plan was declined. Mark it accepted first.");

        var items = plan.Items.Where(i => !i.IsDeleted && itemIds.Contains(i.Id) && i.CaseId is null).OrderBy(i => i.Sequence).ToList();
        if (items.Count == 0) throw new InvalidOperationException("Those lines have already been started.");

        string Notes(params string?[] parts) => string.Join(" · ", parts.Where(s => !string.IsNullOrWhiteSpace(s)));

        // Together: one case carrying every chosen line at its quoted price - "RCT + crown on 36".
        // Otherwise a case per line. Either way each line is saved pointing at its case as soon as
        // that case exists, so a later failure never leaves a case without its plan line.
        var groups = together ? [items] : items.Select(i => new List<DentalTreatmentPlanItem> { i }).ToList();
        var opened = new List<DentalCase>();
        foreach (var group in groups)
        {
            var dentalCase = await dentist.OpenCaseAsync(new DentalCase
            {
                PatientId = plan.PatientId, PatientName = plan.PatientName, DoctorId = plan.DoctorId,
                Notes = Notes([$"From {plan.Title}", .. group.Select(i => i.Notes)]),
            // A line with no procedure (an Other, or one whose master was deleted) goes on by its own name.
            }, procedures: group.Select(i => new DentistService.CaseProcedureLine(i.ProcedureId, i.Teeth, i.Price, i.ProcedureName)).ToList());
            foreach (var item in group) item.CaseId = dentalCase.Id;
            plan.Status = DentalPlanStatus.Accepted;
            await db.SaveChangesAsync();
            opened.Add(dentalCase);
        }
        return opened;
    }

    // ── Lab work ────────────────────────────────────────────────────────────

    public async Task<List<DentalLabWork>> GetLabWorkAsync(Guid patientId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.DentalLabWorks.AsNoTracking()
            .Where(l => l.PatientId == patientId)
            .OrderByDescending(l => l.SentOn).ThenByDescending(l => l.Id)
            .ToListAsync();
    }

    /// <summary>Everything still with a lab or waiting to be fitted, soonest due first.</summary>
    /// <summary>Lab tests doctors ordered from the Dentist screen in a date range, oldest first.</summary>
    public async Task<List<LabOrder>> GetLabTestsOrderedAsync(DateTime from, DateTime to)
    {
        await using var db = await factory.CreateDbContextAsync();
        var end = to.Date.AddDays(1);
        return await db.LabOrders.AsNoTracking().Include(o => o.Reports)
            .Where(o => o.RequestedByDoctorId != null && o.OrderDate >= from.Date && o.OrderDate < end)
            .OrderBy(o => o.OrderDate)
            .ToListAsync();
    }

    public async Task<List<DentalLabWork>> GetPendingLabWorkAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.DentalLabWorks.AsNoTracking()
            .Where(l => l.Status == DentalLabStatus.Sent || l.Status == DentalLabStatus.Received)
            .OrderBy(l => l.DueOn ?? DateTime.MaxValue).ThenBy(l => l.SentOn)
            .ToListAsync();
    }

    /// <summary>The lab names used before, for the box to offer.</summary>
    public async Task<List<string>> GetLabNamesAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.DentalLabWorks.AsNoTracking().Select(l => l.LabName).Distinct().OrderBy(n => n).ToListAsync();
    }

    public async Task<DentalLabWork> SaveLabWorkAsync(DentalLabWork work)
    {
        if (string.IsNullOrWhiteSpace(work.LabName)) throw new InvalidOperationException("Enter the lab's name.");
        if (string.IsNullOrWhiteSpace(work.WorkType)) throw new InvalidOperationException("Enter what is being made - crown, bridge, denture.");
        if (work.LabCost < 0) throw new InvalidOperationException("The lab cost cannot be negative.");
        if (work.DueOn is { } due && due.Date < work.SentOn.Date) throw new InvalidOperationException("The due date is before the day it was sent.");

        await using var db = await factory.CreateDbContextAsync();
        var patient = await db.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.Id == work.PatientId)
            ?? throw new InvalidOperationException("That patient no longer exists.");
        if (work.CaseId is { } caseId && !await db.DentalCases.AnyAsync(c => c.Id == caseId && c.PatientId == work.PatientId))
            throw new InvalidOperationException("That case is not this patient's.");

        var entity = work.Id == Guid.Empty ? null : await db.DentalLabWorks.FirstOrDefaultAsync(l => l.Id == work.Id);
        if (entity is null)
        {
            entity = new DentalLabWork { PatientId = work.PatientId, Status = DentalLabStatus.Sent };
            db.DentalLabWorks.Add(entity);
        }
        entity.PatientName = patient.Name;
        entity.CaseId = work.CaseId;
        entity.LabName = work.LabName.Trim();
        entity.WorkType = work.WorkType.Trim();
        entity.Teeth = NormaliseTeeth(work.Teeth);
        entity.Shade = NullIfBlank(work.Shade);
        entity.Material = NullIfBlank(work.Material);
        entity.SentOn = work.SentOn == default ? clock.Now.Date : work.SentOn.Date;
        entity.DueOn = work.DueOn?.Date;
        entity.LabCost = work.LabCost;
        entity.Notes = NullIfBlank(work.Notes);
        await db.SaveChangesAsync();
        return entity;
    }

    /// <summary>Received, fitted or cancelled - each stamped with today. Fitting something not
    /// yet marked received marks it received too: it cannot have been fitted otherwise.</summary>
    /// <param name="reason">Required to cancel: it goes on the work's notes and into the audit log.</param>
    public async Task<DentalLabWork> SetLabStatusAsync(Guid id, DentalLabStatus status, string? reason = null, string? by = null)
    {
        await using var db = await factory.CreateDbContextAsync();
        var work = await db.DentalLabWorks.FirstOrDefaultAsync(l => l.Id == id)
            ?? throw new InvalidOperationException("That lab work no longer exists.");
        var today = clock.Now.Date;
        switch (status)
        {
            case DentalLabStatus.Sent:
                work.ReceivedOn = null; work.FittedOn = null; break;
            case DentalLabStatus.Received:
                work.ReceivedOn ??= today; work.FittedOn = null; break;
            case DentalLabStatus.Fitted:
                work.ReceivedOn ??= today; work.FittedOn = today; break;
            case DentalLabStatus.Cancelled when work.Status != DentalLabStatus.Cancelled:
                var why = AuditLog.RequireReason(reason, "the lab work is being cancelled");
                work.Notes = string.IsNullOrWhiteSpace(work.Notes) ? $"Cancelled: {why}" : $"{work.Notes}\nCancelled: {why}";
                AuditLog.Cancelled(db, clock.Now, by, "Dentist", "Dental lab work cancelled", work.Id,
                    $"{work.WorkType} - {work.LabName}", work.PatientId, work.PatientName, work.LabCost, why);
                break;
        }
        work.Status = status;
        await db.SaveChangesAsync();
        return work;
    }

    // ── X-rays ──────────────────────────────────────────────────────────────

    public async Task<List<DentalXray>> GetXraysAsync(Guid patientId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.DentalXrays.AsNoTracking()
            .Where(x => x.PatientId == patientId)
            .OrderByDescending(x => x.TakenOn).ThenByDescending(x => x.Id)
            .ToListAsync();
    }

    public const int MaxImageBytes = 8 * 1024 * 1024;

    private static readonly string[] ImageTypes = ["image/jpeg", "image/png", "image/webp", "image/bmp", "application/pdf"];

    public static string XrayLabel(DentalXrayType type) => type switch
    {
        DentalXrayType.Iopa => "IOPA",
        DentalXrayType.Bitewing => "Bitewing",
        DentalXrayType.Opg => "OPG",
        DentalXrayType.Occlusal => "Occlusal",
        DentalXrayType.Cbct => "CBCT",
        DentalXrayType.Photo => "Clinical photo",
        _ => type.ToString(),
    };

    /// <summary>
    /// Records an X-ray, with its picture if one was attached. A charge goes on the case as
    /// one of its billed lines, so the case's total, balance, receipts and reports all carry
    /// it without knowing X-rays exist - and so it needs an open case to go on.
    /// </summary>
    public async Task<DentalXray> AddXrayAsync(DentalXray xray, byte[]? image, string? contentType, string? fileName)
    {
        if (xray.Charge < 0) throw new InvalidOperationException("The charge cannot be negative.");
        if (xray.Charge > 0 && xray.CaseId is null) throw new InvalidOperationException("Choose the case to charge the X-ray to, or leave the charge at 0.");
        if (image is not null) CheckImage(image, contentType);

        await using var db = await factory.CreateDbContextAsync();
        var patient = await db.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.Id == xray.PatientId)
            ?? throw new InvalidOperationException("That patient no longer exists.");

        DentalCase? dentalCase = null;
        if (xray.CaseId is { } caseId)
        {
            dentalCase = await db.DentalCases.FirstOrDefaultAsync(c => c.Id == caseId && c.PatientId == xray.PatientId)
                ?? throw new InvalidOperationException("That case is not this patient's.");
            if (xray.Charge > 0 && dentalCase.Status is DentalCaseStatus.Completed or DentalCaseStatus.Cancelled)
                throw new InvalidOperationException($"That case is {dentalCase.Status.ToString().ToLowerInvariant()} - reopen it to charge for the X-ray.");
        }

        var entity = new DentalXray
        {
            PatientId = xray.PatientId, PatientName = patient.Name, CaseId = xray.CaseId,
            Type = xray.Type, Teeth = NormaliseTeeth(xray.Teeth),
            TakenOn = xray.TakenOn == default ? clock.Now.Date : xray.TakenOn.Date,
            Findings = NullIfBlank(xray.Findings), Charge = xray.Charge,
        };

        if (xray.Charge > 0 && dentalCase is not null)
        {
            var line = new DentalCaseReplacement
            {
                DentalCaseId = dentalCase.Id,
                Name = $"X-ray ({XrayLabel(entity.Type)}){(entity.Teeth is null ? "" : $" {entity.Teeth}")}",
                UnitCost = xray.Charge, Quantity = 1, Amount = xray.Charge,
            };
            db.DentalCaseReplacements.Add(line);
            entity.ChargeLineId = line.Id;
        }

        if (image is not null)
        {
            entity.ImageContentType = contentType;
            entity.ImageFileName = Path.GetFileName(fileName) ?? "xray";
            db.DentalXrayImages.Add(new DentalXrayImage { XrayId = entity.Id, Data = image });
        }

        db.DentalXrays.Add(entity);
        await db.SaveChangesAsync();
        return entity;
    }

    /// <summary>Attaches (or replaces) the picture on an X-ray already recorded.</summary>
    public async Task<DentalXray> SetXrayImageAsync(Guid xrayId, byte[] image, string? contentType, string? fileName)
    {
        CheckImage(image, contentType);
        await using var db = await factory.CreateDbContextAsync();
        var xray = await db.DentalXrays.FirstOrDefaultAsync(x => x.Id == xrayId)
            ?? throw new InvalidOperationException("That X-ray no longer exists.");
        var stored = await db.DentalXrayImages.FirstOrDefaultAsync(i => i.XrayId == xrayId);
        if (stored is null) db.DentalXrayImages.Add(new DentalXrayImage { XrayId = xrayId, Data = image });
        else stored.Data = image;
        xray.ImageContentType = contentType;
        xray.ImageFileName = Path.GetFileName(fileName) ?? "xray";
        await db.SaveChangesAsync();
        return xray;
    }

    public async Task<(byte[] Data, string ContentType, string FileName)?> GetXrayImageAsync(Guid xrayId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var xray = await db.DentalXrays.AsNoTracking().FirstOrDefaultAsync(x => x.Id == xrayId);
        if (xray?.ImageContentType is null) return null;
        var image = await db.DentalXrayImages.AsNoTracking().FirstOrDefaultAsync(i => i.XrayId == xrayId);
        return image is null ? null : (image.Data, xray.ImageContentType, xray.ImageFileName ?? "xray");
    }

    /// <summary>Removes an X-ray and, if it was charged on a case still open, the charge too.
    /// A charge on a completed case stays - the case would otherwise change after the fact.</summary>
    public async Task DeleteXrayAsync(Guid xrayId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var xray = await db.DentalXrays.FirstOrDefaultAsync(x => x.Id == xrayId)
            ?? throw new InvalidOperationException("That X-ray no longer exists.");
        if (xray.ChargeLineId is { } lineId)
        {
            var line = await db.DentalCaseReplacements.Include(r => r.DentalCase).FirstOrDefaultAsync(r => r.Id == lineId);
            if (line is not null)
            {
                if (line.DentalCase.Status is DentalCaseStatus.Completed or DentalCaseStatus.Cancelled)
                    throw new InvalidOperationException("The X-ray's charge is on a closed case. Reopen the case to remove it.");
                line.IsDeleted = true;
            }
        }
        xray.IsDeleted = true;
        var image = await db.DentalXrayImages.FirstOrDefaultAsync(i => i.XrayId == xrayId);
        if (image is not null) image.IsDeleted = true;
        await db.SaveChangesAsync();
    }

    private static void CheckImage(byte[] image, string? contentType)
    {
        if (image.Length == 0) throw new InvalidOperationException("The picture is empty.");
        if (image.Length > MaxImageBytes) throw new InvalidOperationException($"The picture is larger than {MaxImageBytes / 1024 / 1024} MB.");
        if (contentType is null || !ImageTypes.Contains(contentType))
            throw new InvalidOperationException("Attach a JPEG, PNG, WebP, BMP or PDF file.");
    }

    // ── Lab tests (the clinic's own Pathology Lab) ─────────────────────────

    private static bool IsOpen(DentalCase c) => c.Status is DentalCaseStatus.Planned or DentalCaseStatus.InProgress;

    /// <summary>
    /// Orders pathology tests for a dental patient. The order goes to the Pathology Lab like
    /// any other - the lab collects the sample, enters and verifies the results there - but
    /// the money is one line on the dental case, paid with the case, so nothing is taken at
    /// the lab counter for it. Order and charge line are saved together or not at all.
    /// </summary>
    public async Task<LabOrder> OrderLabTestsAsync(
        Guid patientId, Guid caseId, Guid? doctorId, IReadOnlyList<Guid> reportIds, Guid? packageId, string? remarks)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();

        var patient = await db.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.Id == patientId)
            ?? throw new InvalidOperationException("That patient no longer exists.");
        var dentalCase = await db.DentalCases.FirstOrDefaultAsync(c => c.Id == caseId && c.PatientId == patientId)
            ?? throw new InvalidOperationException("Choose one of this patient's cases to bill the tests on.");
        if (!IsOpen(dentalCase))
            throw new InvalidOperationException($"That case is {dentalCase.Status.ToString().ToLowerInvariant()} - choose an open case, or reopen it, to bill the tests on.");

        var doctor = await db.Doctors.AsNoTracking().FirstOrDefaultAsync(d => d.Id == (doctorId ?? dentalCase.DoctorId));

        LabPackageMaster? package = null;
        var wanted = reportIds.Distinct().ToList();
        if (packageId is { } pid)
        {
            package = await db.LabPackageMasters.AsNoTracking().FirstOrDefaultAsync(p => p.Id == pid && p.Active)
                ?? throw new InvalidOperationException("That test panel is no longer on the list.");
            var inPackage = await db.LabPackageReports.AsNoTracking().Where(r => r.PackageId == pid).Select(r => r.ReportId).ToListAsync();
            wanted = inPackage.Union(wanted).ToList();
        }
        if (wanted.Count == 0) throw new InvalidOperationException("Choose at least one test.");

        var reports = await db.LabReports.AsNoTracking().Where(r => wanted.Contains(r.Id) && r.Active).ToListAsync();
        if (reports.Count != wanted.Count) throw new InvalidOperationException("A test chosen is no longer on the lab's list. Choose again.");
        reports = reports.OrderBy(r => wanted.IndexOf(r.Id)).ToList();

        var total = reports.Sum(r => r.Price);
        decimal discount = 0;
        if (package is not null)
        {
            var packageIds = await db.LabPackageReports.AsNoTracking().Where(r => r.PackageId == package.Id).Select(r => r.ReportId).ToListAsync();
            discount = Math.Min(total, Math.Max(0, reports.Where(r => packageIds.Contains(r.Id)).Sum(r => r.Price) - package.PackagePrice));
        }

        var order = new LabOrder
        {
            Id = Guid.NewGuid(),
            OrderNo = await NumberService.NextAsync(db, NumberService.LabOrder),
            OrderDate = clock.Now,
            PatientId = patient.Id, PatientName = patient.Name, PatientNo = patient.PatientNo,
            PackageId = package?.Id, PackageName = package?.Name,
            ReferredBy = doctor?.Name,
            RequestedByDoctorId = doctor?.Id,
            DentalCaseId = dentalCase.Id,
            TotalAmount = total, Discount = discount, FinalAmount = total - discount,
            Status = LabOrderStatus.Ordered,
            Remarks = NullIfBlank(remarks),
        };
        foreach (var r in reports)
            order.Reports.Add(new LabOrderReport { OrderId = order.Id, ReportId = r.Id, ReportName = r.Name, Price = r.Price, Amount = r.Price });

        if (order.FinalAmount > 0)
        {
            var names = package?.Name ?? string.Join(", ", reports.Select(r => r.Name));
            var line = new DentalCaseReplacement
            {
                DentalCaseId = dentalCase.Id,
                Name = $"Lab tests {order.OrderNo}: {names}",
                UnitCost = order.FinalAmount, Quantity = 1, Amount = order.FinalAmount,
            };
            db.DentalCaseReplacements.Add(line);
            order.DentalChargeLineId = line.Id;
        }

        db.LabOrders.Add(order);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return order;
    }

    /// <summary>
    /// Every lab order of the patient's - the dentist's own and any done at the lab counter -
    /// newest first. Results show only once the lab has verified them: a value still being
    /// entered may yet be corrected, and a doctor should not act on it.
    /// </summary>
    public async Task<List<LabOrder>> GetLabTestsAsync(Guid patientId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var orders = await db.LabOrders.AsNoTracking().AsSplitQuery()
            .Include(o => o.Reports).ThenInclude(r => r.Results)
            .Where(o => o.PatientId == patientId)
            .OrderByDescending(o => o.OrderDate)
            .Take(50)
            .ToListAsync();
        foreach (var o in orders.Where(o => o.Status is not (LabOrderStatus.Verified or LabOrderStatus.Completed)))
            foreach (var r in o.Reports) r.Results.Clear();
        return orders;
    }

    /// <summary>The doctor has looked at the patient's results - they stop counting as new.</summary>
    public async Task MarkLabResultsSeenAsync(Guid patientId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var unseen = await db.LabOrders
            .Where(o => o.PatientId == patientId && o.ResultsSeenOn == null
                && (o.Status == LabOrderStatus.Verified || o.Status == LabOrderStatus.Completed))
            .ToListAsync();
        if (unseen.Count == 0) return;
        var now = clock.Now;
        foreach (var o in unseen) o.ResultsSeenOn = now;
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Cancels tests the dentist ordered, while the lab has not yet taken the sample, and
    /// takes the charge off the case. After that the lab has done work, so it stays.
    /// </summary>
    public async Task CancelLabTestsAsync(Guid orderId, string? reason = null, string? by = null)
    {
        var why = AuditLog.RequireReason(reason, "the tests are being cancelled");
        await using var db = await factory.CreateDbContextAsync();
        var order = await db.LabOrders.FirstOrDefaultAsync(o => o.Id == orderId)
            ?? throw new InvalidOperationException("That lab order no longer exists.");
        if (order.DentalCaseId is null)
            throw new InvalidOperationException("This order was made at the lab counter. Cancel it there.");
        if (order.Status != LabOrderStatus.Ordered)
            throw new InvalidOperationException("The lab has already collected the sample, so these tests can no longer be cancelled.");

        if (order.DentalChargeLineId is { } lineId)
        {
            var line = await db.DentalCaseReplacements.Include(r => r.DentalCase).FirstOrDefaultAsync(r => r.Id == lineId);
            if (line is not null)
            {
                if (!IsOpen(line.DentalCase))
                    throw new InvalidOperationException("The tests' charge is on a closed case. Reopen the case to cancel them.");
                line.IsDeleted = true;
            }
        }
        order.IsDeleted = true;
        order.CancelReason = why;
        AuditLog.Cancelled(db, clock.Now, by, "Dentist", "Lab tests cancelled", order.Id, order.OrderNo,
            order.PatientId, order.PatientName, order.FinalAmount, why);
        await db.SaveChangesAsync();
    }

    // ── Report data ─────────────────────────────────────────────────────────

    /// <summary>Cases with money still owed - open or completed, never cancelled.</summary>
    public async Task<List<DentalDueRow>> GetDuesAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var cases = await db.DentalCases.AsNoTracking().AsSplitQuery()
            .Include(c => c.Sittings).Include(c => c.Replacements).Include(c => c.Payments)
            .Include(c => c.Patient).Include(c => c.Doctor)
            .Where(c => c.Status != DentalCaseStatus.Cancelled)
            .ToListAsync();
        return cases.Where(c => c.Balance > 0)
            .OrderByDescending(c => c.Balance)
            .Select(c => new DentalDueRow(c, c.Patient.Phone, c.Doctor.Name))
            .ToList();
    }

    /// <summary>Open cases whose last sitting set a next date within the range.</summary>
    public async Task<List<DentalSittingDueRow>> GetSittingsDueAsync(DateTime from, DateTime to)
    {
        await using var db = await factory.CreateDbContextAsync();
        var cases = await db.DentalCases.AsNoTracking().AsSplitQuery()
            .Include(c => c.Sittings).Include(c => c.Patient).Include(c => c.Doctor)
            .Where(c => c.Status == DentalCaseStatus.Planned || c.Status == DentalCaseStatus.InProgress)
            .Where(c => c.Sittings.Any(s => s.NextSittingOn >= from.Date && s.NextSittingOn < to.Date.AddDays(1)))
            .ToListAsync();
        return cases
            .Select(c => (Case: c, Last: c.Sittings.OrderByDescending(s => s.SittingNumber).First()))
            .Where(x => x.Last.NextSittingOn is { } next && next.Date >= from.Date && next.Date <= to.Date)
            .OrderBy(x => x.Last.NextSittingOn).ThenBy(x => x.Case.PatientName)
            .Select(x => new DentalSittingDueRow(x.Case, x.Last, x.Case.Patient.Phone, x.Case.Doctor.Name))
            .ToList();
    }

    /// <summary>Dental payments taken in the range, with what each was for and whose case.</summary>
    public async Task<List<DentalTakingRow>> GetTakingsAsync(DateTime from, DateTime to)
    {
        await using var db = await factory.CreateDbContextAsync();
        var payments = await db.DentalPayments.AsNoTracking()
            .Include(p => p.DentalCase).ThenInclude(c => c.Doctor)
            .Where(p => p.PaidOn >= from.Date && p.PaidOn < to.Date.AddDays(1))
            .OrderBy(p => p.PaidOn)
            .ToListAsync();
        return payments.Select(p => new DentalTakingRow(
            p, p.DentalCase.PatientName,
            p.DentalCase.ProcedureName ?? p.DentalCase.PackageName ?? "",
            p.DentalCase.Doctor.Name)).ToList();
    }

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
