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

    /// <summary>
    /// When the patient has more than one thing due — three vaccines, or a
    /// follow-up and a vaccine — the row is one per patient and these are the
    /// individual reminders it stands for, earliest first. Empty for a row
    /// with only one. <see cref="SourceKind"/> and <see cref="SourceId"/> are
    /// then those of the earliest part still to remind, and marking the row
    /// (or sending it on WhatsApp) marks every part.
    /// </summary>
    public IReadOnlyList<ReminderItem> Parts { get; init; } = [];

    /// <summary>The patient's last OPD visit (not cancelled, not in the
    /// future), or null for a patient never seen — the desk asks "when did
    /// they last come?" before calling.</summary>
    public DateTime? LastVisitOn { get; set; }

    /// <summary>"6 weeks", "1Y 6M", "32Y" - today's age; for a child, why a vaccine is due.</summary>
    public string? PatientAge { get; set; }

    /// <summary>The patient's second number, to try when the first does not answer.</summary>
    public string? PatientAlternatePhone { get; set; }

    /// <summary>The last time this patient was reminded of anything — on
    /// WhatsApp or marked by hand — and how; null if never.</summary>
    public DateTime? LastRemindedOn { get; set; }
    public ReminderChannel? LastRemindedVia { get; set; }

    /// <summary>Whether a reminder of this kind belongs under a filter on the Reminders screen.</summary>
    public static bool Matches(ReminderSourceKind kind, ReminderFilter filter) => filter switch
    {
        ReminderFilter.FollowUp => kind is ReminderSourceKind.FollowUp,
        ReminderFilter.Vaccination => kind is ReminderSourceKind.VaccineDue,
        ReminderFilter.Appointment => kind is ReminderSourceKind.Appointment,
        _ => true,
    };
}

/// <summary>Patients reminded on one day: all, and those by WhatsApp.</summary>
public sealed record ReminderDayCount(DateTime Date, int Count, int WhatsApp);

/// <summary>The most recent reminder recorded, whoever sent it.</summary>
public sealed record LastReminderSent(DateTime On, string PatientName, ReminderSourceKind Kind, ReminderChannel Channel, string? By);

/// <summary>The counts at the top of the Reminders screen.</summary>
public sealed record ReminderSummary(
    int Today, int TodayWhatsApp, int ThisWeek, int ThisWeekWhatsApp, DateTime WeekStartsOn,
    IReadOnlyList<ReminderDayCount> LastSevenDays, LastReminderSent? LastSent);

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
    public async Task CancelAsync(Guid appointmentId, string reason, string? by = null)
    {
        reason = AuditLog.RequireReason(reason, "the appointment is being cancelled");
        await using var db = await factory.CreateDbContextAsync();
        var appointment = await db.Appointments.FirstOrDefaultAsync(a => a.Id == appointmentId);
        if (appointment is null) return;

        if (appointment.Status is AppointmentStatus.CheckedIn)
            throw new InvalidOperationException(
                "This appointment has already been checked in and cannot be cancelled — cancel the record it turned into instead.");

        AuditLog.Cancelled(db, clock.Now, by, "Appointments", "Appointment cancelled", appointment.Id,
            $"{appointment.AppointmentNo} · {appointment.ScheduledOn:dd MMM yyyy HH:mm}{(string.IsNullOrWhiteSpace(appointment.DoctorName) ? "" : $" · {appointment.DoctorName}")}",
            appointment.PatientId, appointment.PatientName, 0, reason);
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

    /// <summary>
    /// The call list: one row per patient. A child due three vaccines used to
    /// be three rows — three calls to the same mother, three WhatsApp messages
    /// — so the reminders for one patient are combined into one row whose
    /// description names them all (see <see cref="ReminderItem.Parts"/>).
    /// </summary>
    /// <param name="filter">Only the reminders of one kind — the doctor's
    /// follow-ups, vaccinations, or appointments — before they
    /// are combined, so a row shows only what the filter asked for.</param>
    public async Task<List<ReminderItem>> GetDueRemindersAsync(int leadDays, ReminderFilter filter = ReminderFilter.All)
        => CombinePerPatient((await GetDueReminderPartsAsync(leadDays)).Where(p => ReminderItem.Matches(p.SourceKind, filter)));

    /// <summary>One row per patient from the individual reminders. A patient
    /// with a single reminder keeps that reminder's row exactly as it was.</summary>
    public static List<ReminderItem> CombinePerPatient(IEnumerable<ReminderItem> parts) =>
        parts.GroupBy(p => p.PatientId)
            .Select(g =>
            {
                var ordered = g.OrderBy(p => p.DueOn).ThenBy(p => p.SourceKind).ThenBy(p => p.Description).ToList();
                if (ordered.Count == 1) return ordered[0];

                var lead = ordered.FirstOrDefault(p => !p.IsReminded) ?? ordered[0];
                var allReminded = ordered.All(p => p.IsReminded);
                var last = allReminded ? ordered.MaxBy(p => p.RemindedOn) : null;
                var vaccines = ordered.Where(p => p.SourceKind == ReminderSourceKind.VaccineDue).ToList();

                return new ReminderItem
                {
                    SourceKind = lead.SourceKind,
                    SourceId = lead.SourceId,
                    PatientId = lead.PatientId,
                    PatientName = lead.PatientName,
                    PatientPhone = ordered.Select(p => p.PatientPhone).FirstOrDefault(ph => !string.IsNullOrWhiteSpace(ph)) ?? lead.PatientPhone,
                    DueOn = lead.DueOn,
                    Description = DescribeCombined(ordered, lead.DueOn),
                    DoctorName = ordered.FirstOrDefault(p => p.SourceKind != ReminderSourceKind.VaccineDue)?.DoctorName ?? lead.DoctorName,
                    VaccineName = vaccines.Count == 0 ? null : JoinAnd(vaccines.Select(VaccineLabel).ToList()),
                    IsReminded = allReminded,
                    RemindedVia = last?.RemindedVia,
                    RemindedOn = last?.RemindedOn,
                    Parts = ordered,
                    LastVisitOn = ordered.Max(p => p.LastVisitOn),
                    PatientAge = lead.PatientAge,
                    PatientAlternatePhone = lead.PatientAlternatePhone,
                    LastRemindedOn = ordered.Max(p => p.LastRemindedOn),
                    LastRemindedVia = ordered.MaxBy(p => p.LastRemindedOn)?.LastRemindedVia,
                };
            })
            .OrderBy(i => i.IsReminded).ThenBy(i => i.DueOn).ThenBy(i => i.PatientName)
            .ToList();

    /// <summary>"Pentavalent (dose 2)" from "Pentavalent (dose 2) vaccine due".</summary>
    public static string VaccineLabel(ReminderItem part) =>
        part.Description.EndsWith(" vaccine due", StringComparison.Ordinal)
            ? part.Description[..^" vaccine due".Length]
            : part.VaccineName ?? part.Description;

    /// <summary>"a, b and c".</summary>
    public static string JoinAnd(IReadOnlyList<string> items) =>
        items.Count <= 1 ? string.Concat(items) : string.Join(", ", items.Take(items.Count - 1)) + " and " + items[^1];

    /// <summary>
    /// What a combined row reads, one phrase per line on screen: appointments,
    /// follow-ups, then the vaccines grouped by the day they fall due —
    /// "Follow-up with Dr. Rao · Vaccines due: BCG, OPV · Vaccines due 6 Dec:
    /// Pentavalent, Rotavirus". The row's own day (the Due column) is not
    /// repeated; any other day is named once for its group.
    /// </summary>
    private static string DescribeCombined(List<ReminderItem> parts, DateTime rowDue)
    {
        string On(DateTime d) => d.Date == rowDue.Date ? "" : $" on {d:d MMM}";
        var phrases = new List<string>();

        phrases.AddRange(parts.Where(p => p.SourceKind == ReminderSourceKind.Appointment)
            .Select(p => (p.DoctorName is { Length: > 0 } d ? $"Appointment with {d}" : "Appointment") + On(p.DueOn) + $" at {p.DueOn:HH:mm}"));
        phrases.AddRange(parts.Where(p => p.SourceKind == ReminderSourceKind.FollowUp)
            .Select(p => (p.DoctorName is { Length: > 0 } d ? $"Follow-up with {d}" : "Follow-up") + On(p.DueOn)));
        phrases.AddRange(parts.Where(p => p.SourceKind is not (ReminderSourceKind.Appointment or ReminderSourceKind.FollowUp or ReminderSourceKind.VaccineDue))
            .Select(p => p.Description + On(p.DueOn)));

        foreach (var day in parts.Where(p => p.SourceKind == ReminderSourceKind.VaccineDue).GroupBy(p => p.DueOn.Date).OrderBy(g => g.Key))
        {
            var names = day.Select(VaccineLabel).ToList();
            var when = day.Key == rowDue.Date ? "" : $" {day.Key:d MMM}";
            phrases.Add(names.Count == 1 ? $"{names[0]} vaccine due{when}" : $"Vaccines due{when}: {string.Join(", ", names)}");
        }

        return string.Join(" · ", phrases);
    }

    /// <summary>
    /// Marks a row reminded, or not, as the screen shows it: every reminder it
    /// combines. The row is found again by any of its parts within the same
    /// "due within" window the screen used, so the reminders marked are the
    /// ones that were on screen. A part no longer on the list is still marked
    /// on its own.
    /// </summary>
    public async Task SetReminderRowAsync(
        ReminderSourceKind sourceKind, Guid sourceId, Guid patientId, DateTime dueOn, bool reminded, int leadDays, string? actionedBy,
        ReminderFilter filter = ReminderFilter.All)
    {
        // In words, not as the foreign key's server error: a mark is always for a row on the list.
        if (!Enum.IsDefined(sourceKind) || sourceId == Guid.Empty || patientId == Guid.Empty)
            throw new InvalidOperationException("Choose a reminder from the list.");
        await using (var db = await factory.CreateDbContextAsync())
            if (!await db.PatientExistsAsync(patientId))
                throw new InvalidOperationException("That patient no longer exists.");

        var row = (await GetDueRemindersAsync(Math.Max(0, leadDays), filter)).FirstOrDefault(r =>
            r.PatientId == patientId &&
            ((r.SourceKind == sourceKind && r.SourceId == sourceId) || r.Parts.Any(p => p.SourceKind == sourceKind && p.SourceId == sourceId)));

        var parts = row is null
            ? [new ReminderItem { SourceKind = sourceKind, SourceId = sourceId, PatientId = patientId, DueOn = dueOn }]
            : row.Parts.Count > 0 ? row.Parts : [row];

        foreach (var part in parts)
        {
            if (reminded && !part.IsReminded)
                await MarkReminderActionedAsync(part.SourceKind, part.SourceId, part.PatientId, part.DueOn, actionedBy);
            else if (!reminded)
                await UnmarkReminderActionedAsync(part.SourceKind, part.SourceId);
        }
    }

    /// <summary>
    /// How many patients were reminded today, this week (from Monday) and on
    /// each of the last seven days, and the last reminder sent. A patient
    /// counts once a day however many things one message or mark covered —
    /// a combined row writes a log per vaccine, but it was one call.
    /// </summary>
    public async Task<ReminderSummary> GetReminderSummaryAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var today = clock.Now.Date;
        var weekStart = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var since = weekStart < today.AddDays(-6) ? weekStart : today.AddDays(-6);

        var logs = await db.ReminderLogs.AsNoTracking()
            .Where(r => r.ActionedOn != null && r.ActionedOn >= since)
            .Select(r => new { r.PatientId, On = r.ActionedOn!.Value, r.Channel })
            .ToListAsync();

        // One per patient per day; WhatsApp if any of that day's marks went by WhatsApp.
        var perDay = logs
            .GroupBy(l => (l.PatientId, Day: l.On.Date))
            .Select(g => (g.Key.Day, WhatsApp: g.Any(l => l.Channel == ReminderChannel.Whatsapp)))
            .ToList();

        int Count(DateTime from, DateTime to, bool whatsAppOnly = false) =>
            perDay.Count(d => d.Day >= from && d.Day < to && (!whatsAppOnly || d.WhatsApp));

        var days = Enumerable.Range(0, 7)
            .Select(i => today.AddDays(i - 6))
            .Select(d => new ReminderDayCount(d, Count(d, d.AddDays(1)), Count(d, d.AddDays(1), true)))
            .ToList();

        var lastLog = await db.ReminderLogs.AsNoTracking()
            .Where(r => r.ActionedOn != null)
            .OrderByDescending(r => r.ActionedOn)
            .Select(r => new { r.PatientId, r.SourceKind, On = r.ActionedOn!.Value, r.Channel, r.ActionedBy })
            .FirstOrDefaultAsync();
        LastReminderSent? lastSent = null;
        if (lastLog is not null)
        {
            var name = await db.Patients.AsNoTracking().Where(p => p.Id == lastLog.PatientId).Select(p => p.Name).FirstOrDefaultAsync();
            lastSent = new LastReminderSent(lastLog.On, name ?? "", lastLog.SourceKind, lastLog.Channel, lastLog.ActionedBy);
        }

        return new ReminderSummary(
            Today: Count(today, today.AddDays(1)), TodayWhatsApp: Count(today, today.AddDays(1), true),
            ThisWeek: Count(weekStart, today.AddDays(1)), ThisWeekWhatsApp: Count(weekStart, today.AddDays(1), true),
            WeekStartsOn: weekStart, LastSevenDays: days, LastSent: lastSent);
    }

    /// <summary>
    /// The age as the desk says it, from the date of birth when there is one:
    /// "5 days", "6 weeks" under three months (the vaccination schedule counts in
    /// weeks), then "4M", "1Y 6M", "32Y". Without a date of birth, the age on file.
    /// </summary>
    public static string AgeToday(DateTime? dob, int age, int ageMonths, DateTime today)
    {
        if (dob is not { } d) return Patient.FormatAge(age, ageMonths);
        var days = (today.Date - d.Date).Days;
        if (days < 0) return "0 days";
        if (days < 14) return days == 1 ? "1 day" : $"{days} days";
        if (days < 91) return $"{days / 7} weeks";
        var months = (today.Year - d.Year) * 12 + today.Month - d.Month - (today.Day < d.Day ? 1 : 0);
        return Patient.FormatAge(months / 12, months % 12);
    }

    /// <summary>Every individual reminder due, before they are combined per patient.</summary>
    public async Task<List<ReminderItem>> GetDueReminderPartsAsync(int leadDays)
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

        // Doses the desk has decided not to chase. Dropped outright rather
        // than shown as handled: the point of skipping an overdue dose is
        // that the patient's next one moves up and becomes the row the desk
        // actually works from.
        var skipped = (await db.ReminderLogs.AsNoTracking()
                .Where(r => r.SkippedOn != null)
                .Select(r => new { r.SourceKind, r.SourceId })
                .ToListAsync())
            .Select(r => (r.SourceKind, r.SourceId))
            .ToHashSet();

        var items = new List<ReminderItem>();
        var general = await settings.GetGeneralAsync();
        var now = clock.Now;

        // Projected, not materialised as entities: this list is read, never
        // written, and pulling whole Visit and Patient graphs to build six
        // display fields was most of the cost and most of the payload.
        //
        // A follow-up the patient has already come back for is done: a later
        // visit they actually attended (not cancelled, not a booking they
        // never turned up to) takes it off the list.
        var followUps = await db.Visits.AsNoTracking()
            .Where(v => !v.IsDeleted && v.FollowUpOn != null
                     && v.FollowUpOn < cutoff && v.FollowUpOn >= floor
                     && !db.Visits.Any(w => w.PatientId == v.PatientId && !w.IsDeleted && w.ScheduledOn > v.ScheduledOn
                                         && w.ScheduledOn <= now
                                         && (w.Status == VisitStatus.Waiting || w.Status == VisitStatus.InConsultation || w.Status == VisitStatus.Completed)))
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
                // The patient is in its own column; what the desk needs is who asked for it.
                Description = string.IsNullOrWhiteSpace(v.DoctorName) ? "Follow-up (doctor's advice)" : $"Follow-up with {v.DoctorName}",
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
        if (general.PediatricsEnabled)
        {
            var doses = (await new PediatricsService(factory, clock, NullLogger<PediatricsService>.Instance).GetDueVaccinesAsync(leadDays))
                .Where(d => d.DueOn >= floor)
                .ToList();
            var ids = doses.Select(d => d.PatientId).Distinct().ToList();
            var phones = await db.Patients.AsNoTracking().Where(p => ids.Contains(p.Id))
                .Select(p => new { p.Id, p.Phone }).ToDictionaryAsync(p => p.Id, p => p.Phone);

            items.AddRange(doses
                .Where(d => !skipped.Contains((ReminderSourceKind.VaccineDue, VaccineDueId(d.PatientId, d.VaccineId))))
                .Select(d =>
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

        // When each patient last came, for the desk to see before it calls.
        var patientIds = items.Select(i => i.PatientId).Distinct().ToList();
        if (patientIds.Count > 0)
        {
            var lastSeen = await db.Visits.AsNoTracking()
                .Where(v => !v.IsDeleted && patientIds.Contains(v.PatientId) && v.ScheduledOn <= now
                         && (v.Status == VisitStatus.Waiting || v.Status == VisitStatus.InConsultation || v.Status == VisitStatus.Completed))
                .GroupBy(v => v.PatientId)
                .Select(g => new { PatientId = g.Key, Last = g.Max(v => v.ScheduledOn) })
                .ToDictionaryAsync(x => x.PatientId, x => x.Last);
            // And when they were last reminded of anything, by whichever channel.
            var reminded = await db.ReminderLogs.AsNoTracking()
                .Where(r => r.ActionedOn != null && patientIds.Contains(r.PatientId))
                .Select(r => new { r.PatientId, On = r.ActionedOn!.Value, r.Channel })
                .ToListAsync();
            var lastReminded = reminded.GroupBy(r => r.PatientId).ToDictionary(g => g.Key, g => g.MaxBy(r => r.On)!);

            // How old each patient is today - for a child, the reason a vaccine is due.
            // And their second number, if they gave one.
            var people = await db.Patients.AsNoTracking().Where(p => patientIds.Contains(p.Id))
                .Select(p => new { p.Id, p.Age, p.AgeMonths, p.DateOfBirth, p.AlternatePhone })
                .ToListAsync();
            var ages = people.ToDictionary(p => p.Id, p => AgeToday(p.DateOfBirth, p.Age, p.AgeMonths, today));
            var alternates = people.Where(p => !string.IsNullOrWhiteSpace(p.AlternatePhone))
                .ToDictionary(p => p.Id, p => p.AlternatePhone);

            foreach (var item in items)
            {
                item.PatientAge = ages.GetValueOrDefault(item.PatientId);
                item.PatientAlternatePhone = alternates.GetValueOrDefault(item.PatientId);
                item.LastVisitOn = lastSeen.TryGetValue(item.PatientId, out var last) ? last : null;
                if (lastReminded.TryGetValue(item.PatientId, out var r))
                {
                    item.LastRemindedOn = r.On;
                    item.LastRemindedVia = r.Channel;
                }
            }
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
    /// Drops one overdue dose off the call list, so the patient's next dose
    /// becomes the row the desk works from.
    /// </summary>
    /// <remarks>
    /// Only an overdue dose can be skipped, and the check is here rather than
    /// only on the button: skipping something not yet due would hide a dose
    /// the clinic still intends to give, which is the opposite of what this
    /// is for. A row is written rather than anything deleted — the dose is
    /// computed from the schedule on every read, so without a row it would
    /// simply reappear on the next refresh.
    /// </remarks>
    public async Task SkipReminderAsync(
        ReminderSourceKind sourceKind, Guid sourceId, Guid patientId, DateTime dueOn, string? skippedBy,
        string? reason)
    {
        if (dueOn.Date >= clock.Now.Date)
            throw new InvalidOperationException(
                "Only a dose that is already overdue can be skipped — this one is not due yet.");

        // Skipping takes the dose off the call list for good, so it carries a reason and an
        // audit entry like any other cancellation - see CLAUDE.md, "Cancellations".
        var why = AuditLog.RequireReason(reason, "the dose is no longer being chased");

        await using var db = await factory.CreateDbContextAsync();

        var log = await db.ReminderLogs.FirstOrDefaultAsync(
            r => r.SourceKind == sourceKind && r.SourceId == sourceId);

        if (log is null)
        {
            log = new ReminderLog
            {
                SourceKind = sourceKind, SourceId = sourceId, PatientId = patientId,
                DueOn = dueOn, Channel = ReminderChannel.OnScreen
            };
            db.ReminderLogs.Add(log);
        }

        log.SkippedOn = clock.Now;
        log.SkippedBy = skippedBy;

        var patientName = await db.Patients
            .Where(p => p.Id == patientId)
            .Select(p => p.Name)
            .FirstOrDefaultAsync();

        AuditLog.Cancelled(db, clock.Now, skippedBy, "Reminders", "Vaccine reminder skipped",
                           sourceId, $"Dose due {dueOn:dd MMM yyyy}", patientId, patientName, 0m, why);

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

        // A combined row was one message for all of its reminders, so every part is marked sent.
        var parts = sent.SelectMany(s => s.Parts.Count > 0 ? s.Parts : [s]).ToList();
        var ids = parts.Select(s => s.SourceId).ToList();
        var existing = await db.ReminderLogs.Where(r => ids.Contains(r.SourceId)).ToListAsync();

        foreach (var item in parts)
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
