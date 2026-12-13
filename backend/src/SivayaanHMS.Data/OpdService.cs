using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SivayaanHMS.Core;

namespace SivayaanHMS.Data;

/// <summary>OPD: patients, doctors and the single Visit record that covers
/// booking, queue and consultation.</summary>
public class OpdService(IDbContextFactory<AppDbContext> factory, IClock clock, ILogger<OpdService> logger)
{
    // ── Patients ───────────────────────────────────────────────────────────

    /// <summary>
    /// Finds patients by name, patient number or phone. A phone number is matched
    /// on its digits alone, so "98765 00011", "+91 9876500011" and "9876500011"
    /// all return the same family — and all of them, not just the first.
    /// </summary>
    public async Task<List<Patient>> SearchPatientsAsync(string? term, int take = 50)
    {
        if (LooksLikePhone(term))
        {
            var family = await GetPatientsByPhoneAsync(term);
            if (family.Count > 0) return family.Take(take).ToList();
        }

        await using var db = await factory.CreateDbContextAsync();
        var q = db.Patients.AsNoTracking().Where(p => !p.IsDeleted);

        if (!string.IsNullOrWhiteSpace(term))
        {
            // Case folded on both sides rather than left to the collation;
            // see SearchText.
            var pattern = SearchText.Pattern(term);

            q = q.Where(p => EF.Functions.Like(p.Name.ToLower(), pattern)
                          || EF.Functions.Like(p.Phone.ToLower(), pattern)
                          || EF.Functions.Like(p.PatientNo.ToLower(), pattern));
        }

        return await q.OrderByDescending(p => p.CreatedAt).Take(take).ToListAsync();
    }

    /// <summary>Digits and phone punctuation only, and enough of them to be a number.</summary>
    public static bool LooksLikePhone(string? term)
        => !string.IsNullOrWhiteSpace(term)
           && term.All(c => char.IsDigit(c) || c is ' ' or '-' or '+' or '(' or ')')
           && term.Count(char.IsDigit) >= 6;

    /// <summary>
    /// Everyone registered on one phone number. A family shares a number, so a
    /// paediatric clinic routinely has three or four children behind one contact.
    /// </summary>
    public async Task<List<Patient>> GetPatientsByPhoneAsync(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return [];

        var digits = Digits(phone);
        if (digits.Length < 6) return [];

        await using var db = await factory.CreateDbContextAsync();

        // Numbers get stored with spaces, dashes or a +91, so compare on digits. A patient
        // matches when their number ends with what was typed, or what was typed ends with
        // their number (a landline saved without its code). The database keeps the digits
        // backwards (PhoneDigitsReversed), so both become index lookups within the clinic:
        // "ends with" is "starts with" backwards, and "typed ends with theirs" means theirs
        // is one of the typed number's endings - at most a dozen exact values.
        // It used to read every patient of the clinic on each search by number.
        var reversed = new string(digits.Reverse().ToArray());
        var endings = Enumerable.Range(1, reversed.Length).Select(n => reversed[..n]).ToList();

        return await db.Patients
            .AsNoTracking()
            .Where(p => !p.IsDeleted && p.PhoneDigitsReversed != "")
            .Where(p => p.PhoneDigitsReversed.StartsWith(reversed) || endings.Contains(p.PhoneDigitsReversed))
            .OrderBy(p => p.Name)
            .ToListAsync();
    }

    private static string Digits(string value) => new(value.Where(char.IsDigit).ToArray());

    public async Task<Patient> SavePatientAsync(Patient patient)
    {
        await using var db = await factory.CreateDbContextAsync();

        if (patient.Id != Guid.Empty && await db.Patients.AnyAsync(p => p.Id == patient.Id))
        {
            db.Patients.Update(patient);
        }
        else
        {
            patient.PatientNo = await NumberService.NextAsync(db, NumberService.Patient);
            db.Patients.Add(patient);
        }

        await db.SaveChangesAsync();
        return patient;
    }

    /// <summary>Every visit this patient has made, newest first.</summary>
    public async Task<List<Visit>> GetPatientHistoryAsync(Guid patientId)
    {
        await using var db = await factory.CreateDbContextAsync();

        return await db.Visits
            .AsNoTracking()
            .Include(v => v.Doctor)
            .Include(v => v.Prescription)
            .Where(v => !v.IsDeleted && v.PatientId == patientId)
            .OrderByDescending(v => v.ScheduledOn)
            .ToListAsync();
    }

    /// <summary>
    /// Finds a visit by its number or receipt number, whatever date it was on.
    /// This is how a receipt is reprinted for someone who lost theirs months ago.
    /// </summary>
    public async Task<List<Visit>> SearchVisitsAsync(string? term, int take = 100)
    {
        await using var db = await factory.CreateDbContextAsync();
        var q = db.Visits.AsNoTracking().Include(v => v.Patient).Include(v => v.Doctor).Where(v => !v.IsDeleted);

        if (!string.IsNullOrWhiteSpace(term))
        {
            var pattern = SearchText.Pattern(term);

            q = q.Where(v => EF.Functions.Like(v.VisitNo.ToLower(), pattern)
                          || (v.FeeReceiptNo != null && EF.Functions.Like(v.FeeReceiptNo.ToLower(), pattern))
                          || EF.Functions.Like(v.Patient.Name.ToLower(), pattern)
                          || EF.Functions.Like(v.Patient.Phone.ToLower(), pattern));
        }

        return await q.OrderByDescending(v => v.ScheduledOn).Take(take).ToListAsync();
    }

    /// <summary>Soft-deletes a patient. Refused while visits still reference them.</summary>
    public async Task<string?> DeletePatientAsync(Guid patientId)
    {
        await using var db = await factory.CreateDbContextAsync();

        if (await db.Visits.AnyAsync(v => v.PatientId == patientId && !v.IsDeleted))
            return "This patient has visits on record and cannot be removed.";

        var patient = await db.Patients.FirstOrDefaultAsync(p => p.Id == patientId);
        if (patient is null) return "Patient not found.";

        patient.IsDeleted = true;
        await db.SaveChangesAsync();
        return null;
    }

    // ── Doctors ────────────────────────────────────────────────────────────

    /// <summary>Active doctors, for a booking picker — an inactive one has no
    /// business showing up where a visit gets assigned to them. The Settings
    /// screen that actually manages doctors passes <paramref
    /// name="includeInactive"/> so deactivating one does not also make it
    /// unreachable to reactivate.</summary>
    public async Task<List<Doctor>> GetDoctorsAsync(bool includeInactive = false)
    {
        await using var db = await factory.CreateDbContextAsync();
        var q = db.Doctors.AsNoTracking().Where(d => !d.IsDeleted);
        if (!includeInactive) q = q.Where(d => d.IsActive);
        var doctors = await q.OrderBy(d => d.Name).ToListAsync();

        // Each doctor's specialities, in the master's order.
        var links = await db.DoctorSpecialityAssignments.AsNoTracking()
            .Join(db.DoctorSpecialities, a => a.SpecialityId, s => s.Id, (a, s) => new { a.DoctorId, a.SpecialityId, s.SortOrder, s.Name })
            .ToListAsync();
        foreach (var d in doctors)
            d.SpecialityIds = links.Where(l => l.DoctorId == d.Id).OrderBy(l => l.SortOrder).ThenBy(l => l.Name).Select(l => l.SpecialityId).ToList();
        return doctors;
    }

    public async Task SaveDoctorAsync(Doctor doctor)
    {
        await using var db = await factory.CreateDbContextAsync();

        if (doctor.Id != Guid.Empty && await db.Doctors.AnyAsync(d => d.Id == doctor.Id))
            db.Doctors.Update(doctor);
        else
            db.Doctors.Add(doctor);

        await db.SaveChangesAsync();
    }

    // ── Visits ─────────────────────────────────────────────────────────────

    public async Task<List<Visit>> GetVisitsAsync(DateTime date)
    {
        await using var db = await factory.CreateDbContextAsync();
        var from = date.Date;
        var to = from.AddDays(1);

        return await db.Visits
            .AsNoTracking()
            .Include(v => v.Patient)
            .Include(v => v.Doctor)
            .Where(v => !v.IsDeleted && v.ScheduledOn >= from && v.ScheduledOn < to)
            // In the order they were booked: tokens number per doctor now, so the number
            // alone no longer says who came first.
            .OrderBy(v => v.CreatedAt).ThenBy(v => v.TokenNo)
            .ToListAsync();
    }

    /// <summary>Visits across a date range, for trend reports — the OPD queue
    /// itself still uses the single-day <see cref="GetVisitsAsync(DateTime)"/>
    /// above, ordered for token display rather than a trend. No Patient/Doctor
    /// include here: a trend only ever sums Fee/FeePaid, never displays a name.</summary>
    public async Task<List<Visit>> GetVisitsAsync(DateTime from, DateTime to)
    {
        await using var db = await factory.CreateDbContextAsync();
        var start = from.Date;
        var end = to.Date.AddDays(1);

        return await db.Visits
            .AsNoTracking()
            .Where(v => !v.IsDeleted && v.ScheduledOn >= start && v.ScheduledOn < end)
            .OrderBy(v => v.ScheduledOn)
            .ToListAsync();
    }

    /// <summary>
    /// Consultation fees actually taken within a date range, for the
    /// collections report.
    ///
    /// Filtered on <c>FeePaidOn</c> rather than <c>ScheduledOn</c>, which is
    /// the whole reason it exists alongside the method above. Money belongs to
    /// the day it was received: a fee taken this morning for a visit booked
    /// last week is this morning's cash, and counting it on the booking date
    /// would leave a till that never reconciles.
    ///
    /// Patient and Doctor are included, unlike the trend query — a
    /// collections line has to say who paid and to whom. <paramref name="withNames"/>
    /// false leaves them out for the totals alone (the collections summary): a
    /// month is thousands of patient rows read for names nobody sees.
    /// </summary>
    public async Task<List<Visit>> GetFeeCollectionsAsync(DateTime from, DateTime to, bool withNames = true)
    {
        await using var db = await factory.CreateDbContextAsync();
        var start = from.Date;
        var end = to.Date.AddDays(1);

        var visits = db.Visits.AsNoTracking();
        if (withNames) visits = visits.Include(v => v.Patient).Include(v => v.Doctor);
        return await visits
            .Where(v => !v.IsDeleted && v.FeePaid && v.Fee > 0
                        && v.FeePaidOn != null && v.FeePaidOn >= start && v.FeePaidOn < end)
            .OrderBy(v => v.FeePaidOn)
            .ToListAsync();
    }

    /// <summary>
    /// Visits across a date range, with Doctor included — for the doctor-wise
    /// OPD report, which groups by doctor rather than by patient. Kept apart
    /// from the plain range query above rather than adding the include there:
    /// that one is read only for its Fee/FeePaid figures and a join it never
    /// uses would cost every trend request that never needed it.
    /// </summary>
    public async Task<List<Visit>> GetVisitsWithDoctorAsync(DateTime from, DateTime to)
    {
        await using var db = await factory.CreateDbContextAsync();
        var start = from.Date;
        var end = to.Date.AddDays(1);

        return await db.Visits
            .AsNoTracking()
            .Include(v => v.Doctor)
            .Where(v => !v.IsDeleted && v.ScheduledOn >= start && v.ScheduledOn < end)
            .OrderBy(v => v.ScheduledOn)
            .ToListAsync();
    }

    /// <summary>Visits across a date range with the patient and doctor, for the OPD register
    /// when it is read over more than one day.</summary>
    public async Task<List<Visit>> GetRegisterVisitsAsync(DateTime from, DateTime to)
    {
        await using var db = await factory.CreateDbContextAsync();
        var start = from.Date;
        var end = to.Date.AddDays(1);

        return await db.Visits
            .AsNoTracking()
            .Include(v => v.Patient)
            .Include(v => v.Doctor)
            .Where(v => !v.IsDeleted && v.ScheduledOn >= start && v.ScheduledOn < end)
            .OrderBy(v => v.ScheduledOn)
            .ToListAsync();
    }

    /// <summary>
    /// Two numbers per day over [from, to]: fees actually collected that day,
    /// and patients seen that day. Summed in the database — the dashboard's
    /// KPIs and trend need the figures, not the visits.
    ///
    /// The two key off different dates on purpose: revenue counts when the
    /// fee was paid, attendance counts when the patient was seen.
    /// </summary>
    public async Task<(Dictionary<DateTime, decimal> Fees, Dictionary<DateTime, int> Patients)>
        GetDailyOpdTotalsAsync(DateTime from, DateTime to)
    {
        await using var db = await factory.CreateDbContextAsync();
        var start = from.Date;
        var end = to.Date.AddDays(1);

        var fees = await db.Visits.AsNoTracking()
            .Where(v => !v.IsDeleted && v.FeePaid && v.FeePaidOn != null
                     && v.FeePaidOn >= start && v.FeePaidOn < end)
            .GroupBy(v => v.FeePaidOn!.Value.Date)
            .Select(g => new { Day = g.Key, Fee = g.Sum(v => v.Fee - v.FeeConcession) })
            .ToListAsync();

        var seen = await db.Visits.AsNoTracking()
            .Where(v => !v.IsDeleted && v.Status != VisitStatus.Cancelled
                     && v.ScheduledOn >= start && v.ScheduledOn < end)
            .GroupBy(v => v.ScheduledOn.Date)
            .Select(g => new { Day = g.Key, Count = g.Count() })
            .ToListAsync();

        return (fees.ToDictionary(f => f.Day, f => f.Fee),
                seen.ToDictionary(s => s.Day, s => s.Count));
    }

    public async Task<Visit?> GetVisitAsync(Guid id)
    {
        await using var db = await factory.CreateDbContextAsync();

        return await db.Visits
            .AsNoTracking()
            .AsSplitQuery()
            .Include(v => v.Patient)
            .Include(v => v.Doctor)
            .Include(v => v.Prescription)
            .Include(v => v.DiagnosticRequests)
            // The payment a review rides on, so the slip can quote the receipt
            // number the money was actually taken on.
            .Include(v => v.FeeWaivedAgainstVisit)
            .FirstOrDefaultAsync(v => v.Id == id);
    }

    /// <summary>
    /// Books a visit and allocates the next token for that day. <paramref name="appointmentId"/>
    /// is set only when this visit is the check-in of a previously booked
    /// <c>Appointment</c> (the Appointments module's <c>General</c> context) —
    /// null for the ordinary walk-in flow, which this parameter leaves
    /// completely unchanged.
    ///
    /// <paramref name="feeWaivedAgainstVisitId"/> marks the visit as a free review
    /// riding on an earlier paid one (see <see cref="FindFeeCoverAsync"/>). The API
    /// never takes it from a client — the controllers look the cover up themselves
    /// — so a caller cannot claim a free visit it is not owed.
    /// </summary>
    public async Task<Visit> BookVisitAsync(
        Guid patientId, Guid doctorId, DateTime scheduledOn, string? complaint, decimal fee,
        Guid? appointmentId = null, Guid? feeWaivedAgainstVisitId = null, PackageConsultationCover? package = null)
    {
        await using var db = await factory.CreateDbContextAsync();

        // A review rides on an earlier paid visit; otherwise a package's
        // consultation was paid for on the package bill. Either way no fee.
        if (feeWaivedAgainstVisitId is not null) package = null;
        if (package is not null) fee = 0;

        var from = scheduledOn.Date;
        var to = from.AddDays(1);
        // Each doctor counts from 1 every day: DRVL-1, DRVL-2 ... beside DRAK-1, DRAK-2.
        var lastToken = await db.Visits
            .Where(v => v.DoctorId == doctorId && v.ScheduledOn >= from && v.ScheduledOn < to)
            .MaxAsync(v => (int?)v.TokenNo) ?? 0;
        var prefix = await TokenPrefixAsync(db, doctorId);

        var visit = new Visit
        {
            VisitNo = await NumberService.NextAsync(db, NumberService.Visit),
            TokenNo = lastToken + 1,
            TokenCode = TokenCodes.Format(prefix, lastToken + 1),
            PatientId = patientId,
            DoctorId = doctorId,
            ScheduledOn = scheduledOn,
            Complaint = complaint,
            Fee = fee,
            Status = VisitStatus.Booked,
            AppointmentId = appointmentId,
            FeeWaivedAgainstVisitId = feeWaivedAgainstVisitId,
            PackageBillId = package is { FromLabOrder: false } ? package.Id : null,
            PackageLabOrderId = package is { FromLabOrder: true } ? package.Id : null
        };

        db.Visits.Add(visit);
        await db.SaveChangesAsync();

        logger.LogInformation("Visit {VisitNo} booked, token {Token} for {ScheduledOn}.",
            visit.VisitNo, visit.TokenCode, scheduledOn);

        return visit;
    }

    /// <summary>The doctor's token prefix, made from their name (and saved) the first time
    /// a doctor without one is booked.</summary>
    private static async Task<string?> TokenPrefixAsync(AppDbContext db, Guid doctorId)
    {
        var doctor = await db.Doctors.FirstOrDefaultAsync(d => d.Id == doctorId);
        if (doctor is null) return null;
        if (!string.IsNullOrWhiteSpace(doctor.TokenPrefix)) return doctor.TokenPrefix;

        var taken = await db.Doctors.Where(d => d.Id != doctorId && d.TokenPrefix != null)
            .Select(d => d.TokenPrefix!).ToListAsync();
        doctor.TokenPrefix = TokenCodes.MakeUnique(TokenCodes.DerivePrefix(doctor.Name), taken);
        return doctor.TokenPrefix;
    }

    /// <summary>
    /// The paid visit whose fee still covers this patient seeing this doctor on
    /// <paramref name="onDate"/>, or null if they have to pay.
    ///
    /// Day-wise throughout: the stored window is a date, the comparison is
    /// against a date, and nothing here looks at a clock. A patient who paid at
    /// 9pm on the 1st with a seven-day cover is still covered at 8am on the 8th.
    ///
    /// Matched on the same doctor, deliberately — a fee paid to one doctor does
    /// not buy a free visit to their colleague. Cancelled visits are excluded,
    /// though a paid visit cannot be cancelled anyway (see <see cref="Visit.CanCancel"/>),
    /// which is what stops a review ever pointing at a payment that vanished.
    /// </summary>
    /// <param name="onDate">
    /// The day of the visit being booked, not today — booking on the 2nd for
    /// the 20th is outside a window that closes on the 8th, and charging it as
    /// free because it was *booked* in time would give the cover away.
    /// </param>
    public async Task<Visit?> FindFeeCoverAsync(Guid patientId, Guid doctorId, DateTime onDate)
    {
        var day = onDate.Date;

        await using var db = await factory.CreateDbContextAsync();

        return await db.Visits
            .AsNoTracking()
            .Where(v => !v.IsDeleted
                        && v.PatientId == patientId
                        && v.DoctorId == doctorId
                        && v.FeePaid
                        && v.Status != VisitStatus.Cancelled
                        && v.FreeFollowUpUntil != null
                        && v.FreeFollowUpUntil >= day)
            .OrderByDescending(v => v.FeePaidOn)
            .FirstOrDefaultAsync();
    }

    /// <summary>
    /// The cover to apply to a booking that is being made for <paramref name="fee"/>:
    /// only when that doctor runs a validity window at all, and only when the fee
    /// was left at nothing — typing a fee back in is the desk saying "this one is
    /// chargeable" (a new complaint inside the window), and that judgement is theirs.
    /// This is what the controllers call, so the decision is made on the server.
    /// </summary>
    public async Task<Visit?> FindCoverForBookingAsync(Guid patientId, Guid doctorId, DateTime onDate, decimal fee)
    {
        if (fee > 0) return null;

        await using var db = await factory.CreateDbContextAsync();
        var validDays = await db.Doctors.Where(d => d.Id == doctorId).Select(d => d.OpdValidDays).FirstOrDefaultAsync();
        if (validDays <= 0) return null;

        return await FindFeeCoverAsync(patientId, doctorId, onDate);
    }

    /// <summary>
    /// The package whose consultation this patient can still use with this
    /// doctor on <paramref name="onDate"/>, or null: a health package on a
    /// diagnostic bill, or a pathology lab package on a lab order.
    ///
    /// A consultation is unused until a visit that is not cancelled points at
    /// the bill or order, so cancelling that visit gives the consultation back.
    /// Oldest package first: the one closest to running out is used first.
    /// </summary>
    public async Task<PackageConsultationCover?> FindPackageCoverAsync(Guid patientId, Guid doctorId, DateTime onDate)
    {
        var day = onDate.Date;
        var next = day.AddDays(1);
        await using var db = await factory.CreateDbContextAsync();

        var live = db.Visits.Where(v => v.Status != VisitStatus.Cancelled);
        var usedBills = live.Where(v => v.PackageBillId != null).Select(v => v.PackageBillId!.Value);
        var usedOrders = live.Where(v => v.PackageLabOrderId != null).Select(v => v.PackageLabOrderId!.Value);

        var bill = await db.DiagnosticBills.AsNoTracking()
            .Where(b => b.PatientId == patientId
                        && b.PackageId != null
                        && b.PackageIncludesConsultation
                        && (b.PackageDoctorId == null || b.PackageDoctorId == doctorId)
                        && b.BillDate < next
                        && (b.PackageValidUntil == null || b.PackageValidUntil >= day)
                        && !usedBills.Contains(b.Id))
            .OrderBy(b => b.BillDate)
            .Select(b => new PackageConsultationCover(b.Id, false, b.BillNo, b.PackageName ?? "Health package", b.BillDate, b.PackageValidUntil))
            .FirstOrDefaultAsync();

        var order = await db.LabOrders.AsNoTracking()
            .Where(o => o.PatientId == patientId
                        && o.PackageId != null
                        && o.PackageIncludesConsultation
                        && (o.PackageDoctorId == null || o.PackageDoctorId == doctorId)
                        && o.OrderDate < next
                        && (o.PackageValidUntil == null || o.PackageValidUntil >= day)
                        && !usedOrders.Contains(o.Id))
            .OrderBy(o => o.OrderDate)
            .Select(o => new PackageConsultationCover(o.Id, true, o.OrderNo, o.PackageName ?? "Lab package", o.OrderDate, o.PackageValidUntil))
            .FirstOrDefaultAsync();

        if (bill is null) return order;
        if (order is null) return bill;
        return order.BillDate < bill.BillDate ? order : bill;
    }

    /// <param name="reason">Required to cancel a token: it goes into the audit log.</param>
    public async Task SetStatusAsync(Guid visitId, VisitStatus status, string? reason = null, string? by = null)
    {
        await using var db = await factory.CreateDbContextAsync();
        var visit = await db.Visits.Include(v => v.Patient).FirstOrDefaultAsync(v => v.Id == visitId);
        if (visit is null) return;

        // Refused here and not only on screen: a paid or completed visit has a
        // numbered receipt or a consultation hanging off it, and cancelling
        // would strand them against a visit the register says never happened.
        if (status == VisitStatus.Cancelled && !visit.CanCancel)
        {
            var why = visit.FeePaid
                ? $"the fee has already been taken{(string.IsNullOrWhiteSpace(visit.FeeReceiptNo) ? "" : $" on receipt {visit.FeeReceiptNo}")}"
                : $"it is already {visit.Status.ToString().ToLowerInvariant()}";

            throw new InvalidOperationException(
                $"Token {visit.TokenCode} cannot be cancelled — {why}.");
        }

        // A doctor sees one patient at a time. The queue used to let a second
        // tile be moved to In consultation while the first was still open, and
        // the board then claimed something that cannot physically happen —
        // with both patients' notes reachable at once and no way to tell which
        // consultation a prescription belonged to. Refused in the service so
        // it holds for a second receptionist on another machine too, not only
        // for the screen that happens to be showing the first one.
        if (status == VisitStatus.InConsultation && visit.Status != VisitStatus.InConsultation)
        {
            var day = visit.ScheduledOn.Date;
            var busy = await db.Visits
                .Where(v => !v.IsDeleted
                         && v.Id != visit.Id
                         && v.DoctorId == visit.DoctorId
                         && v.ScheduledOn >= day && v.ScheduledOn < day.AddDays(1)
                         && v.Status == VisitStatus.InConsultation)
                .Select(v => new { v.TokenCode, PatientName = v.Patient.Name })
                .FirstOrDefaultAsync();

            if (busy is not null)
                throw new InvalidOperationException(
                    $"That doctor is already in consultation with {busy.PatientName} (token {busy.TokenCode}). " +
                    "Complete that consultation, or send it back to waiting, before starting this one.");
        }

        if (status == VisitStatus.Cancelled && visit.Status != VisitStatus.Cancelled)
        {
            var why = AuditLog.RequireReason(reason, $"token {visit.TokenCode} is being cancelled");
            AuditLog.Cancelled(db, clock.Now, by, "OPD", "Token cancelled", visit.Id,
                $"Token {visit.TokenCode} · {visit.VisitNo}", visit.PatientId, visit.Patient?.Name, 0, why);
        }

        visit.Status = status;
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Records the consultation fee and allocates a receipt number. Collecting
    /// twice is a no-op so a double click cannot burn a number or restate the date.
    /// </summary>
    /// <param name="amount">
    /// What was actually taken, when it differs from what was quoted at booking
    /// — a follow-up seen at half fee, a rounding down, a family concession.
    /// Null keeps the booked fee. The receipt must say what changed hands, so
    /// this writes the visit's fee as well as the receipt.
    /// </param>
    public async Task<Visit?> CollectFeeAsync(
        Guid visitId, PaymentMode mode = PaymentMode.Cash, decimal? amount = null, string? transactionNo = null,
        ConcessionGrant? concession = null)
    {
        await using var db = await factory.CreateDbContextAsync();

        var visit = await db.Visits
            .Include(v => v.Patient)
            .Include(v => v.Doctor)
            .FirstOrDefaultAsync(v => v.Id == visitId);

        if (visit is null) return null;
        if (visit.FeePaid) return visit;

        // Refused here and not only on screen, like cancelling: a review owes
        // nothing, and taking money on it would burn a receipt number against a
        // visit the register records as free. The desk charges a return for a
        // new complaint by typing a fee at booking, which makes it an ordinary
        // visit — not by collecting afterwards.
        if (visit.IsReview)
            throw new InvalidOperationException(
                $"Token {visit.TokenCode} is a review inside the doctor's OPD validity window — no fee is due.");
        if (visit.IsPackageConsultation)
            throw new InvalidOperationException(
                $"Token {visit.TokenCode} is a package's consultation, already paid for with the package — no fee is due.");

        // A negative fee is not a concession, it is a typo, and it would print a
        // receipt the clinic owes money on.
        if (amount is { } corrected && corrected >= 0 && corrected != visit.Fee)
        {
            logger.LogInformation("Fee on {VisitNo} corrected at the desk: {Old:0.00} -> {New:0.00}.",
                visit.VisitNo, visit.Fee, corrected);
            visit.Fee = corrected;
        }

        // A concession off the fee, checked against the OPD limit in Settings.
        if (concession is not null)
        {
            var approved = ConcessionRules.Check(concession, visit.Fee);
            visit.FeeConcession = approved.Amount;
            visit.FeeConcessionReason = approved.Reason;
            visit.FeeConcessionBy = approved.By;
        }

        visit.FeePaid = true;
        visit.FeeReceiptNo = await NumberService.NextAsync(db, NumberService.FeeReceipt);
        visit.FeePaidOn = clock.Now;
        visit.FeePaymentMode = mode;
        visit.FeeTransactionNo = string.IsNullOrWhiteSpace(transactionNo) ? null : transactionNo.Trim();

        // The window this payment buys, fixed here and never recomputed. Dated
        // from the day the money arrived rather than the day the visit was
        // booked, because a patient who books on Monday and pays on Thursday
        // was told "seven days" on Thursday.
        //
        // Only a payment opens a window. If a review re-anchored it the cover
        // would roll forward every visit and never end.
        var validDays = visit.Doctor?.OpdValidDays ?? 0;
        if (validDays > 0 && !visit.IsReview)
        {
            visit.FreeFollowUpUntil = visit.FeePaidOn.Value.Date.AddDays(validDays);
            logger.LogInformation("Fee on {VisitNo} covers return visits to {Doctor} until {Until:dd MMM yyyy} ({Days} days).",
                visit.VisitNo, visit.Doctor!.Name, visit.FreeFollowUpUntil, validDays);
        }

        await db.SaveChangesAsync();

        logger.LogInformation("Receipt {ReceiptNo} for {Amount:0.00} ({Mode}) against visit {VisitNo}, concession {Concession:0.00}.",
            visit.FeeReceiptNo, visit.FeeNet, mode, visit.VisitNo, visit.FeeConcession);

        return visit;
    }

    /// <summary>Saves the consultation and replaces the prescription and the
    /// requested-tests list in one step.</summary>
    public async Task SaveConsultationAsync(
        Visit edited, IEnumerable<PrescriptionItem> prescription,
        IEnumerable<VisitDiagnosticRequest> diagnosticRequests, bool complete)
    {
        var items = prescription.ToList();
        var tests = diagnosticRequests.ToList();

        await using var db = await factory.CreateDbContextAsync();

        var visit = await db.Visits.AsSplitQuery().Include(v => v.Prescription).Include(v => v.DiagnosticRequests)
                                   .FirstOrDefaultAsync(v => v.Id == edited.Id)
                    ?? throw new InvalidOperationException("Visit not found.");

        visit.Complaint = edited.Complaint;
        visit.Diagnosis = edited.Diagnosis;
        visit.Notes = edited.Notes;
        visit.CaseNotes = edited.CaseNotes;
        visit.WeightKg = edited.WeightKg;
        visit.BloodPressure = edited.BloodPressure;
        visit.TemperatureF = edited.TemperatureF;
        visit.HeightCm = edited.HeightCm;
        visit.HeartRateBpm = edited.HeartRateBpm;
        visit.Spo2Percent = edited.Spo2Percent;
        // A package consultation stays free: it was paid for on the package bill.
        visit.Fee = visit.IsPackageConsultation ? 0 : edited.Fee;
        visit.FollowUpOn = edited.FollowUpOn;

        db.PrescriptionItems.RemoveRange(visit.Prescription);

        foreach (var item in items)
        {
            db.PrescriptionItems.Add(new PrescriptionItem
            {
                VisitId = visit.Id,
                ProductId = item.ProductId,
                MedicineName = item.MedicineName,
                Dosage = item.Dosage,
                Frequency = item.Frequency,
                Days = item.Days,
                Quantity = item.Quantity,
                Instructions = item.Instructions,
                Form = item.Form
            });
        }

        db.VisitDiagnosticRequests.RemoveRange(visit.DiagnosticRequests);

        foreach (var test in tests)
        {
            db.VisitDiagnosticRequests.Add(new VisitDiagnosticRequest
            {
                VisitId = visit.Id,
                TestId = test.TestId,
                TestName = test.TestName
            });
        }

        if (complete) visit.Status = VisitStatus.Completed;

        await db.SaveChangesAsync();
    }
}
