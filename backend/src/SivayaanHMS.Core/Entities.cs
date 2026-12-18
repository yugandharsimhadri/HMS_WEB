namespace SivayaanHMS.Core;

public abstract class BaseEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Every row belongs to exactly one clinic. Set by the API layer
    /// from the caller's tenant claim, never accepted from the client, and
    /// enforced everywhere by a single global EF Core query filter on
    /// AppDbContext rather than per-query — see SAAS_MIGRATION.md decision 1.
    /// Required (not nullable): there is no such thing as a tenant-less row
    /// in this system.</summary>
    public Guid TenantId { get; set; }

    /// <summary>Concurrency token. The desktop app never needed one — one
    /// user, one process, last-write-wins was invisible. On the web, two
    /// people can open the same case at once; EF Core throws
    /// DbUpdateConcurrencyException on a stale save instead of silently
    /// discarding one of their edits. See SAAS_MIGRATION.md finding 3.</summary>
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? UpdatedAt { get; set; }
    public bool IsDeleted { get; set; }

    /// <summary>Who created this row, when login is on. Null for everything
    /// written before login existed, and null forever after too if login is
    /// never switched on — that is a normal, permanent state, not a gap to
    /// fill in. Not a foreign key on purpose: a plain column here avoids a
    /// navigation property and a delete-behaviour decision on every one of
    /// the twenty-odd entity types that inherit this, for a value that is
    /// read back by a simple lookup wherever it is actually shown.</summary>
    public Guid? CreatedByUserId { get; set; }

    /// <summary>Who last saved this row — which, since this app deletes by
    /// setting <see cref="IsDeleted"/> rather than removing the row, doubles
    /// as "who deleted it" for anything not otherwise edited in between.</summary>
    public Guid? UpdatedByUserId { get; set; }
}

// ── OPD ────────────────────────────────────────────────────────────────────

public class Patient : BaseEntity
{
    public string PatientNo { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;

    /// <summary>A second number to try for follow-ups and reminders - a
    /// parent's other phone, a neighbour's. Shown beside the main one; never
    /// used to find the patient, which stays the main phone's job.</summary>
    public string? AlternatePhone { get; set; }

    /// <summary>The phone's digits only - spaces, dashes and the + gone - <b>written backwards</b>,
    /// kept by the database (a generated column). Backwards because a search by number matches
    /// the end of the number ("ends with 9876543210", whatever the +91 or 0 in front), and the
    /// end of a number is the start of this, which an ordinary index finds directly.
    /// Read-only: never set it, and it is not sent to the screens.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string PhoneDigitsReversed { get; private set; } = string.Empty;
    public Gender Gender { get; set; } = Gender.Male;

    /// <summary>In years. Kept as a stored value even when a DOB is on file —
    /// computed from it at save time — so every existing Age reader (queue
    /// tiles, receipts, search results) keeps working unchanged.</summary>
    public int Age { get; set; }

    /// <summary>Months over the whole years, 0-11. Optional, and mostly for infants and small
    /// children, for whom "1 year" can mean twelve months or twenty-three. Zero when not given;
    /// computed with <see cref="Age"/> when a date of birth is on file.</summary>
    public int AgeMonths { get; set; }

    /// <summary>The age as it is printed and shown: "4Y 6M", "4Y", or "6M" for a baby under a
    /// year. Never stored - it is <see cref="Age"/> and <see cref="AgeMonths"/> read together.</summary>
    public string AgeText => FormatAge(Age, AgeMonths);

    /// <summary>Optional; when given, Age is calculated from it rather than
    /// typed. One of DateOfBirth or Age is required, not both.</summary>
    public DateTime? DateOfBirth { get; set; }

    public string? BloodGroup { get; set; }

    /// <summary>Optional, and only meaningful under 18 — nobody is asked for
    /// their own guardian's name once they are an adult.</summary>
    public string? GuardianName { get; set; }

    public string? Address { get; set; }
    public string? Allergies { get; set; }

    public ICollection<Visit> Visits { get; set; } = [];

    public string Display => $"{Name} ({AgeText} {Gender.ToString()[0]}) · {Phone}";

    public static string FormatAge(int years, int months)
        => years > 0 && months > 0 ? $"{years}Y {months}M"
         : years > 0 ? $"{years}Y"
         : months > 0 ? $"{months}M"
         : "0Y";

    /// <summary>Whole years between a date of birth and today.</summary>
    public static int AgeFromDob(DateTime dob)
    {
        var today = DateTime.Today;
        var age = today.Year - dob.Year;
        if (dob.Date > today.AddYears(-age)) age--;
        return Math.Max(0, age);
    }

    /// <summary>Whole years and the months over them, between a date of birth and today.</summary>
    public static (int Years, int Months) AgePartsFromDob(DateTime dob)
    {
        var today = DateTime.Today;
        var months = (today.Year - dob.Year) * 12 + today.Month - dob.Month;
        if (today.Day < dob.Day) months--;
        months = Math.Max(0, months);
        return (months / 12, months % 12);
    }
}

public class Doctor : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string? RegistrationNo { get; set; }

    /// <summary>The doctor's first speciality, in the master's order. A doctor
    /// may have several (<see cref="DoctorSpecialityAssignment"/>); this one is
    /// kept for anything that wants a single answer. Every doctor already on file
    /// was given General Physician when the master arrived.</summary>
    public Guid? SpecialityId { get; set; }

    /// <summary>Every speciality the doctor has, from the clinic's speciality
    /// master. Filled by the doctor list (not stored on this row; the links are
    /// <see cref="DoctorSpecialityAssignment"/> rows).</summary>
    public List<Guid> SpecialityIds { get; set; } = [];

    /// <summary>The specialities' names as they print on receipts and
    /// prescriptions - "General Physician, Gynecology &amp; Obstetrics". Built by
    /// the server from the master - never typed - and kept in step when the
    /// master is renamed.</summary>
    public string? Speciality { get; set; }

    public string? Phone { get; set; }
    public decimal ConsultationFee { get; set; }

    /// <summary>What this doctor's tokens start with - "DRVL" gives DRVL-1, DRVL-2 ...
    /// Made from the name the first time it is needed, and editable; no two doctors share one.
    /// See <see cref="TokenCodes"/>.</summary>
    public string? TokenPrefix { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// Degrees as they should print beside the name — "MBBS, MD (Paediatrics)".
    /// Free text on purpose: Indian qualifications do not fit a fixed list, and
    /// a doctor who cannot print their own degrees correctly will not use the
    /// field at all.
    /// </summary>
    public string? Qualification { get; set; }

    /// <summary>
    /// How many days one consultation fee covers with this doctor.
    ///
    /// Set to 7 and a patient who pays today may come back to the same doctor
    /// free until the seventh day after — the common Indian arrangement, and it
    /// is per doctor because it is the doctor's own money being given away.
    /// Zero turns it off entirely and every visit is charged, which is the
    /// default and what every existing doctor gets on upgrade.
    /// </summary>
    public int OpdValidDays { get; set; }

    /// <summary>Name with degrees, the way a receipt or prescription carries it.</summary>
    public string NameWithQualification => string.IsNullOrWhiteSpace(Qualification)
        ? Name
        : $"{Name}, {Qualification}";
}

/// <summary>
/// One OPD appointment. Booking and visit are deliberately the same record — a
/// booking that the patient turns up for simply moves Booked → Waiting, so the
/// front desk never re-keys anything.
/// </summary>
public class Visit : BaseEntity
{
    public string VisitNo { get; set; } = string.Empty;
    /// <summary>This doctor's number for the day, from 1.</summary>
    public int TokenNo { get; set; }
    /// <summary>The token as it is called and printed - "DRVL-1". Kept as written at booking, so
    /// renaming the doctor's prefix later does not change a token already handed out.</summary>
    public string TokenCode { get; set; } = string.Empty;
    public DateTime ScheduledOn { get; set; }
    public VisitStatus Status { get; set; } = VisitStatus.Booked;

    public Guid PatientId { get; set; }
    public Patient Patient { get; set; } = null!;

    public Guid DoctorId { get; set; }
    public Doctor Doctor { get; set; } = null!;

    public string? Complaint { get; set; }
    public string? Diagnosis { get; set; }
    /// <summary>Advice to the patient; prints as "Advice".</summary>
    public string? Notes { get; set; }
    /// <summary>The doctor's case notes - examination findings, impressions - printed on the
    /// prescription under the diagnosis, apart from the advice.</summary>
    public string? CaseNotes { get; set; }

    // Vitals — all optional, entered only if the clinic bothers with them.
    public decimal? WeightKg { get; set; }
    public string? BloodPressure { get; set; }
    public decimal? TemperatureF { get; set; }
    public decimal? HeightCm { get; set; }
    public int? HeartRateBpm { get; set; }
    public int? Spo2Percent { get; set; }

    public decimal Fee { get; set; }

    /// <summary>Taken off the fee when it is collected, capped by Settings, with a reason.</summary>
    public decimal FeeConcession { get; set; }
    public string? FeeConcessionReason { get; set; }
    public string? FeeConcessionBy { get; set; }

    /// <summary>What the patient actually paid: the fee less any concession.</summary>
    public decimal FeeNet => Math.Max(0, Fee - FeeConcession);
    public bool FeePaid { get; set; }

    // A receipt has to carry its own number and date, or it cannot be reprinted
    // or reconciled against the day's collection.
    public string? FeeReceiptNo { get; set; }
    public DateTime? FeePaidOn { get; set; }
    public PaymentMode? FeePaymentMode { get; set; }

    /// <summary>UPI/card reference, for reconciling against the payment
    /// gateway or bank statement. Never required — a lot of desks still take
    /// a phone screenshot as proof and move on.</summary>
    public string? FeeTransactionNo { get; set; }

    /// <summary>
    /// The last day this payment covers a return to the same doctor, or null
    /// when the doctor charges every visit.
    ///
    /// Worked out once, when the money is actually taken, from the doctor's
    /// <see cref="Doctor.OpdValidDays"/> — never recomputed afterwards. Two
    /// reasons. The patient was told "come back within seven days" and it is
    /// printed on their receipt, so it is a promise, not a running calculation;
    /// and a doctor who later changes seven to fifteen, or turns the scheme
    /// off, must not silently revoke or extend a window already given. It also
    /// means the day-wise arithmetic happens in exactly one place.
    /// </summary>
    public DateTime? FreeFollowUpUntil { get; set; }

    /// <summary>
    /// The paid visit this one rides on, when it is a review inside that
    /// visit's <see cref="FreeFollowUpUntil"/> window. Null on an ordinary
    /// visit, which is every visit until a doctor turns the scheme on.
    ///
    /// A real link rather than a flag, so the receipt can quote the number of
    /// the receipt actually paid and the desk can answer "which payment was
    /// this free against?" months later.
    /// </summary>
    public Guid? FeeWaivedAgainstVisitId { get; set; }
    public Visit? FeeWaivedAgainstVisit { get; set; }

    public DateTime? FollowUpOn { get; set; }

    /// <summary>Set when this visit was created by checking in an
    /// <see cref="Appointment"/> rather than as a walk-in — the reverse of
    /// that appointment's own <see cref="Appointment.LinkedRecordId"/>.
    /// Null for the ordinary walk-in flow, which is unchanged by
    /// Appointments existing at all.</summary>
    public Guid? AppointmentId { get; set; }

    public ICollection<PrescriptionItem> Prescription { get; set; } = [];

    /// <summary>Tests the doctor wants run, written down during the
    /// consultation the same way a medicine is — picked from the catalogue or
    /// typed free-text — and picked up later at the Diagnostics desk instead
    /// of being asked for again.</summary>
    public ICollection<VisitDiagnosticRequest> DiagnosticRequests { get; set; } = [];

    // ── Display helpers for the queue tiles ────────────────────────────────

    /// <summary>Still to be seen — everything that has not finished or been cancelled.</summary>
    public bool IsWaiting => Status is VisitStatus.Booked or VisitStatus.Waiting or VisitStatus.InConsultation;

    public string PatientLine => Patient is null
        ? ""
        : $"{Patient.AgeText} {Patient.Gender.ToString()[0]} · {ScheduledOn:HH:mm}";

    /// <summary>A return inside the paying visit's window — free, and not the
    /// same thing as a visit that simply has not paid yet.</summary>
    public bool IsReview => FeeWaivedAgainstVisitId is not null;

    /// <summary>The consultation a health package included — already paid for on
    /// that package's diagnostic bill. Found by the server when the visit is
    /// booked, never named by the client.</summary>
    public Guid? PackageBillId { get; set; }

    /// <summary>The same for a pathology lab package: the consultation it
    /// included, already paid for on that lab order. Found by the server, like
    /// <see cref="PackageBillId"/>; at most one of the two is set.</summary>
    public Guid? PackageLabOrderId { get; set; }

    public bool IsPackageConsultation => PackageBillId is not null || PackageLabOrderId is not null;

    /// <summary>
    /// Whether the money side of this visit is finished — paid, or free because
    /// it is a review or a package's consultation. The screens ask this rather than <see cref="FeePaid"/>,
    /// which on its own means only "still owes", and would put a Fee button on
    /// a review and chase it as an unpaid visit.
    /// </summary>
    public bool FeeSettled => FeePaid || IsReview || IsPackageConsultation;

    /// <summary>"New", "Review" or "Package", as the receipt prints it.</summary>
    public string VisitKind => IsReview ? "Review" : IsPackageConsultation ? "Package" : "New";

    public string FeeBadge => IsReview ? "Review · no fee" : IsPackageConsultation ? "Package · no fee" : FeePaid ? "Fee paid" : "Fee due";

    /// <summary>
    /// Whether there is still money to take. False on a review, which owes
    /// nothing, as well as on a visit already paid — the screen stops offering
    /// Fee in both cases, and for the same reason: there is nothing to collect.
    /// </summary>
    public bool CanCollectFee => !FeeSettled;

    /// <summary>
    /// Whether this visit may still be called off.
    ///
    /// Once the fee is taken a numbered receipt exists, and once the patient has
    /// been seen there is a consultation on record — cancelling either would
    /// leave a receipt or a prescription pointing at a visit the register says
    /// never happened. Refund and reversal are deliberately not part of this
    /// product, so the answer is simply no. <c>OpdService.SetStatusAsync</c>
    /// enforces the same rule server-side; this is what lets the screen stop
    /// offering it in the first place.
    /// </summary>
    public bool CanCancel => !FeePaid && Status is not (VisitStatus.Completed or VisitStatus.Cancelled);

    /// <summary>One line for the row layout, with no dangling separator when
    /// the complaint was left blank.</summary>
    public string RowSummary => string.IsNullOrWhiteSpace(Complaint)
        ? PatientLine
        : $"{PatientLine}  ·  {Complaint}";

    /// <summary>How long they have been sitting there, in words the desk uses.</summary>
    public string WaitedFor
    {
        get
        {
            if (!IsWaiting) return "";

            var minutes = (int)(DateTime.Now - ScheduledOn).TotalMinutes;
            return minutes switch
            {
                < 1 => "just arrived",
                < 60 => $"waiting {minutes}m",
                _ => $"waiting {minutes / 60}h {minutes % 60}m"
            };
        }
    }
}

public class PrescriptionItem : BaseEntity
{
    public Guid VisitId { get; set; }
    public Visit Visit { get; set; } = null!;

    /// <summary>Set when the drug was picked from the catalogue; null for free-text.</summary>
    public Guid? ProductId { get; set; }
    public Product? Product { get; set; }

    public string MedicineName { get; set; } = string.Empty;
    public string? Dosage { get; set; }
    public string? Frequency { get; set; }
    public int Days { get; set; }
    public int Quantity { get; set; }
    public string? Instructions { get; set; }

    /// <summary>Tablet, syrup, vaccine... as picked on the consultation screen.
    /// Null on lines written before it was recorded.</summary>
    public RxForm? Form { get; set; }
}

/// <summary>One test requested during a consultation — the diagnostics
/// equivalent of <see cref="PrescriptionItem"/>. Picked up at the
/// Diagnostics desk to build the actual bill; requesting one here does not
/// bill it by itself.</summary>
public class VisitDiagnosticRequest : BaseEntity
{
    public Guid VisitId { get; set; }
    public Visit Visit { get; set; } = null!;

    /// <summary>Set when chosen from the test catalogue; null for free-text —
    /// a test we do not run in-house, sent out but still worth recording.</summary>
    public Guid? TestId { get; set; }
    public DiagnosticTest? Test { get; set; }

    public string TestName { get; set; } = string.Empty;
    public string? Notes { get; set; }
}

// ── Appointments ─────────────────────────────────────────────────────────
//
// Generic booking infrastructure every clinical module can use — OPD's own
// walk-in flow (BookVisitViewModel) is completely unchanged by this existing;
// an Appointment is a second, optional way to arrive at the same working
// record a module already produces (a Visit, a DentalCase, a LabOrder, …).

/// <summary>
/// A booked-ahead intent to be seen — "next Tuesday", not right now — kept
/// deliberately separate from the record a module actually works from
/// (<see cref="Visit"/> for OPD, <c>DentalCase</c> for Dentist, <c>LabOrder</c>
/// for Pathology Lab) so booking ahead never creates a queue entry before the
/// patient has actually arrived.
/// </summary>
public class Appointment : BaseEntity
{
    public string AppointmentNo { get; set; } = string.Empty;

    public Guid PatientId { get; set; }
    public Patient Patient { get; set; } = null!;

    // Copied from the patient so the daily list reads without a join. Unlike a
    // bill, an appointment is not a document that must keep the old details:
    // editing the patient updates these too (PatientsController.Save), so the
    // list, the slip and a reminder carry the name and number on file now.
    public string PatientName { get; set; } = string.Empty;
    public string PatientPhone { get; set; } = string.Empty;

    public Guid DoctorId { get; set; }
    public Doctor Doctor { get; set; } = null!;
    public string DoctorName { get; set; } = string.Empty;

    public DateTime ScheduledOn { get; set; }
    public int DurationMinutes { get; set; } = 15;

    /// <summary>Which module this was booked for — decides what check-in
    /// actually creates. See <see cref="LinkedRecordId"/>.</summary>
    public AppointmentModuleContext ModuleContext { get; set; } = AppointmentModuleContext.General;

    public AppointmentStatus Status { get; set; } = AppointmentStatus.Scheduled;

    public string? Reason { get; set; }
    public string? Notes { get; set; }

    /// <summary>Set when this appointment was created by rescheduling an
    /// earlier one — the old row is marked <see cref="AppointmentStatus.Rescheduled"/>
    /// rather than mutated in place, so the original time stays on record
    /// instead of being silently overwritten.</summary>
    public Guid? RescheduledFromId { get; set; }

    /// <summary>
    /// Set once checked in — an advisory pointer, not a queried foreign key,
    /// into whichever table <see cref="ModuleContext"/> says it points at
    /// (<see cref="Visit"/>, a Dentist <c>DentalCase</c>, a Pathology Lab
    /// <c>LabOrder</c>). Only ever read back to jump straight to "the record
    /// this appointment turned into"; never joined against in a query, so it
    /// does not need a different typed FK per module.
    /// </summary>
    public Guid? LinkedRecordId { get; set; }

    /// <summary>When the WhatsApp welcome for this booking went out, or null if it has not.</summary>
    public DateTime? WelcomeSentAt { get; set; }

    /// <summary>Still to be seen — mirrors <see cref="Visit.IsWaiting"/>'s
    /// own reasoning for the pre-check-in list.</summary>
    public bool IsPending => Status is AppointmentStatus.Scheduled;
}

/// <summary>
/// One row on the shared Reminders screen — a follow-up visit, an upcoming
/// appointment, a vaccine dose due, or a dental sitting due, all read
/// together by date rather than each module keeping its own separate list.
/// <see cref="Channel"/> exists purely so that turning on WhatsApp or email
/// later is "send instead of just log" — no messaging integration is built
/// today, this table is only the seam it will plug into.
/// </summary>
public class ReminderLog : BaseEntity
{
    public ReminderSourceKind SourceKind { get; set; }

    /// <summary>The Visit/Appointment/VaccinationRecord/DentalSitting id
    /// this reminder is about — not a typed FK, for the same reason
    /// <see cref="Appointment.LinkedRecordId"/> is not one.</summary>
    public Guid SourceId { get; set; }

    public Guid PatientId { get; set; }
    public Patient Patient { get; set; } = null!;

    public DateTime DueOn { get; set; }
    public ReminderChannel Channel { get; set; } = ReminderChannel.OnScreen;

    public DateTime? ActionedOn { get; set; }
    public string? ActionedBy { get; set; }

    /// <summary>
    /// When the desk decided this one is not worth chasing — set only for a
    /// dose that was already overdue when it appeared. Skipping is not the
    /// same as reminding: a reminded row stays on the screen showing who was
    /// called and when, whereas a skipped one leaves it, and the patient's
    /// next dose takes its place. Nothing is deleted, so a skip can be
    /// accounted for afterwards.
    /// </summary>
    public DateTime? SkippedOn { get; set; }
    public string? SkippedBy { get; set; }

    public bool IsActioned => ActionedOn is not null;
    public bool IsSkipped => SkippedOn is not null;
}

// ── Pharmacy ───────────────────────────────────────────────────────────────

public class Product : BaseEntity
{
    /// <summary>The brand on the pack — what a customer usually asks for.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// The drug itself, e.g. "Paracetamol 500mg" behind the brand "Calpol".
    /// Searched alongside the brand, because staff know medicines by both.
    /// </summary>
    public string? GenericName { get; set; }

    public string? Manufacturer { get; set; }

    /// <summary>
    /// The salts and strengths, e.g. "Paracetamol 500mg + Caffeine 30mg". What a
    /// pharmacist needs to substitute a brand that has run out.
    /// </summary>
    public string? Composition { get; set; }

    /// <summary>
    /// "Below 25°C", "2–8°C, do not freeze". Matters in a children's clinic:
    /// vaccines, insulin and some syrups are ruined by a warm shelf.
    /// </summary>
    public string? Storage { get; set; }

    /// <summary>
    /// How much of the drug is in one unit — "5 mg", "10 mg", "50 mg/5 ml".
    ///
    /// Its own field rather than part of the name, because one drug in five
    /// strengths is the normal case and the name alone cannot order them: a
    /// plain alphabetical sort puts "Cetirizine 10mg" above "Cetirizine 5mg",
    /// which puts the adult dose at the top of the list a counter picks a
    /// child's dose from. <see cref="StrengthValue"/> is what fixes that.
    ///
    /// Each strength stays its own Product. Batches, MRP, GST, HSN and stock
    /// are all per-strength, so a parent "Cetirizine" record would own nothing
    /// and could not be dispensed.
    /// </summary>
    public string? Strength { get; set; }

    /// <summary>
    /// The leading number in <see cref="Strength"/>, for ordering — 5 from
    /// "5 mg", 100 from "100 ml". Null when there is no number to find.
    ///
    /// Stored rather than computed so the database can sort by it; SQLite
    /// cannot order by a C# expression. Kept in step in PharmacyService.
    /// </summary>
    public decimal? StrengthValue { get; set; }

    /// <summary>Printed pack, e.g. "10 TAB" or "100 ML". Free text — shops describe packs their own way.</summary>
    public string? PackSize { get; set; }

    /// <summary>What one sellable unit is — a tablet, a bottle, a sachet.</summary>
    public DispensingUnit DispensingUnit { get; set; } = DispensingUnit.Tablet;

    /// <summary>
    /// Sellable units in one pack. There is no standard: strips come in 1, 3, 5,
    /// 10, 15 and more, and a syrup bottle is 1. Stock is counted in units so part
    /// of a strip can be sold, and each batch keeps the count it arrived with.
    /// </summary>
    /// <remarks>
    /// Clamped, because zero is never a legitimate pack. Rows written before the
    /// guards existed hold 0, which showed as "PER PACK 0" and made every
    /// quantity derived from it meaningless. Reading it as 1 keeps the arithmetic
    /// honest until the repair sweep corrects the stored value.
    /// </remarks>
    public int UnitsPerPack
    {
        get => Math.Max(1, _unitsPerPack);
        set => _unitsPerPack = Math.Max(1, value);
    }

    private int _unitsPerPack = 1;

    /// <summary>"10 tablets per strip", or just "bottle" when a pack is one unit.</summary>
    public string PackDescription => UnitsPerPack > 1
        ? $"{UnitsPerPack} {DispensingUnit.Name(UnitsPerPack)} per pack"
        : $"sold as single {DispensingUnit.Name(1)}";

    /// <summary>Off for anything that must leave the shop whole.</summary>
    public bool AllowLooseSale { get; set; } = true;
    public string HsnCode { get; set; } = "3004";
    public decimal GstRate { get; set; } = 12m;
    public DrugSchedule Schedule { get; set; } = DrugSchedule.None;
    public string? RackLocation { get; set; }
    public int ReorderLevel { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// Brand, maker and pack, normalised — trimmed, case-folded, whitespace
    /// collapsed. A unique index sits on this, so "Cetirizine 10mg" and
    /// "cetirizine  10MG" from the same maker cannot both exist. Kept as a
    /// stored column because a database constraint is a guarantee and a check in
    /// the screen is only a suggestion.
    /// </summary>
    public string SearchKey { get; set; } = "";

    /// <summary>
    /// Strength is part of the key, and has to be: a clinic that names all
    /// five Cetirizine records "Cetirizine" and separates them by strength
    /// alone would otherwise have the second one refused as a duplicate of
    /// the first. Two records genuinely identical in name, maker, pack *and*
    /// strength really are the same medicine twice.
    /// </summary>
    public static string KeyFor(string? name, string? manufacturer, string? packSize, string? strength = null)
    {
        static string Norm(string? value) =>
            string.Join(' ', (value ?? "").Trim().ToLowerInvariant()
                                          .Split(' ', StringSplitOptions.RemoveEmptyEntries));

        return $"{Norm(name)}|{Norm(manufacturer)}|{Norm(packSize)}|{Norm(strength)}";
    }

    public string BuildKey() => KeyFor(Name, Manufacturer, PackSize, Strength);

    /// <summary>
    /// A looser key than <see cref="SearchKey"/>, for *noticing* a medicine
    /// that has been entered twice rather than forbidding it.
    ///
    /// Same four parts, but with every space and mark removed instead of
    /// whitespace merely collapsed, so "syp Seezcold" and "syp seez cold"
    /// land on the same value. The real catalogue that prompted this held
    /// both, at two prices, because a price rise was entered as a new
    /// medicine instead of a new batch - and the strict key could not see it,
    /// since one spacebar makes two different strings.
    ///
    /// Deliberately NOT unique and deliberately not the stored constraint.
    /// Squashing is a guess: "Vitamin D3" and "VitaminD3" could in principle
    /// be two real products, and a clinic that already holds such a pair
    /// could not be migrated into a unique index at all. A guess belongs in a
    /// question to the person typing, never in a constraint.
    /// </summary>
    public static string NearKeyFor(string? name, string? manufacturer, string? packSize, string? strength)
    {
        static string Squash(string? value) =>
            new((value ?? "").ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

        return $"{Squash(name)}|{Squash(manufacturer)}|{Squash(packSize)}|{Squash(strength)}";
    }

    public string BuildNearKey() => NearKeyFor(Name, Manufacturer, PackSize, Strength);

    /// <summary>
    /// <see cref="NearKeyFor"/>, kept in step by the save. Indexed, not
    /// unique: it is how the screen finds what to ask about.
    /// </summary>
    public string NearKey { get; set; } = "";

    public ICollection<Batch> Batches { get; set; } = [];

    public int StockOnHand => Batches.Where(b => !b.IsDeleted).Sum(b => b.QtyOnHand);

    /// <summary>The batch that would actually be dispensed — nearest expiry with stock.
    /// Public because Pediatrics vaccination now sources its brand/batch/price
    /// straight from here too, the same batch a pharmacy sale would use,
    /// rather than collecting any of that a second time.</summary>
    public Batch? NextBatch => Batches
        .Where(b => !b.IsDeleted && b.QtyOnHand > 0)
        .OrderBy(b => b.ExpiryDate)
        .FirstOrDefault();

    /// <summary>What one unit costs, so the counter can quote without opening anything.</summary>
    public string UnitPriceLabel => NextBatch is { } b
        ? $"₹{b.UnitPrice:0.00}"
        : "—";

    /// <summary>The pack price behind it, shown only when a pack is more than one unit.</summary>
    public string PackPriceLabel => NextBatch is { } b && b.UnitsPerPack > 1
        ? $"₹{b.Mrp:0.00} / pack"
        : "";

    /// <summary>Blank rather than a dangling "rack" when no location is recorded.</summary>
    public string RackLabel => string.IsNullOrWhiteSpace(RackLocation) ? "" : $"rack {RackLocation}";
    /// <summary>How far under the reorder level current stock has fallen. Zero when not low.</summary>
    public int Shortage => Math.Max(0, ReorderLevel - StockOnHand);

    /// <summary>
    /// How the shelf stands, for anything that has to show it at a glance.
    ///
    /// In a column of figures a "0" looks exactly like a "10", and whether
    /// there is any left is the one thing on that screen somebody has to
    /// notice. Running low only means anything once a reorder level has been
    /// set, so a medicine without one is never called low — only empty.
    /// </summary>
    public StockLevel Level => StockOnHand <= 0 ? StockLevel.Empty
                             : Shortage > 0 ? StockLevel.Low
                             : StockLevel.Fine;
}

public enum StockLevel { Fine, Low, Empty }

/// <summary>
/// Stock is always batch-wise: MRP and expiry are printed on the strip and differ
/// between consignments of the same drug, so both must come from the batch.
/// </summary>
public class Batch : BaseEntity
{
    public Guid ProductId { get; set; }
    public Product Product { get; set; } = null!;

    public string BatchNo { get; set; } = string.Empty;
    public DateTime ExpiryDate { get; set; }

    /// <summary>The price printed on the pack. What a tax invoice must show.</summary>
    public decimal Mrp { get; set; }

    public decimal PurchaseRate { get; set; }

    /// <summary>Stock in base units, not packs.</summary>
    public int QtyOnHand { get; set; }

    /// <summary>
    /// Snapshotted from the product when the batch was received. A manufacturer
    /// changes pack size between consignments, and old stock has to keep pricing
    /// against the pack it actually came in.
    /// </summary>
    /// <remarks>Clamped for the same reason as on the product: zero is never a pack.</remarks>
    public int UnitsPerPack
    {
        get => Math.Max(1, _unitsPerPack);
        set => _unitsPerPack = Math.Max(1, value);
    }

    private int _unitsPerPack = 1;

    public string? SupplierName { get; set; }

    /// <summary>
    /// The supplier's bill this batch came in on. Without it the reconciliation
    /// list can show that something needs a bill but not whose, which is most of
    /// the work of reconciling.
    /// </summary>
    public string? SupplierInvoiceNo { get; set; }

    /// <summary>
    /// Packs received free on a scheme — the "+1" in 10+1. Captured at receiving
    /// and then lost, which overstated cost per unit on every margin figure: ten
    /// paid for and eleven received makes the real cost rate × 10 ÷ 11.
    /// </summary>
    public int FreePacks { get; set; }

    /// <summary>What a pack really cost, once free goods are counted.</summary>
    public decimal EffectivePackCost
    {
        get
        {
            var paid = QtyOnHand > 0 ? PurchaseRate : PurchaseRate;
            var packs = PacksReceived;

            return packs + FreePacks <= 0 ? paid : Round(paid * packs / (packs + FreePacks));
        }
    }

    /// <summary>Paid-for packs behind this batch, as far as it can be told.</summary>
    public int PacksReceived { get; set; }

    private static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    public DateTime ReceivedOn { get; set; } = DateTime.Today;

    /// <summary>
    /// Entered at the counter because the medicine was on the shelf but not in
    /// the system, rather than received against a supplier bill. Purchases will
    /// not tie out against sales until it is reconciled, so it is flagged rather
    /// than hidden — see the Stock to reconcile report.
    /// </summary>
    public bool IsProvisional { get; set; }

    public bool IsExpired => ExpiryDate.Date < DateTime.Today;

    public decimal UnitPrice => PackMath.UnitPrice(Mrp, UnitsPerPack);

    public string OnHand => PackMath.Describe(QtyOnHand, UnitsPerPack, Product?.PackSize, Product?.DispensingUnit.Name(QtyOnHand));

    public string Display => $"{BatchNo} · exp {ExpiryDate:MM'/'yy} · ₹{Mrp:0.00} · {OnHand} left";

    /// <summary>
    /// What can go back to the distributor. A broken strip cannot — so a batch
    /// with 47 of a ten-strip is four returnable strips and seven to write off,
    /// and the expiry report has to say so in those terms.
    /// </summary>
    public string Returnable
    {
        get
        {
            if (UnitsPerPack <= 1) return $"{QtyOnHand} sealed";

            var sealed_ = QtyOnHand / UnitsPerPack;
            var open = QtyOnHand % UnitsPerPack;

            return open == 0
                ? $"{sealed_} sealed"
                : $"{sealed_} sealed + {open} loose to write off";
        }
    }

    /// <summary>Days until it expires. Negative once it has.</summary>
    public int DaysToExpiry => (int)(ExpiryDate.Date - DateTime.Today).TotalDays;
}

public class StockEntry : BaseEntity
{
    public string EntryNo { get; set; } = string.Empty;
    public DateTime EntryDate { get; set; } = DateTime.Today;
    public string? SupplierName { get; set; }
    public string? SupplierInvoiceNo { get; set; }
    public decimal TotalAmount { get; set; }
    public string? Notes { get; set; }

    // Set when the entry came from a vendor file rather than being keyed in.
    // The invoice number is what stops the same bill being imported twice.
    public string? ImportedFile { get; set; }
    public string? ImportProfile { get; set; }
    public decimal NetAmount { get; set; }
    public decimal DiscountPercent { get; set; }

    public bool WasImported => ImportedFile is not null;

    /// <summary>
    /// Keyed at the counter to get a sale through, without a supplier bill
    /// behind it. Kept as a first-class entry so the stock has a document, and
    /// flagged so it can be reconciled against the real bill when it turns up.
    /// </summary>
    public bool IsProvisional { get; set; }

    /// <summary>Who keyed it. Blank for anything received the normal way.</summary>
    public string? EnteredBy { get; set; }

    public ICollection<StockEntryItem> Items { get; set; } = [];
}

/// <summary>
/// A vendor's own code for a medicine. Two suppliers call the same drug 000071
/// and 31435, so the mapping is per vendor. Recording it on the first import is
/// what makes every later import of that vendor match without being asked.
/// </summary>
public class VendorProductCode : BaseEntity
{
    public string VendorProfile { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;

    public Guid ProductId { get; set; }
    public Product Product { get; set; } = null!;
}

public class StockEntryItem : BaseEntity
{
    public Guid StockEntryId { get; set; }
    public StockEntry StockEntry { get; set; } = null!;

    public Guid ProductId { get; set; }
    public Product Product { get; set; } = null!;

    public string BatchNo { get; set; } = string.Empty;
    public DateTime ExpiryDate { get; set; }
    /// <summary>Packs received, as the vendor billed them.</summary>
    public int Quantity { get; set; }

    /// <summary>Scheme quantity (the "+1" in 10+1). Adds to stock, costs nothing.</summary>
    public int FreeQuantity { get; set; }

    /// <summary>Units in each pack received; multiplies into base-unit stock.</summary>
    public int UnitsPerPack { get; set; } = 1;

    public decimal PurchaseRate { get; set; }
    public decimal Mrp { get; set; }

    public decimal LineTotal => Quantity * PurchaseRate;

    /// <summary>Base units this line puts on the shelf, free goods included.</summary>
    public int UnitsReceived => (Quantity + FreeQuantity) * Math.Max(1, UnitsPerPack);
}

public class Sale : BaseEntity
{
    public string BillNo { get; set; } = string.Empty;
    public DateTime BillDate { get; set; } = DateTime.Now;

    /// <summary>Null for a walk-in cash sale — most counter sales have no patient record.</summary>
    public Guid? PatientId { get; set; }
    public Patient? Patient { get; set; }

    /// <summary>Set when the bill was raised from an OPD prescription.</summary>
    public Guid? VisitId { get; set; }
    public Visit? Visit { get; set; }

    public string CustomerName { get; set; } = "Guest";
    public string? DoctorName { get; set; }

    public decimal GrossAmount { get; set; }
    public decimal DiscountAmount { get; set; }
    /// <summary>Why the concession on this bill was given; required with one.</summary>
    public string? ConcessionReason { get; set; }
    /// <summary>Who gave it: the signed-in user.</summary>
    public string? ConcessionBy { get; set; }
    public decimal TaxableAmount { get; set; }
    public decimal CgstAmount { get; set; }
    public decimal SgstAmount { get; set; }
    public decimal RoundOff { get; set; }
    public decimal NetAmount { get; set; }

    public PaymentMode PaymentMode { get; set; } = PaymentMode.Cash;
    public SaleStatus Status { get; set; } = SaleStatus.Completed;

    /// <summary>UPI/card reference, for reconciling against the payment
    /// gateway or bank statement. Never required.</summary>
    public string? TransactionNo { get; set; }

    /// <summary>
    /// Whether this was issued as a tax invoice. Recorded on the bill rather than
    /// read from settings, so a reprint years later shows what was actually given
    /// to the customer even if the clinic has registered since.
    ///
    /// Not the same as "carries tax" — a registered clinic selling only zero-rated
    /// goods still issues a tax invoice.
    /// </summary>
    public bool IsTaxInvoice { get; set; }

    /// <summary>Set when the bill was put on an admitted patient's IP bill instead of being paid at the
    /// counter. No money was taken for it here; it is settled with the IP bill.</summary>
    public Guid? AdmissionId { get; set; }

    public ICollection<SaleItem> Items { get; set; } = [];
}

public class SaleItem : BaseEntity
{
    public Guid SaleId { get; set; }
    public Sale Sale { get; set; } = null!;

    public Guid ProductId { get; set; }
    public Guid BatchId { get; set; }

    // Denormalised so a reprinted bill always shows what was actually sold,
    // even if the product or batch is later edited.
    public string ProductName { get; set; } = string.Empty;
    public string BatchNo { get; set; } = string.Empty;
    public DateTime ExpiryDate { get; set; }
    public string HsnCode { get; set; } = string.Empty;

    /// <summary>Base units sold — 5 means five tablets, not five strips.</summary>
    public int Quantity { get; set; }

    /// <summary>Snapshotted so a reprint shows what the pack was at the time.</summary>
    public int UnitsPerPack { get; set; } = 1;

    public decimal Mrp { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal GstRate { get; set; }

    public decimal TaxableAmount { get; set; }
    public decimal GstAmount { get; set; }
    public decimal LineTotal { get; set; }

    /// <summary>"2 × 10 TAB + 5" for the printed bill.</summary>
    public string QuantityDescription => PackMath.Describe(Quantity, UnitsPerPack, PackLabel);

    public string? PackLabel { get; set; }
}

// ── Diagnostics ──────────────────────────────────────────────────────────

/// <summary>
/// One lab test the clinic can bill for. Category is plain text rather than
/// an enum on purpose — clinic staff add tests and categories from the Test
/// Master screen, and a fixed enum would mean a code change every time.
/// </summary>
public class DiagnosticTest : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public bool Active { get; set; } = true;

    /// <summary>The Pathology Lab report this test is run as. With the lab switched on, billing
    /// the test at Diagnostics puts it on the lab's worklist as that report, for the sample and
    /// results. Null: the lab report with exactly this test's name, if there is one; otherwise
    /// the test stays with Diagnostics (an X-ray, an ECG).</summary>
    public Guid? LabReportId { get; set; }
}

public class DiagnosticBill : BaseEntity
{
    public string BillNo { get; set; } = string.Empty;
    public DateTime BillDate { get; set; } = DateTime.Now;

    /// <summary>Always set — unlike a pharmacy sale, a diagnostic bill is
    /// always raised against a registered patient.</summary>
    public Guid PatientId { get; set; }
    public Patient Patient { get; set; } = null!;

    // Denormalised so history and a reprint still read correctly even if the
    // patient record is edited later — same reasoning as SaleItem.ProductName.
    public string PatientName { get; set; } = string.Empty;
    public string PatientNo { get; set; } = string.Empty;

    public decimal TotalAmount { get; set; }
    public decimal Discount { get; set; }
    /// <summary>Why the concession on this bill was given; required with one.</summary>
    public string? ConcessionReason { get; set; }
    /// <summary>Who gave it: the signed-in user.</summary>
    public string? ConcessionBy { get; set; }
    public decimal FinalAmount { get; set; }

    public PaymentMode PaymentMode { get; set; } = PaymentMode.Cash;

    /// <summary>UPI/card reference, for reconciling against the payment
    /// gateway or bank statement. Never required.</summary>
    public string? TransactionNo { get; set; }

    public DiagnosticBillStatus Status { get; set; } = DiagnosticBillStatus.Ordered;
    public string? Remarks { get; set; }

    /// <summary>Set when this bill was raised for tests requested during an
    /// OPD consultation — loaded from that visit rather than picked from
    /// scratch. Null for a walk-in booked directly at the Diagnostics desk.</summary>
    public Guid? VisitId { get; set; }
    public Visit? Visit { get; set; }

    /// <summary>Who sent an outside patient in for these tests. Only asked
    /// for when <see cref="VisitId"/> is null — a patient who came through
    /// our own OPD is referred by the clinic itself, and asking again is
    /// noise.</summary>
    public string? ReferredBy { get; set; }

    /// <summary>Set when the bill was put on an admitted patient's IP bill instead of being paid at the
    /// counter. No money was taken for it here; it is settled with the IP bill.</summary>
    public Guid? AdmissionId { get; set; }

    // ── A health package sold on this bill ───────────────────────────────
    // Copied from the package when it is billed, so a later change to the
    // package (its price, its doctor) does not change a package already sold.

    public Guid? PackageId { get; set; }
    public string? PackageName { get; set; }
    public decimal PackagePrice { get; set; }

    /// <summary>The package includes a consultation. It is used by the OPD visit
    /// whose <see cref="Visit.PackageBillId"/> points here (and is not cancelled).</summary>
    public bool PackageIncludesConsultation { get; set; }

    /// <summary>The doctor the consultation is with, or null for any doctor.</summary>
    public Guid? PackageDoctorId { get; set; }

    /// <summary>The last day the consultation can be used, or null for no limit.</summary>
    public DateTime? PackageValidUntil { get; set; }

    public ICollection<DiagnosticBillItem> Items { get; set; } = [];
}

public class DiagnosticBillItem : BaseEntity
{
    public Guid BillId { get; set; }
    public DiagnosticBill Bill { get; set; } = null!;

    /// <summary>Null once the test master row it was billed from is deleted —
    /// the bill keeps its own name/price below regardless.</summary>
    public Guid? TestId { get; set; }

    // Denormalised: a later master price change, or the test being deleted,
    // must never change what an already-printed bill shows.
    public string TestName { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public int Quantity { get; set; } = 1;
    public decimal Amount { get; set; }

    /// <summary>One of the tests a package on this bill includes. Its <see cref="Price"/>
    /// is the test's list price, kept for reference; its <see cref="Amount"/> is
    /// nothing, because the bill charges <see cref="DiagnosticBill.PackagePrice"/> for
    /// the package as a whole.</summary>
    public bool InPackage { get; set; }
}

/// <summary>
/// A health package — "Diabetes package: six tests and one consultation with a
/// doctor for ₹1999". Sold on a diagnostic bill, which takes the package price
/// once; the tests go through the lab like any other, and the consultation is
/// used later at the OPD desk, where booking the patient finds it and charges
/// no fee.
/// </summary>
public class HealthPackage : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public decimal Price { get; set; }

    /// <summary>Whether the package includes a doctor's consultation.</summary>
    public bool IncludesConsultation { get; set; }

    /// <summary>The doctor the consultation is with, or null for any doctor.</summary>
    public Guid? ConsultationDoctorId { get; set; }

    /// <summary>Days after the bill that the consultation can still be used; 0 for no limit.</summary>
    public int ValidDays { get; set; } = 30;

    public string? Description { get; set; }
    public bool Active { get; set; } = true;

    public ICollection<HealthPackageTest> Tests { get; set; } = [];
}

/// <summary>One test a package includes.</summary>
public class HealthPackageTest : BaseEntity
{
    public Guid PackageId { get; set; }
    public HealthPackage Package { get; set; } = null!;

    public Guid TestId { get; set; }
    public string TestName { get; set; } = string.Empty;
}

/// <summary>
/// A package bought earlier whose doctor consultation is still unused: a health
/// package on a diagnostic bill, or a pathology lab package on a lab order.
/// <see cref="Id"/> is that bill's or order's id; <see cref="BillNo"/> its number.
/// </summary>
public sealed record PackageConsultationCover(
    Guid Id, bool FromLabOrder, string BillNo, string PackageName, DateTime BillDate, DateTime? ValidUntil);

// ── Pediatrics ───────────────────────────────────────────────────────────

/// <summary>Configurable immunisation schedule row. Category is plain text,
/// same reasoning as <see cref="DiagnosticTest.Category"/> — a clinic adds
/// its own vaccines and categories without a code change.</summary>
public class VaccineMaster : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public int DoseNumber { get; set; } = 1;

    /// <summary>Age at which due, in days from birth — "6 weeks" is 42, not
    /// "1.5 months", so every schedule comparison is one integer subtraction.</summary>
    public int RecommendedAgeDays { get; set; }

    public string Category { get; set; } = string.Empty;

    public int SequenceOrder { get; set; }
    public bool Active { get; set; } = true;
}

/// <summary>
/// One dose actually given. A row only exists once administered — "due" is
/// always computed by diffing <see cref="VaccineMaster"/> against a
/// patient's own rows, never stored as a pending record.
/// </summary>
public class VaccinationRecord : BaseEntity
{
    public Guid PatientId { get; set; }
    public Patient Patient { get; set; } = null!;
    public string PatientName { get; set; } = string.Empty;

    /// <summary>Null once the master row it was given from is deleted — the
    /// record keeps its own denormalised name and dose number regardless.</summary>
    public Guid? VaccineId { get; set; }
    public VaccineMaster? Vaccine { get; set; }
    public string VaccineName { get; set; } = string.Empty;
    public int DoseNumber { get; set; }

    public DateTime GivenOn { get; set; } = DateTime.Today;
    public string? BatchNo { get; set; }
    public string? SiteOfInjection { get; set; }
    public string? AdministeredBy { get; set; }

    /// <summary>Which pharmacy product (brand) was actually given — cost
    /// varies by manufacturer, so the charge is picked from here at
    /// vaccination time rather than fixed on <see cref="VaccineMaster"/>.
    /// Null once the product it was picked from is deleted, same reasoning
    /// as <see cref="VaccineId"/> — the denormalised name/manufacturer
    /// below survive regardless.</summary>
    public Guid? ProductId { get; set; }
    public Product? Product { get; set; }
    public string? ProductName { get; set; }
    public string? Manufacturer { get; set; }

    /// <summary>The exact batch the dose was drawn from — its stock is
    /// decremented the same way a pharmacy sale would, since this dose
    /// really did leave that batch. Null once the batch is gone (used up
    /// and later pruned); <see cref="BatchNo"/> above keeps the printed
    /// number regardless.</summary>
    public Guid? BatchId { get; set; }
    public Batch? Batch { get; set; }

    /// <summary>Stored hint for the next dose in this vaccine's series,
    /// computed and snapshotted at save time — cheap to read back on the
    /// Reminders screen instead of recomputing the whole schedule for every
    /// patient on every load.</summary>
    public DateTime? NextDueOn { get; set; }

    /// <summary>Set only when this dose was actually charged for — giving a
    /// dose and billing for it are two separate facts, since a free UIP dose
    /// is still clinically recorded but never touches a bill.</summary>
    public Guid? ProcedureBillItemId { get; set; }
}

/// <summary>One anthropometric reading — weight, height, head circumference —
/// for the growth chart. <see cref="AgeDays"/> is computed from
/// <see cref="Patient.DateOfBirth"/> at save time, since <see cref="Patient.Age"/>
/// is whole years only, not enough precision for an infant chart.</summary>
public class GrowthMeasurement : BaseEntity
{
    public Guid PatientId { get; set; }
    public Patient Patient { get; set; } = null!;

    /// <summary>Set when measured during an OPD visit; null for a standalone
    /// growth-chart entry — only ever populated when OPD is switched on.</summary>
    public Guid? VisitId { get; set; }

    public DateTime MeasuredOn { get; set; } = DateTime.Today;
    public int AgeDays { get; set; }

    public decimal? WeightKg { get; set; }

    /// <summary>Length under 2 years, standing height after.</summary>
    public decimal? HeightCm { get; set; }
    public decimal? HeadCircumferenceCm { get; set; }

    /// <summary>Computed weight / (height/100)^2, stored rather than
    /// recomputed since weight and height are not always both present on the
    /// same visit.</summary>
    public decimal? BmiValue { get; set; }
}

/// <summary>
/// Pediatrics-only parent details, kept off the shared <see cref="Patient"/>
/// entity — used by every module, including a pharmacy customer who is
/// nobody's child — as a 1:1 extension instead.
/// </summary>
public class PediatricProfile : BaseEntity
{
    public Guid PatientId { get; set; }
    public Patient Patient { get; set; } = null!;

    public string? FatherName { get; set; }
    public string? MotherName { get; set; }

    /// <summary>Separate from <see cref="Patient.Phone"/> — an infant has no
    /// phone of their own.</summary>
    public string? ParentPhone { get; set; }
    public string? ParentOccupation { get; set; }
    public decimal? BirthWeightKg { get; set; }
    public string? Notes { get; set; }
}

/// <summary>
/// Shared small-procedure catalogue — Pediatrics and Dentist both bill flat,
/// priced procedures, so this one table serves both rather than being copied
/// a second time. <see cref="Department"/> is what keeps each module's own
/// Test-Master-style screen showing only its own rows.
/// </summary>
public class Procedure : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public ProcedureDepartment Department { get; set; }
    public decimal Price { get; set; }
    public bool Active { get; set; } = true;
}

/// <summary>Mirrors <see cref="DiagnosticBill"/>'s shape closely — a flat
/// "pick items, bill them" document, deliberately not named "Pediatric…"
/// since Dentist's own richer billing (a running case balance across many
/// sittings) needs its own entities entirely, but this pair is generic
/// enough for any module needing the simple case.</summary>
public class ProcedureBill : BaseEntity
{
    public string BillNo { get; set; } = string.Empty;
    public DateTime BillDate { get; set; } = DateTime.Now;

    public Guid PatientId { get; set; }
    public Patient Patient { get; set; } = null!;
    public string PatientName { get; set; } = string.Empty;
    public string PatientNo { get; set; } = string.Empty;

    public decimal TotalAmount { get; set; }
    public decimal Discount { get; set; }
    /// <summary>Why the concession on this bill was given; required with one.</summary>
    public string? ConcessionReason { get; set; }
    /// <summary>Who gave it: the signed-in user.</summary>
    public string? ConcessionBy { get; set; }
    public decimal FinalAmount { get; set; }

    public PaymentMode PaymentMode { get; set; } = PaymentMode.Cash;
    public string? TransactionNo { get; set; }
    public ProcedureBillStatus Status { get; set; } = ProcedureBillStatus.Ordered;

    /// <summary>Set when raised from an OPD consultation.</summary>
    public Guid? VisitId { get; set; }
    public Visit? Visit { get; set; }

    /// <summary>Only asked for when <see cref="VisitId"/> is null — a
    /// patient who came through our own OPD is referred by the clinic
    /// itself, same reasoning as <see cref="DiagnosticBill.ReferredBy"/>.</summary>
    public string? ReferredBy { get; set; }

    /// <summary>Set when the bill was put on an admitted patient's IP bill instead of being paid at the
    /// counter. No money was taken for it here; it is settled with the IP bill.</summary>
    public Guid? AdmissionId { get; set; }

    public ICollection<ProcedureBillItem> Items { get; set; } = [];
}

public class ProcedureBillItem : BaseEntity
{
    public Guid BillId { get; set; }
    public ProcedureBill Bill { get; set; } = null!;

    /// <summary>Null once the master row it was billed from is deleted — the
    /// bill keeps its own name/price below regardless.</summary>
    public Guid? ProcedureId { get; set; }

    public string ProcedureName { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public int Quantity { get; set; } = 1;
    public decimal Amount { get; set; }
}

// ── Dentist ──────────────────────────────────────────────────────────────

/// <summary>
/// The unit a dental procedure (or package) is tracked as, across however
/// many sittings and payments it takes — the one genuinely new billing shape
/// in this codebase, since every other bill here is paid in one shot.
/// <see cref="TotalCost"/>, <see cref="AmountPaid"/> and <see cref="Balance"/>
/// are computed from the case's own sittings, replacements and payments,
/// never stored — the same "denormalize the fact, compute the gap" approach
/// <c>Product.Shortage</c> already uses.
/// </summary>
public class DentalCase : BaseEntity
{
    public Guid PatientId { get; set; }
    public Patient Patient { get; set; } = null!;
    public string PatientName { get; set; } = string.Empty;

    /// <summary>Set for a single-procedure case — mutually exclusive with
    /// <see cref="PackageId"/>, enforced in the service layer.</summary>
    public Guid? ProcedureId { get; set; }
    public string? ProcedureName { get; set; }

    /// <summary>Set for a package case (2.6) — mutually exclusive with
    /// <see cref="ProcedureId"/>.</summary>
    public Guid? PackageId { get; set; }
    public string? PackageName { get; set; }

    /// <summary>Free text — FDI or Universal notation, e.g. "36".</summary>
    public string? ToothNumber { get; set; }

    public Guid DoctorId { get; set; }
    public Doctor Doctor { get; set; } = null!;

    public DentalCaseStatus Status { get; set; } = DentalCaseStatus.Planned;
    public DateTime StartedOn { get; set; } = DateTime.Today;
    public DateTime? CompletedOn { get; set; }
    public string? Notes { get; set; }

    /// <summary>Why the case was cancelled, and when - cleared if it is reopened. Every
    /// cancellation is also in the audit log, which keeps it after a reopen.</summary>
    public string? CancelReason { get; set; }
    public DateTime? CancelledOn { get; set; }

    /// <summary>The procedure or package price this case was opened
    /// against — snapshotted so a later master price change never moves
    /// the ground under an in-progress case, same discipline as every
    /// other billed line in this codebase.</summary>
    public decimal BaseCost { get; set; }

    /// <summary>Off the whole case, capped by Settings, with a reason.</summary>
    public decimal Concession { get; set; }
    /// <summary>Why the concession on this case was given; required with one.</summary>
    public string? ConcessionReason { get; set; }
    /// <summary>Who gave it: the signed-in user.</summary>
    public string? ConcessionBy { get; set; }

    /// <summary>The procedures done under this case, when it is not a package: one case may
    /// combine several ("Root canal + Crown" on 36). The case keeps their total as
    /// <see cref="BaseCost"/>, their names joined as <see cref="ProcedureName"/> and the first
    /// one as <see cref="ProcedureId"/>, so everything reading those still adds up. A case
    /// opened before this existed has none and stands for its one procedure.</summary>
    public ICollection<DentalCaseProcedure> Procedures { get; set; } = [];

    public ICollection<DentalSitting> Sittings { get; set; } = [];
    public ICollection<DentalCaseReplacement> Replacements { get; set; } = [];
    public ICollection<DentalPayment> Payments { get; set; } = [];

    /// <summary>The case before any concession: base cost, anaesthesia and replacements.</summary>
    public decimal GrossCost => BaseCost
        + Sittings.Where(s => !s.IsDeleted).Sum(s => s.AnesthesiaCost ?? 0)
        + Replacements.Where(r => !r.IsDeleted).Sum(r => r.Amount);

    public decimal TotalCost => Math.Max(0, GrossCost - Concession);

    public decimal AmountPaid => Payments.Where(p => !p.IsDeleted).Sum(p => p.Amount);
    public decimal Balance => Math.Max(0, TotalCost - AmountPaid);
}

/// <summary>One visit toward a <see cref="DentalCase"/> — "sitting 2 of 4",
/// what was done, and what it cost in anesthesia that day.</summary>
public class DentalSitting : BaseEntity
{
    public Guid DentalCaseId { get; set; }
    public DentalCase DentalCase { get; set; } = null!;

    public int SittingNumber { get; set; }
    public DateTime SittingDate { get; set; } = DateTime.Today;

    /// <summary>Usually the case's own doctor; can differ if an associate
    /// handles a particular sitting.</summary>
    public Guid DoctorId { get; set; }
    public Doctor Doctor { get; set; } = null!;

    public string? WorkDone { get; set; }

    public Guid? AnesthesiaTypeId { get; set; }
    public string? AnesthesiaTypeName { get; set; }
    public decimal? AnesthesiaCost { get; set; }

    /// <summary>Feeds the shared Reminders screen and the Appointments
    /// module directly — "book the next sitting" reads straight off this.</summary>
    public DateTime? NextSittingOn { get; set; }
}

/// <summary>Configurable catalogue of replacement products — crowns,
/// dentures, bridge units.</summary>
public class DentalReplacementMaster : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public decimal UnitCost { get; set; }
    public bool Active { get; set; } = true;
}

/// <summary>One billed replacement line on a case — quantity-based, e.g. "3-unit bridge".</summary>
/// <summary>One procedure inside a <see cref="DentalCase"/>, at the price agreed for it.</summary>
public class DentalCaseProcedure : BaseEntity
{
    public Guid DentalCaseId { get; set; }
    public int Sequence { get; set; }
    /// <summary>Null once the procedure is deleted from the master; the line keeps its name and price.</summary>
    public Guid? ProcedureId { get; set; }
    public string ProcedureName { get; set; } = string.Empty;
    /// <summary>FDI teeth, "36, 37"; empty for a whole-mouth procedure such as scaling.</summary>
    public string? Teeth { get; set; }
    public decimal Price { get; set; }
}

public class DentalCaseReplacement : BaseEntity
{
    public Guid DentalCaseId { get; set; }
    public DentalCase DentalCase { get; set; } = null!;

    /// <summary>Null once the master row it was billed from is deleted —
    /// the line keeps its own name/cost below regardless.</summary>
    public Guid? ReplacementId { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal UnitCost { get; set; }
    public int Quantity { get; set; } = 1;
    public decimal Amount { get; set; }
}

/// <summary>Configurable lookup so a sitting's anesthesia cost is picked,
/// not free-typed every time.</summary>
public class AnesthesiaTypeMaster : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public decimal DefaultCost { get; set; }
    public bool Active { get; set; } = true;
}

/// <summary>A bundled price for several procedures — "Full Mouth
/// Rehabilitation". A case opened against a package bills the flat
/// <see cref="PackagePrice"/>, not the sum of its <see cref="DentalPackageItem"/>s.</summary>
public class DentalPackageMaster : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal PackagePrice { get; set; }
    public bool Active { get; set; } = true;
}

/// <summary>Master-side only — what a package is made of, for the
/// clinician's own reference/estimate breakdown. Billing itself always
/// uses <see cref="DentalPackageMaster.PackagePrice"/>, never a sum of these.</summary>
public class DentalPackageItem : BaseEntity
{
    public Guid PackageId { get; set; }
    public DentalPackageMaster Package { get; set; } = null!;

    public Guid? ProcedureId { get; set; }
    public string ProcedureName { get; set; } = string.Empty;
    public int Quantity { get; set; } = 1;
}

/// <summary>
/// One payment against a <see cref="DentalCase"/>'s running balance — this
/// app's first installment-billing model. Every other bill here is paid in
/// one shot; a root canal paid across three sittings genuinely cannot be.
/// </summary>
public class DentalPayment : BaseEntity
{
    public Guid DentalCaseId { get; set; }
    public DentalCase DentalCase { get; set; } = null!;

    public string ReceiptNo { get; set; } = string.Empty;
    public DateTime PaidOn { get; set; } = DateTime.Now;
    public decimal Amount { get; set; }
    public PaymentMode PaymentMode { get; set; } = PaymentMode.Cash;
    public string? TransactionNo { get; set; }
}

/// <summary>
/// One tooth on a patient's chart that is not simply healthy - decayed, missing, crowned.
/// One row per patient and tooth (FDI number, "36", or "55" for a milk tooth); a tooth set
/// back to healthy has its row removed.
/// </summary>
public class DentalToothRecord : BaseEntity
{
    public Guid PatientId { get; set; }
    public string Tooth { get; set; } = string.Empty;
    public DentalToothCondition Condition { get; set; }
    public string? Note { get; set; }
    public DateTime RecordedOn { get; set; } = DateTime.Today;
}

/// <summary>
/// What the doctor must know before treating - diabetes, blood thinners, pregnancy - kept
/// once per patient and shown as an alert on every dental case. Allergies stay on the
/// patient record itself, where every module already reads them.
/// </summary>
public class PatientMedicalHistory : BaseEntity
{
    public Guid PatientId { get; set; }
    /// <summary>Comma-separated condition codes from the fixed list the screen offers
    /// ("Diabetes,BloodThinners") - the list, not free text, is what makes the alert reliable.</summary>
    public string Conditions { get; set; } = string.Empty;
    public string? Notes { get; set; }
    public DateTime UpdatedOn { get; set; } = DateTime.Now;
    public string? UpdatedBy { get; set; }
}

/// <summary>
/// The estimate a patient is given before treatment: several procedures, each on its teeth
/// at its price. Accepted lines are started as cases; the plan keeps which case each became.
/// </summary>
public class DentalTreatmentPlan : BaseEntity
{
    public Guid PatientId { get; set; }
    public string PatientName { get; set; } = string.Empty;
    public Guid DoctorId { get; set; }
    public string Title { get; set; } = string.Empty;
    public DateTime CreatedOn { get; set; } = DateTime.Today;
    public DentalPlanStatus Status { get; set; } = DentalPlanStatus.Proposed;
    public string? Notes { get; set; }

    public ICollection<DentalTreatmentPlanItem> Items { get; set; } = [];

    public decimal Total => Items.Where(i => !i.IsDeleted).Sum(i => i.Price);
}

/// <summary>One line of a treatment plan - a procedure on some teeth at the quoted price.</summary>
public class DentalTreatmentPlanItem : BaseEntity
{
    public Guid PlanId { get; set; }
    public DentalTreatmentPlan Plan { get; set; } = null!;

    /// <summary>The order the work is to be done in - 1 first.</summary>
    public int Sequence { get; set; }
    public Guid? ProcedureId { get; set; }
    public string ProcedureName { get; set; } = string.Empty;
    public string? Teeth { get; set; }
    /// <summary>What was quoted for this line; the case it starts is opened at this price.</summary>
    public decimal Price { get; set; }
    public string? Notes { get; set; }
    /// <summary>Set once the line has been started as a case.</summary>
    public Guid? CaseId { get; set; }
}

/// <summary>
/// Work made by an outside dental lab - a crown, a bridge, a denture - followed from the day
/// it is sent to the day it is fitted, so a late delivery is seen before the patient's
/// appointment rather than at it. <see cref="LabCost"/> is what the lab charges the clinic.
/// </summary>
public class DentalLabWork : BaseEntity
{
    public Guid PatientId { get; set; }
    public string PatientName { get; set; } = string.Empty;
    public Guid? CaseId { get; set; }

    public string LabName { get; set; } = string.Empty;
    public string WorkType { get; set; } = string.Empty;
    public string? Teeth { get; set; }
    public string? Shade { get; set; }
    public string? Material { get; set; }

    public DateTime SentOn { get; set; } = DateTime.Today;
    public DateTime? DueOn { get; set; }
    public DateTime? ReceivedOn { get; set; }
    public DateTime? FittedOn { get; set; }
    public DentalLabStatus Status { get; set; } = DentalLabStatus.Sent;

    public decimal LabCost { get; set; }
    public string? Notes { get; set; }
}

/// <summary>
/// An X-ray (or clinical photo) taken at the clinic, with what it showed and, if it was
/// charged, the line it added to the case. The image itself is kept apart, in
/// <see cref="DentalXrayImage"/>, so lists never load it.
/// </summary>
public class DentalXray : BaseEntity
{
    public Guid PatientId { get; set; }
    public string PatientName { get; set; } = string.Empty;
    public Guid? CaseId { get; set; }

    public DentalXrayType Type { get; set; } = DentalXrayType.Iopa;
    public string? Teeth { get; set; }
    public DateTime TakenOn { get; set; } = DateTime.Today;
    public string? Findings { get; set; }

    /// <summary>Charged on the case as one of its billed lines; zero when not charged.</summary>
    public decimal Charge { get; set; }
    public Guid? ChargeLineId { get; set; }

    public string? ImageContentType { get; set; }
    public string? ImageFileName { get; set; }
    public bool HasImage => ImageContentType is not null;
}

/// <summary>The picture behind a <see cref="DentalXray"/>.</summary>
public class DentalXrayImage : BaseEntity
{
    public Guid XrayId { get; set; }
    public byte[] Data { get; set; } = [];
}

// ── Pathology Lab ────────────────────────────────────────────────────────
//
// A richer, separate module from Diagnostics — Diagnostics stays the flat
// named-test billing module for ad-hoc or sent-out work; this one is for a
// clinic's own in-house lab, with analyte-level results, reference ranges,
// and a printed report. See CLINICAL_MODULES_DESIGN.md for the reasoning.

/// <summary>One analyte the lab can test for — Glucose, Sodium, TSH.
/// Reference ranges live separately, in <see cref="LabAnalyteReferenceRange"/>,
/// since a single low/high pair cannot express "differs by sex", "differs by
/// age band", or a qualitative result at all.</summary>
public class LabAnalyte : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Units { get; set; } = string.Empty;

    /// <summary>
    /// How the analyte is measured - "Diazonium", "IFCC without P5P/Kinetic",
    /// "Dipstick/Peroxidase". Printed under the analyte by report formats
    /// that show it; blank prints nothing, so a clinic that never fills this
    /// in sees no change to its reports.
    ///
    /// An accredited lab has to state its method on the report, and two labs
    /// measuring the same analyte by different methods can report different
    /// numbers for the same sample - which is why it belongs beside the
    /// result rather than in a procedures folder.
    /// </summary>
    public string? Method { get; set; }

    /// <summary>Drives which control the result-entry form shows.</summary>
    public LabResultType ResultType { get; set; } = LabResultType.Numeric;

    /// <summary>Printed precision — Hemoglobin to 1 decimal, Sodium to 0.</summary>
    public int DecimalPlaces { get; set; } = 1;

    public int SequenceOrder { get; set; }
    public bool Active { get; set; } = true;
}

/// <summary>One reference range for an analyte — by sex, by age band, or
/// both. Several rows can exist for the same analyte; the matching one is
/// picked by the patient's own age and sex at result-entry time.</summary>
/// <summary>
/// A phrase a lab reports a descriptive result in, kept so it does not have to
/// be typed again.
///
/// A peripheral smear is the case this was built for. Its three analytes - red
/// cells, white cells, platelets - are reported not as numbers but as set
/// sentences, and a laboratory keeps the sentences on a sheet beside the
/// microscope: "NORMOCYTIC NORMOCHROMIC RBCS.", "LEUCOPENIA WITH LYMPHOCYTIC
/// PREDOMINANCE.", "ADEQUATE." Typing those by hand is slow and, worse,
/// inconsistent - the same finding reaches two reports in two wordings, and a
/// doctor comparing them cannot tell whether anything changed.
///
/// Phrases belong to one analyte, which is also what groups them: the smear's
/// RBC phrases hang off RBC Morphology, its platelet phrases off Platelets on
/// Smear. Nothing is constrained by them - the box stays free text, because a
/// finding nobody wrote a phrase for still has to be reportable.
/// </summary>
public class LabResultPhrase : BaseEntity
{
    public Guid AnalyteId { get; set; }

    public LabAnalyte Analyte { get; set; } = null!;

    /// <summary>The sentence, as it should read on the report.</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>
    /// The analyte whose value decides when this phrase is the likely one, and
    /// the range of it this phrase belongs to.
    ///
    /// The laboratory's own sheet does this: each red-cell phrase carries the
    /// haemoglobin it goes with, because what the cells look like follows from
    /// how low the haemoglobin is. Set them and the phrase is marked as
    /// suggested once that analyte has been entered on the same order; leave
    /// them null - as every white-cell and platelet phrase does - and the
    /// phrase is simply always offered.
    ///
    /// A suggestion and never a rule: the technician is looking down a
    /// microscope and the slide wins over the arithmetic.
    /// </summary>
    public Guid? GuideAnalyteId { get; set; }

    /// <summary>Low bound of the guide range, inclusive. Null means unbounded below.</summary>
    public decimal? GuideLow { get; set; }

    /// <summary>High bound of the guide range, inclusive. Null means unbounded above.</summary>
    public decimal? GuideHigh { get; set; }

    public int SequenceOrder { get; set; }

    public bool Active { get; set; } = true;
}

/// <summary>
/// A ready summary for one test (report) - "Widal test negative.", "All
/// parameters are within the reference range." - offered at the end of that
/// test's results so the counter picks it instead of typing it.
///
/// A phrase (<see cref="LabResultPhrase"/>) belongs to one analyte and fills
/// one result box; a summary belongs to the whole test and fills its
/// <see cref="LabOrderReport.Notes"/>, which prints as "Summary:" under the
/// test. Picking one only fills the box: it stays free text and editable.
///
/// Deleted softly, so re-running the lab catalogue script does not bring back
/// a starter summary a clinic took out (the script matches on text and counts
/// a deleted row).
/// </summary>
public class LabReportSummary : BaseEntity
{
    public Guid ReportId { get; set; }

    public LabReport Report { get; set; } = null!;

    /// <summary>The sentence, as it should read on the report.</summary>
    public string Text { get; set; } = string.Empty;

    public int SequenceOrder { get; set; }

    public bool Active { get; set; } = true;
}

public class LabAnalyteReferenceRange : BaseEntity
{
    public Guid AnalyteId { get; set; }
    public LabAnalyte Analyte { get; set; } = null!;

    /// <summary>Null applies to all.</summary>
    public Gender? Gender { get; set; }
    public decimal? MinAgeYears { get; set; }
    public decimal? MaxAgeYears { get; set; }

    public decimal? LowValue { get; set; }
    public decimal? HighValue { get; set; }

    /// <summary>Qualitative override, e.g. "Non-reactive" — takes over the
    /// printed range column when set, for an analyte whose result is not a
    /// number at all.</summary>
    public string? TextRange { get; set; }

    /// <summary>"Adult Male", "Child 1–5y" — shown on the Test Master screen
    /// so multiple rows per analyte stay legible.</summary>
    public string Label { get; set; } = string.Empty;
}

/// <summary>A panel/profile — "CBP", "Thyroid Profile" — made of several
/// analytes via <see cref="LabReportAnalyte"/>.</summary>
public class LabReport : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;

    /// <summary>
    /// The laboratory department this test is reported from - the
    /// "DEPARTMENT OF BIOCHEMISTRY" heading a report format prints above it.
    ///
    /// Separate from <see cref="Category"/> on purpose: a category is how the
    /// ordering screen is organised and is as fine-grained as a clinic wants
    /// (Thyroid, Vitamins, Cardiac), while a department is where the sample is
    /// actually worked and there are only ever a handful. Null falls back to
    /// the department the category implies - see
    /// <see cref="LabDepartments.Resolve"/> - so this is only set when a
    /// clinic disagrees with that.
    /// </summary>
    public string? Department { get; set; }

    /// <summary>Default price for ordering the whole panel.</summary>
    public decimal Price { get; set; }

    public int SequenceOrder { get; set; }
    public bool Active { get; set; } = true;
}

/// <summary>Many-to-many — the same analyte (Sodium) can sit inside several
/// different panels, each with its own display order.</summary>
public class LabReportAnalyte : BaseEntity
{
    public Guid ReportId { get; set; }
    public LabReport Report { get; set; } = null!;

    public Guid AnalyteId { get; set; }
    public LabAnalyte Analyte { get; set; } = null!;

    public int SequenceOrder { get; set; }
}

/// <summary>A bundled price for several reports — "Full Body Checkup".
/// Same "package price wins over the sum of its parts" rule as Dentist's
/// own packages.</summary>
public class LabPackageMaster : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public decimal PackagePrice { get; set; }
    public bool Active { get; set; } = true;

    /// <summary>Whether the package includes a doctor's consultation, used
    /// later at the OPD desk, where booking the patient finds it and charges no fee.</summary>
    public bool IncludesConsultation { get; set; }

    /// <summary>The doctor the consultation is with, or null for any doctor.</summary>
    public Guid? ConsultationDoctorId { get; set; }

    /// <summary>Days after the order that the consultation can still be used; 0 for no limit.</summary>
    public int ValidDays { get; set; } = 30;
}

/// <summary>Master-side only — what a package contains.</summary>
public class LabPackageReport : BaseEntity
{
    public Guid PackageId { get; set; }
    public LabPackageMaster Package { get; set; } = null!;

    public Guid ReportId { get; set; }
    public LabReport Report { get; set; } = null!;
}

/// <summary>
/// One lab order — mirrors <see cref="DiagnosticBill"/>'s shape closely, plus
/// the specimen timestamps and richer status a real in-house lab needs.
/// Deliberately carries no comparison-to-last-time logic — "previous results
/// are not required" — each order stands alone.
/// </summary>
public class LabOrder : BaseEntity
{
    public string OrderNo { get; set; } = string.Empty;
    public DateTime OrderDate { get; set; } = DateTime.Now;

    public Guid PatientId { get; set; }
    public Patient Patient { get; set; } = null!;
    public string PatientName { get; set; } = string.Empty;
    public string PatientNo { get; set; } = string.Empty;

    /// <summary>Set when ordered as a package.</summary>
    public Guid? PackageId { get; set; }

    // Copied from the package when the order is saved, so a later change to the
    // package (its doctor, its days) does not change a package already sold.

    public string? PackageName { get; set; }

    /// <summary>The package includes a consultation. It is used by the OPD visit
    /// whose <see cref="Visit.PackageLabOrderId"/> points here (and is not cancelled).</summary>
    public bool PackageIncludesConsultation { get; set; }

    /// <summary>The doctor the consultation is with, or null for any doctor.</summary>
    public Guid? PackageDoctorId { get; set; }

    /// <summary>The last day the consultation can be used, or null for no limit.</summary>
    public DateTime? PackageValidUntil { get; set; }

    /// <summary>Set when ordered through our own OPD consultation.</summary>
    public Guid? VisitId { get; set; }
    public Visit? Visit { get; set; }

    /// <summary>Only asked for when <see cref="VisitId"/> is null — same
    /// reasoning as <see cref="DiagnosticBill.ReferredBy"/>.</summary>
    public string? ReferredBy { get; set; }

    public string? SpecimenId { get; set; }
    public DateTime? CollectedOn { get; set; }
    public DateTime? ReceivedOn { get; set; }

    public decimal TotalAmount { get; set; }
    public decimal Discount { get; set; }

    /// <summary>Taken off after the package discount (<see cref="Discount"/>, which the
    /// server works out from the package): capped by Settings, with a reason.</summary>
    public decimal Concession { get; set; }
    /// <summary>Why the concession on this order was given; required with one.</summary>
    public string? ConcessionReason { get; set; }
    /// <summary>Who gave it: the signed-in user.</summary>
    public string? ConcessionBy { get; set; }
    public decimal FinalAmount { get; set; }

    public PaymentMode PaymentMode { get; set; } = PaymentMode.Cash;
    public string? TransactionNo { get; set; }
    public LabOrderStatus Status { get; set; } = LabOrderStatus.Ordered;

    /// <summary>Order-level note — e.g. "Patient fasting".</summary>
    public string? Remarks { get; set; }

    /// <summary>Set when the bill was put on an admitted patient's IP bill instead of being paid at the
    /// counter. No money was taken for it here; it is settled with the IP bill.</summary>
    public Guid? AdmissionId { get; set; }

    /// <summary>Set when a dentist ordered the tests from the Dentist screen. The charge is a
    /// line on this dental case and is paid with the case, so no money was taken at the lab
    /// counter for it - the same way <see cref="AdmissionId"/> puts it on the IP bill.</summary>
    public Guid? DentalCaseId { get; set; }

    /// <summary>The <see cref="DentalCaseReplacement"/> line the tests were charged as, so
    /// cancelling the order takes the charge off the case again.</summary>
    public Guid? DentalChargeLineId { get; set; }

    /// <summary>The doctor who asked for the tests; their name is in <see cref="ReferredBy"/>.</summary>
    public Guid? RequestedByDoctorId { get; set; }

    /// <summary>When the doctor first saw the verified results, so the Dentist screen can
    /// count results that have come back and not been looked at.</summary>
    public DateTime? ResultsSeenOn { get; set; }

    /// <summary>Why a dentist's order was cancelled (the order is then removed from the lists).</summary>
    public string? CancelReason { get; set; }

    /// <summary>Set when the tests were billed at the Diagnostics desk: the patient paid on that
    /// bill, so no money is taken at the lab counter and the order is not counted in the lab's
    /// takings. The lab collects the sample and enters results; the bill is changed only at
    /// Diagnostics, and its changes follow here while the lab has not started.</summary>
    public Guid? DiagnosticBillId { get; set; }

    /// <summary>The Diagnostics bill's number, printed on the lab receipt and the worklist.</summary>
    public string? DiagnosticBillNo { get; set; }

    public ICollection<LabOrderReport> Reports { get; set; } = [];
}

/// <summary>One panel ordered on this order — the bill line.</summary>
public class LabOrderReport : BaseEntity
{
    public Guid OrderId { get; set; }
    public LabOrder Order { get; set; } = null!;

    /// <summary>Null once the master row it was ordered from is deleted —
    /// the line keeps its own name/price below regardless.</summary>
    public Guid? ReportId { get; set; }
    public string ReportName { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public decimal Amount { get; set; }

    /// <summary>The test's summary, printed as "Summary:" at the end of the
    /// test on every report format and shown with the results on screen.
    /// Typed, picked from the test's <see cref="LabReportSummary"/> list, or
    /// drafted from the results (<c>PathologyLabService.DraftSummary</c>) -
    /// always free text. Saved with the test's results; changing it once the
    /// order is verified is an amendment (reason + audit), like a result.
    /// Kept under its original column name, Notes.</summary>
    public string? Notes { get; set; }

    /// <summary>Set when the lab could not report this test — a haemolysed or
    /// insufficient sample, a failed run, an instrument down. The line is NOT
    /// deleted: it stays on the order so the printed report can say the test
    /// was not reported and why, which is what a patient holding the receipt
    /// needs. Its charge comes off the order at the same time.</summary>
    public DateTime? CancelledOn { get; set; }
    public string? CancelledBy { get; set; }
    public string? CancelReason { get; set; }

    /// <summary>Convenience for the printing and API layers; not a column.</summary>
    public bool IsCancelled => CancelledOn is not null;

    public ICollection<LabResult> Results { get; set; } = [];
}

/// <summary>One analyte's result within an ordered panel.</summary>
public class LabResult : BaseEntity
{
    public Guid OrderReportId { get; set; }
    public LabOrderReport OrderReport { get; set; } = null!;

    /// <summary>Null once the master row it was entered against is
    /// deleted — the result keeps its own name/units below regardless.</summary>
    public Guid? AnalyteId { get; set; }
    public string AnalyteName { get; set; } = string.Empty;
    public string Units { get; set; } = string.Empty;

    /// <summary>Stored as text regardless of <see cref="LabResultType"/> — a
    /// numeric value is formatted using the analyte's own decimal places at
    /// the presentation layer, not parsed back out of this.</summary>
    public string ResultValue { get; set; } = string.Empty;

    /// <summary>Snapshotted at entry time from the matching
    /// <see cref="LabAnalyteReferenceRange"/> — frozen so a later range edit
    /// never changes an already-printed report.</summary>
    public string ReferenceRangeDisplay { get; set; } = string.Empty;

    public LabResultFlag Flag { get; set; } = LabResultFlag.Normal;

    public DateTime EnteredOn { get; set; } = DateTime.Now;
    public string? EnteredBy { get; set; }

    /// <summary>A report does not print until this is set — see
    /// <see cref="LabOrderStatus.Verified"/>.</summary>
    public DateTime? VerifiedOn { get; set; }
    public string? VerifiedBy { get; set; }
}

// ── Shared ─────────────────────────────────────────────────────────────────

/// <summary>Shop identity and print details. In the database, not appsettings,
/// so a second branch is a data change rather than a redeploy.</summary>
public class Setting : BaseEntity
{
    public string Key { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
}

/// <summary>Sequential document numbers. Tax invoice numbers must not have gaps.</summary>
public class Counter : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string Prefix { get; set; } = string.Empty;
    public int LastNumber { get; set; }
}

/// <summary>
/// Who is sitting at this PC. Not a multi-user access system — this app is
/// still one PC, one till — just an identity for the person currently using
/// it, so what they do can be attributed to them.
/// </summary>
public class User : BaseEntity
{
    public string Username { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;

    public string PasswordHash { get; set; } = string.Empty;
    public string PasswordSalt { get; set; } = string.Empty;

    public UserRole Role { get; set; } = UserRole.Pharmacy;
    public bool IsActive { get; set; } = true;

    /// <summary>Forces the change-password screen on next login — set on the
    /// seeded Admin account, on every new user Admin creates, and again by
    /// EnterpriseAdmin whenever it resets somebody's password.</summary>
    public bool MustChangePassword { get; set; }

    public DateTime? LastLoginOn { get; set; }

    /// <summary>
    /// Where a password-reset code is sent, and nothing else. Optional
    /// because the accounts that existed before this column did not have one
    /// and a clinic cannot be locked out of its own staff list to backfill
    /// them — a user with no number simply cannot use self-service reset and
    /// has to ask their admin, which is the pre-existing route.
    ///
    /// Stored exactly as typed. Normalising to E.164 needs a country to
    /// assume, and assuming wrong silently sends a clinic's codes to a
    /// number in another country.
    /// </summary>
    public string? Phone { get; set; }

    /// <summary>"Admin — Front Desk (Pharmacy)", for the recovery screen's user picker.</summary>
    public string Display => $"{Username} — {DisplayName} ({Role})";
}

/// <summary>
/// A one-time code for "I forgot my password", sent to the phone on the
/// account and exchanged for a new password.
///
/// The code itself is never stored — only a hash of it, salted per row, the
/// same way passwords are. Anyone reading this table (a backup, a support
/// query, a leaked dump) can therefore reset nobody's password, which is the
/// whole point of not simply e-mailing a reset link.
/// </summary>
public class PasswordResetCode : BaseEntity
{
    public Guid UserId { get; set; }

    public string CodeHash { get; set; } = string.Empty;
    public string CodeSalt { get; set; } = string.Empty;

    public DateTime ExpiresOn { get; set; }

    /// <summary>Set the moment the code is spent, so the same code cannot be
    /// replayed to change the password a second time.</summary>
    public DateTime? UsedOn { get; set; }

    /// <summary>Wrong guesses so far. A six-digit code is only 1,000,000
    /// possibilities, which is nothing to a script — so the code dies after
    /// a handful of failures rather than waiting to expire.</summary>
    public int Attempts { get; set; }
}

public enum PasswordResetStage
{
    /// <summary>A code was requested; waiting for the person to type it.</summary>
    CodeSent,

    /// <summary>The code was verified by the backend. Only now may the
    /// new-password step be shown or accepted.</summary>
    Verified,

    /// <summary>The password was changed. Terminal.</summary>
    PasswordChanged,

    /// <summary>Ended without a change: attempts used up, expired, cancelled. Terminal.</summary>
    Closed,
}

/// <summary>
/// One run of "I forgot my password", owned entirely by this application.
///
/// The browser holds only an opaque reset token; this row holds everything
/// else — which user, which OTP challenge, and whether the code has been
/// verified. The new-password step is accepted only while this row says
/// <see cref="PasswordResetStage.Verified"/>, so a browser cannot skip the
/// code by calling the last endpoint directly.
///
/// In SivaCom mode the code itself lives in SivaCom and this row keeps the
/// verification grant SivaCom returned, encrypted (<see cref="GrantHandle"/>),
/// until it is consumed. The password itself never leaves this application.
/// </summary>
public class PasswordResetTransaction : BaseEntity
{
    public Guid UserId { get; set; }

    /// <summary>SHA-256 of the browser's reset token. The token itself is never stored.</summary>
    public string TokenHash { get; set; } = string.Empty;

    /// <summary>"Local" or "SivaCom" — which OTP service issued the code, so a
    /// mode switch mid-reset cannot send a verify to the wrong place.</summary>
    public string Provider { get; set; } = string.Empty;

    /// <summary>The OTP service's id for the challenge.</summary>
    public string ChallengeId { get; set; } = string.Empty;

    public PasswordResetStage Stage { get; set; }

    /// <summary>
    /// Wrong codes counted here only when there is no real challenge behind
    /// this row — an unknown username, or a send that was refused. Such a row
    /// must fail exactly the way a real one does (five tries, then locked),
    /// or the difference would say which usernames exist.
    /// </summary>
    public int DecoyAttempts { get; set; }

    /// <summary>Encrypted verification grant. Cleared once consumed.</summary>
    public string? GrantHandle { get; set; }

    /// <summary>The whole reset — code and new password — must finish by then.</summary>
    public DateTime ExpiresOn { get; set; }

    public DateTime? VerifiedOn { get; set; }
    public DateTime? CompletedOn { get; set; }
}

/// <summary>
/// A correction to what the shelf holds, and why.
///
/// Stock only ever moves by receiving or selling, both of which leave a document.
/// A manual correction has no document, so it writes one — otherwise a shortfall
/// is indistinguishable from theft, and nobody can answer what happened.
/// </summary>
public class StockAdjustment : BaseEntity
{
    public DateTime AdjustedOn { get; set; } = DateTime.Now;

    public Guid BatchId { get; set; }
    public Batch Batch { get; set; } = null!;

    public Guid ProductId { get; set; }
    public Product Product { get; set; } = null!;

    // Recorded rather than derived, so the trail survives later changes.
    public string ProductName { get; set; } = string.Empty;
    public string BatchNo { get; set; } = string.Empty;

    public int QuantityBefore { get; set; }
    public int QuantityAfter { get; set; }

    public AdjustmentReason Reason { get; set; } = AdjustmentReason.Recount;
    public string? Notes { get; set; }
    public string? AdjustedBy { get; set; }

    public int Change => QuantityAfter - QuantityBefore;
    public string Direction => Change >= 0 ? $"+{Change}" : Change.ToString();
}

/// <summary>Schedule H1 sales register — statutory, retained three years.</summary>
public class H1RegisterEntry : BaseEntity
{
    public DateTime SoldOn { get; set; }
    public string BillNo { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string BatchNo { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public string PatientName { get; set; } = string.Empty;
    public string? DoctorName { get; set; }
}

// ── Tenancy ──────────────────────────────────────────────────────────────
// The desktop has no equivalent of this: one install was always exactly one
// clinic, so nothing needed to register which clinic a login belonged to.
// The web edition's every other table is scoped by BaseEntity.TenantId, but
// a tenant registry has to sit outside that scoping — it is what defines a
// tenant, not something that belongs to one. Deliberately NOT a BaseEntity:
// AppDbContext's global query filter is applied by reflection to every
// BaseEntity-derived type, and a tenant row filtered by its own TenantId
// would never be readable by anyone.

/// <summary>One registered clinic. <see cref="Id"/> is the TenantId every
/// other table's rows carry.</summary>
public class Tenant
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Globally unique across the whole platform — how a login
    /// page resolves which clinic a request is for, before any user or
    /// password has been checked. Chosen at signup; a URL-safe slug, not a
    /// display name (ClinicProfile.Name, set later under Settings, is the
    /// one that changes freely).</summary>
    public string Slug { get; set; } = string.Empty;

    public string ClinicName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// The date this clinic's subscription runs out, or null for a clinic on
    /// no fixed term. Checked at sign-in only — never mid-session — so a
    /// licence that lapses overnight locks the door in the morning rather
    /// than interrupting a consultation already in progress.
    ///
    /// Nothing is deleted or hidden when it passes: the clinic's records
    /// remain entirely theirs, they simply cannot sign in until
    /// EnterpriseAdmin extends the date. A date rather than a timestamp,
    /// because a licence expires at the end of its last day in the clinic's
    /// own reckoning, not at midnight UTC.
    /// </summary>
    public DateTime? LicenseExpiresOn { get; set; }

    /// <summary>
    /// Whether this clinic is sent WhatsApp messages (welcome, password-reset codes).
    /// Switched by platform support (EnterpriseAdmin) only, never by the clinic itself,
    /// and only effective while Messaging:WhatsAppEnabled is on for the whole solution.
    /// Off, no code reaches the clinic's phones, so its staff reset passwords through
    /// their clinic admin instead.
    /// </summary>
    public bool WhatsAppEnabled { get; set; }
}
/// <summary>
/// One cancellation anywhere in the clinic - an appointment, an OPD token, an admission or IP
/// bill, a dental case, a procedure taken off a case, lab tests, dental lab work - with who did
/// it, when, what it was worth, and why. Written in the same save as the cancellation itself,
/// and never edited or removed: it is the record that lets the owner see what was undone.
/// </summary>
public class AuditEntry : BaseEntity
{
    public DateTime At { get; set; }
    /// <summary>The signed-in user who did it.</summary>
    public string By { get; set; } = string.Empty;
    /// <summary>The screen it was done from: "Dentist", "OPD", "In-patients"...</summary>
    public string Module { get; set; } = string.Empty;
    /// <summary>What happened, e.g. "Case cancelled", "Lab tests cancelled", "Procedure taken off".</summary>
    public string Action { get; set; } = string.Empty;
    public Guid RecordId { get; set; }
    /// <summary>The number or name people know it by: LAB00002, token DRVL-3, "Root canal · 36".</summary>
    public string Reference { get; set; } = string.Empty;
    public Guid? PatientId { get; set; }
    public string PatientName { get; set; } = string.Empty;
    /// <summary>The money that came off a bill or case with it, if any.</summary>
    public decimal Amount { get; set; }
    public string Reason { get; set; } = string.Empty;
}

// ── Enterprise Admin watch ──────────────────────────────────────────────
// What platform support sees about how clinics use the product: counts and times, never a
// record's contents. Not BaseEntity: these rows belong to the platform, are written only by
// the Enterprise module (EnterpriseWatch, EnterpriseRollup) and read only by the support
// console. No clinic screen reads them. UserId is Guid.Empty when there is no user to name.

/// <summary>One sign-in attempt at a real clinic: who, when, how it ended, on what kind of screen.
/// A name typed at the sign-in box is kept only when it is a real account at that clinic.</summary>
public class EnterpriseSignIn
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    public string Username { get; set; } = string.Empty;
    public DateTime At { get; set; }
    public SignInOutcome Outcome { get; set; }
    public ClientDevice Device { get; set; }
}

/// <summary>A user was using the application in this 15-minute slot: how many requests, the last
/// one's time, and the screen it came from.</summary>
public class EnterprisePresence
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    public DateTime BucketStart { get; set; }
    public DateTime LastAt { get; set; }
    public int Requests { get; set; }
    public ClientDevice Device { get; set; }
}

/// <summary>How many times a user hit a refusal or a failure in one place in a 15-minute slot.
/// <see cref="Area"/> is the screen's endpoint ("Pharmacy.Sell"), never the message: a rule's
/// message can carry a patient's name.</summary>
public class EnterpriseIssue
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    public DateTime BucketStart { get; set; }
    public WatchIssueKind Kind { get; set; }
    public string Area { get; set; } = string.Empty;
    public int Count { get; set; }
}

/// <summary>Records of one kind ("Visits", "PharmacyBills"...) a user created in a 15-minute slot,
/// counted from the rows' own CreatedAt / CreatedByUserId by EnterpriseRollup.</summary>
public class EnterpriseActivity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    public DateTime BucketStart { get; set; }
    public string Kind { get; set; } = string.Empty;
    public int Count { get; set; }
}

/// <summary>
/// A festive theme - Christmas, Sankranthi - and when and where it shows. Platform-wide, one row per
/// kind, edited only by platform support (FestiveThemeService). It decorates the clinic's screens
/// and its waiting-room board between <see cref="StartsOn"/> and <see cref="EndsOn"/>; it never
/// changes a printed document, a status colour or the space a screen has.
/// </summary>
public class FestiveTheme
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public FestiveKind Kind { get; set; }
    public bool IsOn { get; set; }
    /// <summary>The first day it shows, clinic-local, date only.</summary>
    public DateTime StartsOn { get; set; }
    /// <summary>The last day it shows, clinic-local, date only.</summary>
    public DateTime EndsOn { get; set; }
    public string Greeting { get; set; } = string.Empty;
    /// <summary>The same greeting in a second language, shown below it - Telugu for Sankranthi.</summary>
    public string? GreetingLocal { get; set; }
    /// <summary>True: every clinic. False: only <see cref="ClinicIds"/>.</summary>
    public bool EveryClinic { get; set; } = true;
    public Guid[] ClinicIds { get; set; } = [];
    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
}
