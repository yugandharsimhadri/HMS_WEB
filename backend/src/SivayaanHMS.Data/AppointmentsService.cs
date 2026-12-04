using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SivayaanHMS.Core;

namespace SivayaanHMS.Data;

/// <summary>
/// A row on the shared Reminders screen, assembled fresh from whichever
/// modules are switched on — not itself a stored entity. A source becomes
/// "actioned" by writing a <see cref="ReminderLog"/> row against it, at
/// which point it stops appearing here.
/// </summary>
public class ReminderItem
{
    public ReminderSourceKind SourceKind { get; init; }
    public Guid SourceId { get; init; }
    public Guid PatientId { get; init; }
    public string PatientName { get; init; } = string.Empty;
    public string? PatientPhone { get; init; }
    public DateTime DueOn { get; init; }

    /// <summary>What the row is actually about — "Follow-up for Aarav Rao",
    /// "Appointment with Dr. Iyer at 10:30" — built by whichever source
    /// contributed it, since each source's own record shapes it differently.</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>Whether a <see cref="ReminderLog"/> already exists for this
    /// source. A reminded row stays on the list rather than disappearing —
    /// the front desk can see at a glance what's left to do and flip a
    /// mistaken mark back off.</summary>
    public bool IsReminded { get; init; }

    /// <summary>The doctor the appointment or the follow-up visit is with, for
    /// the WhatsApp wording. Null only for data written before doctors were required.</summary>
    public string? DoctorName { get; init; }

    /// <summary>For a vaccine-due row, the vaccine - for the WhatsApp wording.</summary>
    public string? VaccineName { get; init; }

    /// <summary>How and when it was reminded, when it has been: on screen
    /// (marked by hand) or by WhatsApp.</summary>
    public ReminderChannel? RemindedVia { get; init; }
    public DateTime? RemindedOn { get; init; }

    /// <summary>What the status badge on the Reminders grid reads.</summary>
    public string StatusLabel => !IsReminded ? "Not reminded"
        : RemindedVia == ReminderChannel.Whatsapp ? "WhatsApp sent"
        : "Reminded";
}

/// <summary>
/// Generic booking infrastructure every clinical module can use. Deliberately
/// small: an appointment is a patient, a doctor, a time and which module it
/// is for — the module itself owns everything that happens once the patient
/// actually arrives (see <see cref="MarkCheckedInAsync"/>).
/// </summary>
public class AppointmentsService(IDbContextFactory<AppDbContext> factory, SettingsService settings, IClock clock)
{
    // ── Booking ────────────────────────────────────────────────────────────

    /// <summary>
    /// Books a new appointment. Refuses a <see cref="AppointmentModuleContext"/>
    /// whose own module is switched off — the booking screen should only ever
    /// offer contexts that are actually on, but this is the same
    /// defence-in-depth every status-gated save in this codebase already has.
    /// </summary>
    public async Task<Appointment> BookAsync(Appointment appointment)
    {
        if (appointment.PatientId == Guid.Empty)
            throw new InvalidOperationException("Pick a patient before booking.");
        if (appointment.DoctorId == Guid.Empty)
            throw new InvalidOperationException("Pick a doctor before booking.");

        await EnsureModuleEnabledAsync(appointment.ModuleContext);

        await using var db = await factory.CreateDbContextAsync();

        var entity = new Appointment
        {
            Id = appointment.Id == Guid.Empty ? Guid.NewGuid() : appointment.Id,
            AppointmentNo = await NumberService.NextAsync(db, NumberService.Appointment),
            PatientId = appointment.PatientId,
            PatientName = appointment.PatientName,
            PatientPhone = appointment.PatientPhone,
            DoctorId = appointment.DoctorId,
            DoctorName = appointment.DoctorName,
            ScheduledOn = appointment.ScheduledOn,
            DurationMinutes = appointment.DurationMinutes > 0 ? appointment.DurationMinutes : 15,
            ModuleContext = appointment.ModuleContext,
            Status = AppointmentStatus.Scheduled,
            Reason = appointment.Reason,
            Notes = appointment.Notes
        };

        db.Appointments.Add(entity);
        await db.SaveChangesAsync();

        return entity;
    }

    private async Task EnsureModuleEnabledAsync(AppointmentModuleContext context)
    {
        var general = await settings.GetGeneralAsync();
        var enabled = context switch
        {
            AppointmentModuleContext.General => general.OpdEnabled,
            AppointmentModuleContext.Pediatrics => general.PediatricsEnabled,
            AppointmentModuleContext.Dentist => general.DentistEnabled,
            AppointmentModuleContext.PathologyLab => general.PathologyLabEnabled,
            _ => false
        };

        if (!enabled)
            throw new InvalidOperationException($"The {context} module is switched off — turn it on under Settings → Features before booking against it.");
    }

    // ── Cancellation and rescheduling ─────────────────────────────────────

    /// <summary>Marks an appointment cancelled. Never deletes the row — a
    /// cancellation is still a fact worth keeping, the same reasoning
    /// <c>StockAdjustment</c> writes a document rather than silently
    /// correcting a number.</summary>
    public async Task CancelAsync(Guid appointmentId, string reason)
    {
        await using var db = await factory.CreateDbContextAsync();
        var appointment = await db.Appointments.FirstOrDefaultAsync(a => a.Id == appointmentId);
        if (appointment is null) return;

        if (appointment.Status is AppointmentStatus.CheckedIn)
            throw new InvalidOperationException(
                "This appointment has already been checked in and cannot be cancelled — cancel the record it turned into instead.");

        appointment.Status = AppointmentStatus.Cancelled;
        appointment.Notes = string.IsNullOrWhiteSpace(appointment.Notes)
            ? $"Cancelled: {reason}"
            : $"{appointment.Notes}\nCancelled: {reason}";

        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Moves a slot to a new time by creating a new appointment linked back
    /// to this one, and marking this one <see cref="AppointmentStatus.Rescheduled"/>
    /// — never by mutating <see cref="Appointment.ScheduledOn"/> in place, so
    /// the original time stays on record instead of being silently
    /// overwritten. See the class doc on <see cref="Appointment.RescheduledFromId"/>.
    /// </summary>
    public async Task<Appointment> RescheduleAsync(Guid appointmentId, DateTime newScheduledOn, int? newDurationMinutes = null)
    {
        await using var db = await factory.CreateDbContextAsync();
        var existing = await db.Appointments.FirstOrDefaultAsync(a => a.Id == appointmentId);
        if (existing is null)
            throw new InvalidOperationException("That appointment no longer exists.");

        if (existing.Status is AppointmentStatus.CheckedIn)
            throw new InvalidOperationException(
                "This appointment has already been checked in and cannot be rescheduled.");

        var replacement = new Appointment
        {
            PatientId = existing.PatientId,
            PatientName = existing.PatientName,
            PatientPhone = existing.PatientPhone,
            DoctorId = existing.DoctorId,
            DoctorName = existing.DoctorName,
            ScheduledOn = newScheduledOn,
            DurationMinutes = newDurationMinutes ?? existing.DurationMinutes,
            ModuleContext = existing.ModuleContext,
            Status = AppointmentStatus.Scheduled,
            Reason = existing.Reason,
            AppointmentNo = await NumberService.NextAsync(db, NumberService.Appointment),
            RescheduledFromId = existing.Id
        };

        existing.Status = AppointmentStatus.Rescheduled;

        db.Appointments.Add(replacement);
        await db.SaveChangesAsync();

        return replacement;
    }

    // ── Daily list ─────────────────────────────────────────────────────────

    /// <summary>Every appointment for one day, still pending or already
    /// checked in — what the daily appointments screen lists.</summary>
    public async Task<List<Appointment>> GetForDateAsync(DateTime date, Guid? doctorId = null)
    {
        await using var db = await factory.CreateDbContextAsync();
        var from = date.Date;
        var to = from.AddDays(1);

        var query = db.Appointments.AsNoTracking()
            .Where(a => !a.IsDeleted && a.ScheduledOn >= from && a.ScheduledOn < to
                     && a.Status != AppointmentStatus.Rescheduled);

        if (doctorId is { } id) query = query.Where(a => a.DoctorId == id);

        var list = await query.OrderBy(a => a.ScheduledOn).ToListAsync();

        // The name and phone as on file now. Saving a patient updates its
        // appointments too, but rows written before that was so still carry
        // whatever the patient was called when they were booked.
        var ids = list.Select(a => a.PatientId).Distinct().ToList();
        var current = await db.Patients.AsNoTracking().Where(p => ids.Contains(p.Id))
            .Select(p => new { p.Id, p.Name, p.Phone }).ToDictionaryAsync(p => p.Id);
        foreach (var a in list)
            if (current.TryGetValue(a.PatientId, out var p))
            {
                a.PatientName = p.Name;
                a.PatientPhone = p.Phone;
            }

        return list;
    }

    // ── Check-in ───────────────────────────────────────────────────────────

    /// <summary>
    /// Marks an appointment checked in once its module has created its own
    /// working record — a <c>Visit</c> for <see cref="AppointmentModuleContext.General"/>,
    /// a <c>DentalCase</c> for Dentist, a <c>LabOrder</c> for Pathology Lab.
    /// This method does not create that record itself — each module's own
    /// service does, then calls this to close the loop. See
    /// <see cref="Appointment.LinkedRecordId"/>.
    /// </summary>
    public async Task MarkCheckedInAsync(Guid appointmentId, Guid linkedRecordId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var appointment = await db.Appointments.FirstOrDefaultAsync(a => a.Id == appointmentId);
        if (appointment is null) return;

        if (appointment.Status is not AppointmentStatus.Scheduled)
            throw new InvalidOperationException("This appointment is no longer pending check-in.");

        appointment.Status = AppointmentStatus.CheckedIn;
        appointment.LinkedRecordId = linkedRecordId;

        await db.SaveChangesAsync();
    }

    // ── Reminders ──────────────────────────────────────────────────────────

    /// <summary>
    /// Everything due for a reminder, from every source currently wired in —
    /// OPD follow-ups and upcoming appointments today. Pediatrics'
    /// vaccine-due and Dentist's next-sitting-due sources plug in here the
    /// same way once those modules exist, each contributing its own query
    /// rather than this method reaching into their tables.
    ///
    /// Includes reminders already actioned, each carrying
    /// <see cref="ReminderItem.IsReminded"/> — the front desk needs to see
    /// what's already been done, not just what's still outstanding, so a
    /// reminded row stays on the list instead of vanishing. Not-yet-reminded
    /// rows sort first.
    /// </summary>
    /// <summary>
    /// How far into the past a missed reminder is still worth showing. Six
    /// weeks: long enough that a fortnight's holiday does not lose a
    /// follow-up, short enough that the list stays a call sheet rather than
    /// an archive.
    /// </summary>
    private const int GraceDays = 42;

    public async Task<List<ReminderItem>> GetDueRemindersAsync(int leadDays)
    {
        await using var db = await factory.CreateDbContextAsync();
        var today = clock.Now.Date;
        var cutoff = today.AddDays(leadDays + 1);

        // How far back a missed reminder is still worth chasing. Without a
        // floor this query had none, and returned every follow-up ever
        // recorded — on a two-year-old database that is thousands of rows
        // reaching back to the clinic's first week, presented as "due". A
        // follow-up missed eighteen months ago is not a call the front desk
        // is about to make; it is noise burying the ones that are.
        var floor = today.AddDays(-GraceDays);

        var actioned = await db.ReminderLogs.AsNoTracking()
            .Where(r => r.ActionedOn != null)
            .Select(r => new { r.SourceKind, r.SourceId, r.Channel, ActionedOn = r.ActionedOn!.Value })
            .ToListAsync();
        // The latest per source, should a source ever carry two.
        var log = actioned
            .GroupBy(a => (a.SourceKind, a.SourceId))
            .ToDictionary(g => g.Key, g => g.MaxBy(a => a.ActionedOn)!);
        var isActioned = log.Keys.ToHashSet();

        var items = new List<ReminderItem>();

        // Projected, not materialised as entities: this list is read, never
        // written, and pulling whole Visit and Patient graphs to build six
        // display fields was most of the cost and most of the payload.
        var followUps = await db.Visits.AsNoTracking()
            .Where(v => !v.IsDeleted && v.FollowUpOn != null
                     && v.FollowUpOn < cutoff && v.FollowUpOn >= floor)
            .Select(v => new
            {
                v.Id,
                v.PatientId,
                PatientName = v.Patient.Name,
                PatientPhone = v.Patient.Phone,
                DoctorName = v.Doctor.Name,
                FollowUpOn = v.FollowUpOn!.Value
            })
            .ToListAsync();

        items.AddRange(followUps
            .Select(v => new ReminderItem
            {
                SourceKind = ReminderSourceKind.FollowUp,
                SourceId = v.Id,
                PatientId = v.PatientId,
                PatientName = v.PatientName,
                PatientPhone = v.PatientPhone,
                DueOn = v.FollowUpOn,
                Description = $"Follow-up for {v.PatientName}",
                DoctorName = v.DoctorName,
                IsReminded = isActioned.Contains((ReminderSourceKind.FollowUp, v.Id)),
                RemindedVia = log.GetValueOrDefault((ReminderSourceKind.FollowUp, v.Id))?.Channel,
                RemindedOn = log.GetValueOrDefault((ReminderSourceKind.FollowUp, v.Id))?.ActionedOn,
            }));

        // Same floor, same projection. An appointment still sitting
        // Scheduled from last year was never kept and is not a call either.
        var upcoming = await db.Appointments.AsNoTracking()
            .Where(a => !a.IsDeleted && a.Status == AppointmentStatus.Scheduled
                     && a.ScheduledOn < cutoff && a.ScheduledOn >= floor)
            // The patient's name and phone as on file now, not as booked: a
            // number corrected after booking is the one the reminder must reach.
            .Select(a => new
            {
                a.Id, a.PatientId, PatientName = a.Patient.Name, PatientPhone = a.Patient.Phone, a.DoctorName, a.ScheduledOn
            })
            .ToListAsync();

        items.AddRange(upcoming
            .Select(a => new ReminderItem
            {
                SourceKind = ReminderSourceKind.Appointment,
                SourceId = a.Id,
                PatientId = a.PatientId,
                PatientName = a.PatientName,
                PatientPhone = a.PatientPhone,
                DueOn = a.ScheduledOn,
                Description = $"Appointment with {a.DoctorName} at {a.ScheduledOn:HH:mm}",
                DoctorName = a.DoctorName,
                IsReminded = isActioned.Contains((ReminderSourceKind.Appointment, a.Id)),
                RemindedVia = log.GetValueOrDefault((ReminderSourceKind.Appointment, a.Id))?.Channel,
                RemindedOn = log.GetValueOrDefault((ReminderSourceKind.Appointment, a.Id))?.ActionedOn,
            }));

        // Vaccine doses due, when Pediatrics is on. Same window and floor; a
        // dose is "due" until a vaccination record for it exists, so it leaves
        // the list on its own once given. Only children with a date of birth.
        if ((await settings.GetGeneralAsync()).PediatricsEnabled)
        {
            var doses = (await new PediatricsService(factory, clock, NullLogger<PediatricsService>.Instance).GetDueVaccinesAsync(leadDays))
                .Where(d => d.DueOn >= floor)
                .ToList();
            var ids = doses.Select(d => d.PatientId).Distinct().ToList();
            var phones = await db.Patients.AsNoTracking().Where(p => ids.Contains(p.Id))
                .Select(p => new { p.Id, p.Phone }).ToDictionaryAsync(p => p.Id, p => p.Phone);

            items.AddRange(doses.Select(d =>
            {
                var id = VaccineDueId(d.PatientId, d.VaccineId);
                return new ReminderItem
                {
                    SourceKind = ReminderSourceKind.VaccineDue,
                    SourceId = id,
                    PatientId = d.PatientId,
                    PatientName = d.PatientName,
                    PatientPhone = phones.GetValueOrDefault(d.PatientId),
                    DueOn = d.DueOn,
                    Description = d.DoseNumber > 1 ? $"{d.VaccineName} (dose {d.DoseNumber}) vaccine due" : $"{d.VaccineName} vaccine due",
                    VaccineName = d.VaccineName,
                    IsReminded = isActioned.Contains((ReminderSourceKind.VaccineDue, id)),
                    RemindedVia = log.GetValueOrDefault((ReminderSourceKind.VaccineDue, id))?.Channel,
                    RemindedOn = log.GetValueOrDefault((ReminderSourceKind.VaccineDue, id))?.ActionedOn,
                };
            }));
        }

        return items.OrderBy(i => i.IsReminded).ThenBy(i => i.DueOn).ToList();
    }

    /// <summary>
    /// A due dose is computed, not stored, so it has no row id of its own for
    /// <see cref="ReminderLog.SourceId"/>. This one is derived from the patient
    /// and the vaccine, so it is the same on every read and the dose can be
    /// marked reminded (or sent on WhatsApp) like any other row.
    /// </summary>
    public static Guid VaccineDueId(Guid patientId, Guid vaccineId)
    {
        var hash = System.Security.Cryptography.SHA256.HashData([.. patientId.ToByteArray(), .. vaccineId.ToByteArray()]);
        return new Guid(hash.AsSpan(0, 16));
    }

    /// <summary>Marks one reminder actioned — on screen today, "sent" once
    /// WhatsApp/email exist.</summary>
    public async Task MarkReminderActionedAsync(
        ReminderSourceKind sourceKind, Guid sourceId, Guid patientId, DateTime dueOn, string? actionedBy)
    {
        await using var db = await factory.CreateDbContextAsync();

        var log = await db.ReminderLogs.FirstOrDefaultAsync(
            r => r.SourceKind == sourceKind && r.SourceId == sourceId && r.ActionedOn == null);

        if (log is null)
        {
            log = new ReminderLog
            {
                SourceKind = sourceKind, SourceId = sourceId, PatientId = patientId,
                DueOn = dueOn, Channel = ReminderChannel.OnScreen
            };
            db.ReminderLogs.Add(log);
        }

        log.ActionedOn = clock.Now;
        log.ActionedBy = actionedBy;

        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Records that these reminders went out on WhatsApp, now. One row per
    /// source, as on screen: a reminder already marked by hand becomes a
    /// WhatsApp one rather than gaining a second row the toggle would not undo.
    /// </summary>
    public async Task MarkRemindedByWhatsAppAsync(IReadOnlyCollection<ReminderItem> sent, string? actionedBy)
    {
        if (sent.Count == 0) return;
        await using var db = await factory.CreateDbContextAsync();

        var ids = sent.Select(s => s.SourceId).ToList();
        var existing = await db.ReminderLogs.Where(r => ids.Contains(r.SourceId)).ToListAsync();

        foreach (var item in sent)
        {
            var row = existing.FirstOrDefault(r => r.SourceKind == item.SourceKind && r.SourceId == item.SourceId);
            if (row is null)
            {
                row = new ReminderLog { SourceKind = item.SourceKind, SourceId = item.SourceId, PatientId = item.PatientId, DueOn = item.DueOn };
                db.ReminderLogs.Add(row);
                existing.Add(row);
            }
            row.Channel = ReminderChannel.Whatsapp;
            row.ActionedOn = clock.Now;
            row.ActionedBy = actionedBy;
        }

        await db.SaveChangesAsync();
    }

    /// <summary>Undoes <see cref="MarkReminderActionedAsync"/> — the front
    /// desk marked something reminded by mistake, or it turns out the
    /// reminder still needs sending after all.</summary>
    public async Task UnmarkReminderActionedAsync(ReminderSourceKind sourceKind, Guid sourceId)
    {
        await using var db = await factory.CreateDbContextAsync();

        var log = await db.ReminderLogs.FirstOrDefaultAsync(
            r => r.SourceKind == sourceKind && r.SourceId == sourceId && r.ActionedOn != null);
        if (log is null) return;

        db.ReminderLogs.Remove(log);
        await db.SaveChangesAsync();
    }
}
