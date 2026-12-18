using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;

namespace SivayaanHMS.Data;

/// <summary>
/// The clinic's own identity — printed on the prescription and the fee
/// receipt, never on the pharmacy bill.
/// </summary>
public class ClinicProfile
{
    public string Name { get; set; } = "Sivayaan HMS";
    public string AddressLine { get; set; } = "";
    public string AddressLine2 { get; set; } = "";
    public string Phone { get; set; } = "";

    /// <summary>
    /// Off by default. A consultation is usually not a taxable supply, and
    /// printing a GSTIN on a prescription that is not one would be a false
    /// claim — same reasoning as the pharmacy's own switch, applied separately.
    /// </summary>
    public bool GstRegistered { get; set; }
    public string Gstin { get; set; } = "";

    /// <summary>
    /// Printed at the foot of the prescription and the fee receipt. Empty
    /// means "use the shared Reports footer" — see <see cref="DocumentTheme.Footer"/>
    /// — so a clinic that never visits this field keeps printing exactly what
    /// it always did until it types its own.
    /// </summary>
    public string FooterText { get; set; } = "";

    /// <summary>Who signs the lab report, printed at its foot: "Dr. R. Rao",
    /// "MD (Pathology)", "Consultant Pathologist". All empty prints no signature.</summary>
    public string LabSignatoryName { get; set; } = "";
    public string LabSignatoryQualification { get; set; } = "";
    public string LabSignatoryDesignation { get; set; } = "";

    // When the doctor actually sits. Indian clinics run two sittings with the
    // afternoon off, and the desk thinks in those terms — "who is left this
    // evening" is a real question and "who is left today" is not.
    public TimeSpan MorningFrom { get; set; } = new(10, 0, 0);
    public TimeSpan MorningTo { get; set; } = new(13, 0, 0);
    public TimeSpan EveningFrom { get; set; } = new(16, 0, 0);
    public TimeSpan EveningTo { get; set; } = new(20, 0, 0);

    /// <summary>
    /// The hours a session covers, or null for the whole day. The end is
    /// exclusive, so a morning ending at 13:00 does not also claim the one
    /// o'clock patient.
    /// </summary>
    public (TimeSpan From, TimeSpan To)? Window(ClinicSession session) => session switch
    {
        ClinicSession.Morning => (MorningFrom, MorningTo),
        ClinicSession.Evening => (EveningFrom, EveningTo),
        _ => null
    };

    /// <summary>Whether a visit at this time belongs to the chosen session.</summary>
    public bool IsIn(ClinicSession session, DateTime when)
    {
        if (Window(session) is not { } window) return true;

        var time = when.TimeOfDay;
        return time >= window.From && time < window.To;
    }

    /// <summary>"10:00 to 13:00", for the line under the OPD heading.</summary>
    public string Describe(ClinicSession session) =>
        Window(session) is { } window
            ? $"{window.From:hh\\:mm} to {window.To:hh\\:mm}"
            : "the whole day";
}

/// <summary>
/// The pharmacy's own identity — printed on the medicine bill. Can differ
/// from the clinic's: a pharmacy sometimes trades under its own name even
/// when it sits inside the same building.
/// </summary>
public class PharmacyProfile
{
    public string Name { get; set; } = "Sivayaan HMS";
    public string AddressLine { get; set; } = "";
    public string AddressLine2 { get; set; } = "";
    public string Phone { get; set; } = "";

    /// <summary>
    /// Whether the pharmacy is registered for GST. Off means no tax is charged
    /// and bills print as a plain invoice — issuing a "tax invoice" without
    /// being registered is not something to leave switched on by default.
    /// </summary>
    public bool GstRegistered { get; set; }
    public string Gstin { get; set; } = "";
    public string DrugLicenceNo { get; set; } = "";
    public string PharmacistName { get; set; } = "";

    /// <summary>
    /// Printed at the foot of the medicine bill. Empty means "use the shared
    /// Reports footer" — see <see cref="DocumentTheme.Footer"/> — so a
    /// pharmacy that never visits this field keeps printing exactly what it
    /// always did until it types its own.
    /// </summary>
    public string FooterText { get; set; } = "";
}

/// <summary>
/// How every printed document is branded. One theme today — a single logo and
/// a single footer message used everywhere — with room to grow into
/// per-document themes later without another migration: this is already its
/// own settings group rather than folded into Clinic or Pharmacy.
/// </summary>
public class DocumentTheme
{
    public string Footer { get; set; } = "Get well soon. Medicines once sold are not returnable.";

    /// <summary>
    /// Base64, not a file path and not a database column of its own. It rides
    /// inside the same Settings row as everything else, so it travels with
    /// every backup automatically.
    /// </summary>
    public string? LogoBase64 { get; set; }
    public string? LogoContentType { get; set; }

    public bool HasLogo => !string.IsNullOrWhiteSpace(LogoBase64);

    /// <summary>
    /// Whether the clinic's own identity - logo, name, address, phone, GSTIN -
    /// prints at the top of every document. True by default, so a clinic that
    /// never visits this setting keeps printing exactly what it always did.
    ///
    /// A clinic that puts its own pre-printed letterhead stationery through
    /// the printer wants that block off, or it prints twice. The space it
    /// occupied is still reserved rather than closed up, so the rest of the
    /// page lands where it does on a plain sheet and the pre-printed
    /// letterhead has somewhere to sit. The document's own title - "CASH
    /// RECEIPT" - keeps printing either way: that is not on the stationery.
    /// A lab report drops its footer too, and keeps clear of the stationery's.
    /// </summary>
    public bool PrintLetterhead { get; set; } = true;

    /// <summary>
    /// Which of the lab report layouts this clinic prints. Format A is the
    /// original, so a clinic that never visits the setting keeps printing
    /// exactly what it always did.
    ///
    /// This sits on the document theme rather than in the lab's own settings
    /// because it is a choice about how a document looks, like the letterhead
    /// switch and the font sizes around it - and it is where the clinic was
    /// already sent to change how its paperwork prints.
    /// </summary>
    public LabReportFormat LabReportFormat { get; set; } = LabReportFormat.A;

    /// <summary>
    /// The typeface every printed document uses. Null/blank means the
    /// compiled-in default rather than a literal font name baked in here, so
    /// a clinic that never visits this field keeps printing exactly what it
    /// always did.
    /// </summary>
    public string? PrintFontFamily { get; set; }

    /// <summary>
    /// Added to every font size on every printed document. Zero by default,
    /// so nothing changes size until a clinic asks it to.
    ///
    /// This is now the *global nudge* that sits on top of the per-element
    /// sizes below — move everything together without editing eight fields.
    /// It once carried the whole job, on the reasoning that a document's
    /// internal proportions are a design decision rather than a setting; that
    /// call has since been overridden deliberately.
    /// </summary>
    public double PrintFontSizeDelta { get; set; }

    /// <summary>
    /// The typeface the clinic's (or the pharmacy's) own name prints in, at
    /// the top of every document — separate from <see cref="PrintFontFamily"/>
    /// so the name can stand out in its own face without changing the body
    /// text everywhere else. Null/blank inherits <see cref="PrintFontFamily"/>.
    /// </summary>
    public string? TitleFontFamily { get; set; }

    /// <summary>
    /// Added to the clinic/pharmacy name's own size, on top of whatever
    /// <see cref="PrintFontSizeDelta"/> already adds to it along with
    /// everything else on the page — the two stack. Zero by default.
    /// </summary>
    public double TitleFontSizeDelta { get; set; }

    // ── Per-element sizes ────────────────────────────────────────────────
    //
    // Every default below is the number the desktop's DocumentBuilder uses,
    // so a clinic that never opens this screen prints exactly what HMS_WPF
    // prints. PrintFontSizeDelta still nudges all of them together on top.
    //
    // These are the recurring roles across all nine documents, not one knob
    // per document: the same eight sizes account for nearly every literal in
    // the printing layer, so exposing the roles covers the page without
    // asking a clinic to reason about nine separate layouts.

    /// <summary>The clinic's own name in the letterhead. The pharmacy's
    /// prints two points smaller, as on the desktop.</summary>
    public double LetterheadNameSize { get; set; } = 15;

    /// <summary>Address lines, phone and GSTIN under the name.</summary>
    public double ContactLineSize { get; set; } = 8;

    /// <summary>"CASH RECEIPT", "TAX INVOICE" — a label over the rule.</summary>
    public double DocumentKindSize { get; set; } = 8.6;

    /// <summary>The page default: prescription lines, notes, most prose.</summary>
    public double BodyTextSize { get; set; } = 9;

    /// <summary>Line items in the medicine, test and procedure tables. 8.4 - the desktop's
    /// own row size; this said 8.5 until a real print of each was measured side by side.</summary>
    public double TableRowSize { get; set; } = DesktopTableRowSize;

    /// <summary>What older installs saved as their "default" row size. Read back as untouched,
    /// so a clinic that once opened Document branding and pressed Save does not stay 0.1 off the
    /// desktop's page for ever.</summary>
    public const double LegacyTableRowSize = 8.5;
    public const double DesktopTableRowSize = 8.4;

    /// <summary>Column headings, and the small labels beside them. 7.6 - the desktop's own
    /// heading size; previously 7.5. See <see cref="LegacyTableRowSize"/>.</summary>
    public double TableHeaderSize { get; set; } = DesktopTableHeaderSize;

    public const double LegacyTableHeaderSize = 7.5;
    public const double DesktopTableHeaderSize = 7.6;

    /// <summary>The one figure a patient looks for — "RECEIVED", "NET
    /// PAYABLE".</summary>
    public double TotalsSize { get; set; } = 13;

    /// <summary>The footer note at the bottom of every document.</summary>
    public double FooterSize { get; set; } = 7.4;
}

/// <summary>How the application itself behaves, as opposed to who it is speaking for.</summary>
public class GeneralSettings
{
    /// <summary>
    /// How the OPD queue is drawn. Tiles suit a short list read at a glance; rows
    /// fit more people on screen. Which is better depends on how busy the clinic
    /// is, so it is the user's choice rather than ours.
    /// </summary>
    public QueueLayout QueueLayout { get; set; } = QueueLayout.Tiles;

    /// <summary>
    /// Light or dark. A counter under fluorescent light and a desk in a dim back
    /// room want different things, and it is the same person switching between
    /// them, so it is a setting rather than something we decide.
    /// </summary>
    public AppThemeKind Theme { get; set; } = AppThemeKind.Light;

    /// <summary>
    /// Off by default. Most clinics have no in-house lab, so the Diagnostics
    /// nav item, and everything it opens, stays out of the way until this is
    /// switched on under Settings → Features — the same "optional module"
    /// shape later features can reuse.
    /// </summary>
    public bool DiagnosticsEnabled { get; set; }

    /// <summary>
    /// On by default — unlike every other module toggle on this page. Every
    /// clinic already running this application is already using the OPD
    /// queue; a change that silently switched it off would break their
    /// clinic the moment they opened it. A dentist- or pediatrician-only
    /// clinic switches this off once, deliberately, during setup.
    /// </summary>
    public bool OpdEnabled { get; set; } = true;

    /// <summary>On by default, for the same reason as <see cref="OpdEnabled"/> —
    /// every existing install is already using the pharmacy counter.</summary>
    public bool PharmacyEnabled { get; set; } = true;

    /// <summary>
    /// Off by default. Advance booking, cancellation/reschedule, the daily
    /// check-in screen, and on-screen reminders — a clinic that only ever
    /// takes walk-ins has no use for any of it until this is switched on.
    /// </summary>
    public bool AppointmentsEnabled { get; set; }

    /// <summary>Off by default. Vaccine master, vaccination and growth
    /// history, and pediatric procedure billing.</summary>
    public bool PediatricsEnabled { get; set; }

    /// <summary>Off by default. Gynecology and antenatal care - background,
    /// pregnancies, antenatal visits and the checklist. Seen by doctors and the clinic Admin only.</summary>
    public bool GynecologyEnabled { get; set; }

    /// <summary>Off by default. Dental cases, sittings, replacements,
    /// packages and per-case payment collection.</summary>
    public bool DentistEnabled { get; set; }

    /// <summary>Off by default. The in-house lab module — analyte-level test
    /// master, report/panel configuration, packages, and result entry with a
    /// printed report. Distinct from <see cref="DiagnosticsEnabled"/>, which
    /// stays a flat named-test billing module for ad-hoc or sent-out work.</summary>
    public bool PathologyLabEnabled { get; set; }

    /// <summary>Off by default. Admissions, the bed board, the running IP bill,
    /// advances, final bill and discharge.</summary>
    public bool InpatientEnabled { get; set; }

    /// <summary>How IP bed days are counted. Midnight count unless the clinic chooses otherwise.</summary>
    public BedDayRule IpBedDayRule { get; set; } = BedDayRule.MidnightCount;

    /// <summary>For 24-hour blocks: hours past a whole day that are not charged as another day.</summary>
    public int IpGraceHours { get; set; } = 2;

    /// <summary>Whether a patient may be discharged with part of the bill unpaid - it then shows on the IP dues report.
    /// On by default: insurance cases routinely leave before the insurer pays.</summary>
    public bool IpAllowDischargeWithDues { get; set; } = true;

    /// <summary>Off by default. When on, the pharmacy, diagnostics, lab and procedure counters can put an
    /// admitted patient's bill on their IP bill instead of taking payment - the counter still chooses per bill.</summary>
    public bool IpLinkedBilling { get; set; }

    /// <summary>
    /// The most concession each kind of bill may carry without an Admin, as a percentage of
    /// that bill (0 to 100). 0, the default, means no concession except by an Admin.
    /// An Admin may always give more; every concession records who gave it and why.
    /// </summary>
    public decimal ConcessionMaxOpdPercent { get; set; }
    public decimal ConcessionMaxPharmacyPercent { get; set; }
    public decimal ConcessionMaxDiagnosticsPercent { get; set; }
    public decimal ConcessionMaxLabPercent { get; set; }
    public decimal ConcessionMaxProceduresPercent { get; set; }
    public decimal ConcessionMaxDentalPercent { get; set; }
    public decimal ConcessionMaxInpatientPercent { get; set; }

    /// <summary>
    /// The concession each kind of bill starts with, as a percentage of that bill (0 to 100): the
    /// counter finds it already filled in, with a reason, and can change or clear it. 0, the
    /// default, fills in nothing. Never more than that bill's limit, or a desk that is not Admin
    /// could not save a bill as it opens; <see cref="SettingsService.SaveGeneralAsync"/> refuses it.
    /// </summary>
    public decimal ConcessionDefaultOpdPercent { get; set; }
    public decimal ConcessionDefaultPharmacyPercent { get; set; }
    public decimal ConcessionDefaultDiagnosticsPercent { get; set; }
    public decimal ConcessionDefaultLabPercent { get; set; }
    public decimal ConcessionDefaultProceduresPercent { get; set; }
    public decimal ConcessionDefaultDentalPercent { get; set; }
    public decimal ConcessionDefaultInpatientPercent { get; set; }

    /// <summary>The concession one kind of bill starts with.</summary>
    public decimal ConcessionDefaultPercent(ConcessionBill bill) => bill switch
    {
        ConcessionBill.Opd => ConcessionDefaultOpdPercent,
        ConcessionBill.Pharmacy => ConcessionDefaultPharmacyPercent,
        ConcessionBill.Diagnostics => ConcessionDefaultDiagnosticsPercent,
        ConcessionBill.Lab => ConcessionDefaultLabPercent,
        ConcessionBill.Procedures => ConcessionDefaultProceduresPercent,
        ConcessionBill.Dental => ConcessionDefaultDentalPercent,
        ConcessionBill.Inpatient => ConcessionDefaultInpatientPercent,
        _ => 0
    };

    /// <summary>The limit for one kind of bill.</summary>
    public decimal ConcessionMaxPercent(ConcessionBill bill) => bill switch
    {
        ConcessionBill.Opd => ConcessionMaxOpdPercent,
        ConcessionBill.Pharmacy => ConcessionMaxPharmacyPercent,
        ConcessionBill.Diagnostics => ConcessionMaxDiagnosticsPercent,
        ConcessionBill.Lab => ConcessionMaxLabPercent,
        ConcessionBill.Procedures => ConcessionMaxProceduresPercent,
        ConcessionBill.Dental => ConcessionMaxDentalPercent,
        ConcessionBill.Inpatient => ConcessionMaxInpatientPercent,
        _ => 0
    };

    /// <summary>
    /// What this clinic sends on WhatsApp, each off until the clinic opts in.
    /// They only take effect while platform support has WhatsApp switched on
    /// for the clinic (the platform console) - each message costs money.
    ///   Bills         - a "Send on WhatsApp" button beside every bill and receipt print.
    ///   Prescriptions - the same beside the prescription print.
    ///   Reminders     - the "Send WhatsApp reminder" button on the Reminders screen.
    /// </summary>
    public bool WhatsAppBills { get; set; }
    public bool WhatsAppPrescriptions { get; set; }
    public bool WhatsAppReminders { get; set; }

    /// <summary>The WhatsApp welcome goes out by itself when an appointment is
    /// booked. Off, the desk sends it with the "WhatsApp welcome" button.</summary>
    public bool WhatsAppWelcome { get; set; }

    /// <summary>
    /// On by default. Whether this clinic shows the festive theme platform support schedules -
    /// Christmas, Sankranthi - on its screens and waiting-room board. Off keeps its usual colours.
    /// </summary>
    public bool FestiveDecorations { get; set; } = true;

    /// <summary>
    /// Whether at least one clinical module — OPD, Pharmacy, or any of the
    /// newer ones — is switched on. All seven off at once would leave an
    /// empty nav bar and an unusable application, so
    /// <see cref="SettingsService.SaveGeneralAsync"/> refuses to save that
    /// state; this is what it checks.
    /// </summary>
    public bool AnyModuleEnabled =>
        OpdEnabled || PharmacyEnabled || DiagnosticsEnabled || AppointmentsEnabled
        || PediatricsEnabled || GynecologyEnabled || DentistEnabled || PathologyLabEnabled || InpatientEnabled;
}

/// <summary>
/// The waiting-room television, as the clinic's Admin sets it up.
///
/// The key is kept and shown in plain text on purpose. Settings has to show
/// it so somebody can copy the address onto the television, and it unlocks
/// exactly one thing: a board of token numbers and names that the waiting
/// room is already looking at. It is not a sign-in, carries no session, and
/// reaches nothing else. Regenerating it makes every address handed out
/// before now a dead end.
/// </summary>
public class WaitingDisplaySettings
{
    /// <summary>Off until the clinic turns it on. While it is off the key opens
    /// nothing, and the board is reachable only by someone already signed in.</summary>
    public bool Enabled { get; set; }

    /// <summary>Empty until the display is first switched on.</summary>
    public string Key { get; set; } = "";
}

public enum QueueLayout
{
    Tiles = 0,
    Rows = 1
}

/// <summary>
/// Which sitting the OPD screen is showing. Full day is the safe default: it
/// hides nobody, which matters because a visit booked outside both windows —
/// two in the afternoon, say — belongs to neither session.
/// </summary>
public enum ClinicSession
{
    FullDay = 0,
    Morning = 1,
    Evening = 2
}

/// <summary>
/// Everything a tenant remembers between sessions: who the clinic and the
/// pharmacy are, how documents are branded, and how the software itself
/// behaves — every module toggle from the desktop's Settings → Features
/// carries over unchanged, so a clinic that registers for the web edition
/// gets the same configurability. Backed by one key/value table per tenant
/// (AppDbContext's global filter already scopes every read/write here to
/// the caller's clinic), so every field here is a row, not a column.
/// </summary>
public class SettingsService(IDbContextFactory<AppDbContext> factory)
{
    // ── Clinic ─────────────────────────────────────────────────────────────
    private const string KeyClinicName = "clinic.name";
    private const string KeyClinicAddress = "clinic.address";
    private const string KeyClinicAddress2 = "clinic.address2";
    private const string KeyClinicPhone = "clinic.phone";
    private const string KeyClinicGstRegistered = "clinic.gstregistered";
    private const string KeyClinicGstin = "clinic.gstin";
    private const string KeyClinicMorningFrom = "clinic.morningfrom";
    private const string KeyClinicMorningTo = "clinic.morningto";
    private const string KeyClinicEveningFrom = "clinic.eveningfrom";
    private const string KeyClinicEveningTo = "clinic.eveningto";
    private const string KeyClinicFooter = "clinic.footer";
    private const string KeyLabSignatoryName = "clinic.lab.signatory.name";
    private const string KeyLabSignatoryQualification = "clinic.lab.signatory.qualification";
    private const string KeyLabSignatoryDesignation = "clinic.lab.signatory.designation";

    // ── Pharmacy ───────────────────────────────────────────────────────────
    private const string KeyPharmacyName = "pharmacy.name";
    private const string KeyPharmacyAddress = "pharmacy.address";
    private const string KeyPharmacyAddress2 = "pharmacy.address2";
    private const string KeyPharmacyPhone = "pharmacy.phone";
    private const string KeyPharmacyGstRegistered = "pharmacy.gstregistered";
    private const string KeyPharmacyGstin = "pharmacy.gstin";
    private const string KeyPharmacyLicence = "pharmacy.druglicence";
    private const string KeyPharmacyPharmacist = "pharmacy.pharmacist";
    private const string KeyPharmacyFooter = "pharmacy.footer";

    // ── Document branding ─────────────────────────────────────────────────
    private const string KeyDocsFooter = "docs.footer";
    private const string KeyDocsPrintLetterhead = "docs.print.letterhead";
    private const string KeyDocsLabReportFormat = "docs.lab.format";
    private const string KeyDocsLogoBase64 = "docs.logo.base64";
    private const string KeyDocsLogoContentType = "docs.logo.contenttype";
    private const string KeyDocsPrintFontFamily = "docs.print.fontfamily";
    private const string KeyDocsPrintFontSizeDelta = "docs.print.fontsizedelta";
    private const string KeyDocsTitleFontFamily = "docs.title.fontfamily";
    private const string KeyDocsTitleFontSizeDelta = "docs.title.fontsizedelta";

    private const string KeyDocsLetterheadNameSize = "docs.size.letterheadname";
    private const string KeyDocsContactLineSize = "docs.size.contactline";
    private const string KeyDocsDocumentKindSize = "docs.size.documentkind";
    private const string KeyDocsBodyTextSize = "docs.size.bodytext";
    private const string KeyDocsTableRowSize = "docs.size.tablerow";
    private const string KeyDocsTableHeaderSize = "docs.size.tableheader";
    private const string KeyDocsTotalsSize = "docs.size.totals";
    private const string KeyDocsFooterSize = "docs.size.footer";

    // ── General ────────────────────────────────────────────────────────────
    private const string KeyQueueLayout = "opd.queuelayout";
    private const string KeyTheme = "ui.theme";
    private const string KeyDiagnosticsEnabled = "features.diagnostics.enabled";
    private const string KeyOpdEnabled = "features.opd.enabled";
    private const string KeyPharmacyEnabled = "features.pharmacy.enabled";
    private const string KeyAppointmentsEnabled = "features.appointments.enabled";
    private const string KeyPediatricsEnabled = "features.pediatrics.enabled";
    private const string KeyGynecologyEnabled = "features.gynecology.enabled";
    private const string KeyDentistEnabled = "features.dentist.enabled";
    private const string KeyPathologyLabEnabled = "features.pathologylab.enabled";
    private const string KeyInpatientEnabled = "features.inpatient.enabled";
    private const string KeyIpBedDayRule = "inpatient.beddayrule";
    private const string KeyIpGraceHours = "inpatient.gracehours";
    private const string KeyIpAllowDischargeWithDues = "inpatient.dischargewithdues";
    private const string KeyConcessionOpd = "concession.max.opd";
    private const string KeyConcessionPharmacy = "concession.max.pharmacy";
    private const string KeyConcessionDiagnostics = "concession.max.diagnostics";
    private const string KeyConcessionLab = "concession.max.lab";
    private const string KeyConcessionProcedures = "concession.max.procedures";
    private const string KeyConcessionDental = "concession.max.dental";
    private const string KeyConcessionInpatient = "concession.max.inpatient";
    private const string KeyConcessionDefaultOpd = "concession.default.opd";
    private const string KeyConcessionDefaultPharmacy = "concession.default.pharmacy";
    private const string KeyConcessionDefaultDiagnostics = "concession.default.diagnostics";
    private const string KeyConcessionDefaultLab = "concession.default.lab";
    private const string KeyConcessionDefaultProcedures = "concession.default.procedures";
    private const string KeyConcessionDefaultDental = "concession.default.dental";
    private const string KeyConcessionDefaultInpatient = "concession.default.inpatient";
    private const string KeyIpLinkedBilling = "inpatient.linkedbilling";
    private const string KeyWhatsAppBills = "whatsapp.bills";
    private const string KeyWhatsAppPrescriptions = "whatsapp.prescriptions";
    private const string KeyWhatsAppReminders = "whatsapp.reminders";
    private const string KeyWhatsAppWelcome = "whatsapp.welcome";
    private const string KeyFestiveDecorations = "ui.festive";

    // ── Waiting-room display ───────────────────────────────────────────────
    private const string KeyWaitingDisplayEnabled = "display.enabled";

    /// <summary>Internal rather than private: <see cref="WaitingDisplayService"/> looks a
    /// clinic up by this row's value, which is the one read in this application that spans
    /// tenants on purpose.</summary>
    internal const string KeyWaitingDisplayKey = "display.key";

    public async Task<ClinicProfile> GetClinicAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var map = await SettingsCache.MapAsync(db);

        var fallback = new ClinicProfile();
        return new ClinicProfile
        {
            Name = Get(map, KeyClinicName, fallback.Name),
            AddressLine = Get(map, KeyClinicAddress, fallback.AddressLine),
            AddressLine2 = Get(map, KeyClinicAddress2, fallback.AddressLine2),
            Phone = Get(map, KeyClinicPhone, fallback.Phone),
            GstRegistered = Bool(map, KeyClinicGstRegistered),
            Gstin = Get(map, KeyClinicGstin, fallback.Gstin),
            FooterText = Get(map, KeyClinicFooter, fallback.FooterText),
            LabSignatoryName = Get(map, KeyLabSignatoryName, ""),
            LabSignatoryQualification = Get(map, KeyLabSignatoryQualification, ""),
            LabSignatoryDesignation = Get(map, KeyLabSignatoryDesignation, ""),
            MorningFrom = Time(map, KeyClinicMorningFrom, fallback.MorningFrom),
            MorningTo = Time(map, KeyClinicMorningTo, fallback.MorningTo),
            EveningFrom = Time(map, KeyClinicEveningFrom, fallback.EveningFrom),
            EveningTo = Time(map, KeyClinicEveningTo, fallback.EveningTo)
        };
    }

    public async Task SaveClinicAsync(ClinicProfile profile)
    {
        await using var db = await factory.CreateDbContextAsync();

        await SetAsync(db, KeyClinicName, profile.Name);
        await SetAsync(db, KeyClinicAddress, profile.AddressLine);
        await SetAsync(db, KeyClinicAddress2, profile.AddressLine2);
        await SetAsync(db, KeyClinicPhone, profile.Phone);
        await SetAsync(db, KeyClinicGstRegistered, profile.GstRegistered.ToString());
        await SetAsync(db, KeyClinicGstin, profile.Gstin);
        await SetAsync(db, KeyClinicFooter, profile.FooterText);
        await SetAsync(db, KeyLabSignatoryName, profile.LabSignatoryName ?? "");
        await SetAsync(db, KeyLabSignatoryQualification, profile.LabSignatoryQualification ?? "");
        await SetAsync(db, KeyLabSignatoryDesignation, profile.LabSignatoryDesignation ?? "");

        // "hh\:mm" rather than the default, which would write 10:00:00 and read
        // back the same — correct, but nobody hand-editing the table wants to
        // count the colons.
        await SetAsync(db, KeyClinicMorningFrom, profile.MorningFrom.ToString(@"hh\:mm"));
        await SetAsync(db, KeyClinicMorningTo, profile.MorningTo.ToString(@"hh\:mm"));
        await SetAsync(db, KeyClinicEveningFrom, profile.EveningFrom.ToString(@"hh\:mm"));
        await SetAsync(db, KeyClinicEveningTo, profile.EveningTo.ToString(@"hh\:mm"));

        await db.SaveChangesAsync();
    }

    public async Task<PharmacyProfile> GetPharmacyAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var map = await SettingsCache.MapAsync(db);

        var fallback = new PharmacyProfile();
        return new PharmacyProfile
        {
            Name = Get(map, KeyPharmacyName, fallback.Name),
            AddressLine = Get(map, KeyPharmacyAddress, fallback.AddressLine),
            AddressLine2 = Get(map, KeyPharmacyAddress2, fallback.AddressLine2),
            Phone = Get(map, KeyPharmacyPhone, fallback.Phone),
            GstRegistered = Bool(map, KeyPharmacyGstRegistered),
            Gstin = Get(map, KeyPharmacyGstin, fallback.Gstin),
            DrugLicenceNo = Get(map, KeyPharmacyLicence, fallback.DrugLicenceNo),
            PharmacistName = Get(map, KeyPharmacyPharmacist, fallback.PharmacistName),
            FooterText = Get(map, KeyPharmacyFooter, fallback.FooterText)
        };
    }

    public async Task SavePharmacyAsync(PharmacyProfile profile)
    {
        await using var db = await factory.CreateDbContextAsync();

        await SetAsync(db, KeyPharmacyName, profile.Name);
        await SetAsync(db, KeyPharmacyAddress, profile.AddressLine);
        await SetAsync(db, KeyPharmacyAddress2, profile.AddressLine2);
        await SetAsync(db, KeyPharmacyPhone, profile.Phone);
        await SetAsync(db, KeyPharmacyGstRegistered, profile.GstRegistered.ToString());
        await SetAsync(db, KeyPharmacyGstin, profile.Gstin);
        await SetAsync(db, KeyPharmacyLicence, profile.DrugLicenceNo);
        await SetAsync(db, KeyPharmacyPharmacist, profile.PharmacistName);
        await SetAsync(db, KeyPharmacyFooter, profile.FooterText);

        await db.SaveChangesAsync();
    }

    public async Task<DocumentTheme> GetDocumentThemeAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var map = await SettingsCache.MapAsync(db);

        var fallback = new DocumentTheme();
        return new DocumentTheme
        {
            Footer = Get(map, KeyDocsFooter, fallback.Footer),
            PrintLetterhead = BoolDefault(map, KeyDocsPrintLetterhead, fallback.PrintLetterhead),
            LabReportFormat = EnumDefault(map, KeyDocsLabReportFormat, fallback.LabReportFormat),
            LogoBase64 = map.TryGetValue(KeyDocsLogoBase64, out var b64) && !string.IsNullOrWhiteSpace(b64) ? b64 : null,
            LogoContentType = map.TryGetValue(KeyDocsLogoContentType, out var ct) && !string.IsNullOrWhiteSpace(ct) ? ct : null,
            PrintFontFamily = map.TryGetValue(KeyDocsPrintFontFamily, out var font) && !string.IsNullOrWhiteSpace(font) ? font : null,
            PrintFontSizeDelta = Double(map, KeyDocsPrintFontSizeDelta, fallback.PrintFontSizeDelta),
            TitleFontFamily = map.TryGetValue(KeyDocsTitleFontFamily, out var titleFont) && !string.IsNullOrWhiteSpace(titleFont) ? titleFont : null,
            TitleFontSizeDelta = Double(map, KeyDocsTitleFontSizeDelta, fallback.TitleFontSizeDelta),
            LetterheadNameSize = Double(map, KeyDocsLetterheadNameSize, fallback.LetterheadNameSize),
            ContactLineSize = Double(map, KeyDocsContactLineSize, fallback.ContactLineSize),
            DocumentKindSize = Double(map, KeyDocsDocumentKindSize, fallback.DocumentKindSize),
            BodyTextSize = Double(map, KeyDocsBodyTextSize, fallback.BodyTextSize),
            TableRowSize = Untouched(Double(map, KeyDocsTableRowSize, fallback.TableRowSize),
                DocumentTheme.LegacyTableRowSize, fallback.TableRowSize),
            TableHeaderSize = Untouched(Double(map, KeyDocsTableHeaderSize, fallback.TableHeaderSize),
                DocumentTheme.LegacyTableHeaderSize, fallback.TableHeaderSize),
            TotalsSize = Double(map, KeyDocsTotalsSize, fallback.TotalsSize),
            FooterSize = Double(map, KeyDocsFooterSize, fallback.FooterSize)
        };
    }

    /// <summary>A size saved as the previous default was never a choice - Save writes every size,
    /// customised or not - so it is read back as the current default.</summary>
    private static double Untouched(double stored, double legacyDefault, double current)
        => Math.Abs(stored - legacyDefault) < 0.0001 ? current : stored;

    public async Task SaveDocumentThemeAsync(DocumentTheme theme)
    {
        await using var db = await factory.CreateDbContextAsync();

        await SetAsync(db, KeyDocsFooter, theme.Footer);
        await SetAsync(db, KeyDocsPrintLetterhead, theme.PrintLetterhead.ToString());
        await SetAsync(db, KeyDocsLabReportFormat, theme.LabReportFormat.ToString());
        await SetAsync(db, KeyDocsLogoBase64, theme.LogoBase64 ?? "");
        await SetAsync(db, KeyDocsLogoContentType, theme.LogoContentType ?? "");
        await SetAsync(db, KeyDocsPrintFontFamily, theme.PrintFontFamily ?? "");
        await SetAsync(db, KeyDocsPrintFontSizeDelta, theme.PrintFontSizeDelta.ToString(System.Globalization.CultureInfo.InvariantCulture));
        await SetAsync(db, KeyDocsTitleFontFamily, theme.TitleFontFamily ?? "");
        await SetAsync(db, KeyDocsTitleFontSizeDelta, theme.TitleFontSizeDelta.ToString(System.Globalization.CultureInfo.InvariantCulture));

        var inv = System.Globalization.CultureInfo.InvariantCulture;
        await SetAsync(db, KeyDocsLetterheadNameSize, theme.LetterheadNameSize.ToString(inv));
        await SetAsync(db, KeyDocsContactLineSize, theme.ContactLineSize.ToString(inv));
        await SetAsync(db, KeyDocsDocumentKindSize, theme.DocumentKindSize.ToString(inv));
        await SetAsync(db, KeyDocsBodyTextSize, theme.BodyTextSize.ToString(inv));
        await SetAsync(db, KeyDocsTableRowSize, theme.TableRowSize.ToString(inv));
        await SetAsync(db, KeyDocsTableHeaderSize, theme.TableHeaderSize.ToString(inv));
        await SetAsync(db, KeyDocsTotalsSize, theme.TotalsSize.ToString(inv));
        await SetAsync(db, KeyDocsFooterSize, theme.FooterSize.ToString(inv));

        await db.SaveChangesAsync();
    }

    public async Task<GeneralSettings> GetGeneralAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var map = await SettingsCache.MapAsync(db);

        var fallback = new GeneralSettings();
        return new GeneralSettings
        {
            QueueLayout = Enum.TryParse<QueueLayout>(Get(map, KeyQueueLayout, ""), out var layout)
                ? layout : fallback.QueueLayout,
            Theme = Enum.TryParse<AppThemeKind>(Get(map, KeyTheme, ""), out var theme)
                ? theme : fallback.Theme,
            DiagnosticsEnabled = Bool(map, KeyDiagnosticsEnabled),
            OpdEnabled = BoolDefault(map, KeyOpdEnabled, true),
            PharmacyEnabled = BoolDefault(map, KeyPharmacyEnabled, true),
            AppointmentsEnabled = Bool(map, KeyAppointmentsEnabled),
            PediatricsEnabled = Bool(map, KeyPediatricsEnabled),
            GynecologyEnabled = Bool(map, KeyGynecologyEnabled),
            DentistEnabled = Bool(map, KeyDentistEnabled),
            PathologyLabEnabled = Bool(map, KeyPathologyLabEnabled),
            InpatientEnabled = Bool(map, KeyInpatientEnabled),
            IpBedDayRule = Enum.TryParse<BedDayRule>(Get(map, KeyIpBedDayRule, ""), out var rule) ? rule : fallback.IpBedDayRule,
            IpGraceHours = int.TryParse(Get(map, KeyIpGraceHours, ""), out var grace) ? Math.Clamp(grace, 0, 12) : fallback.IpGraceHours,
            IpAllowDischargeWithDues = BoolDefault(map, KeyIpAllowDischargeWithDues, true),
            IpLinkedBilling = BoolDefault(map, KeyIpLinkedBilling, false),
            ConcessionMaxOpdPercent = Percent(map, KeyConcessionOpd),
            ConcessionMaxPharmacyPercent = Percent(map, KeyConcessionPharmacy),
            ConcessionMaxDiagnosticsPercent = Percent(map, KeyConcessionDiagnostics),
            ConcessionMaxLabPercent = Percent(map, KeyConcessionLab),
            ConcessionMaxProceduresPercent = Percent(map, KeyConcessionProcedures),
            ConcessionMaxDentalPercent = Percent(map, KeyConcessionDental),
            ConcessionMaxInpatientPercent = Percent(map, KeyConcessionInpatient),
            ConcessionDefaultOpdPercent = Percent(map, KeyConcessionDefaultOpd),
            ConcessionDefaultPharmacyPercent = Percent(map, KeyConcessionDefaultPharmacy),
            ConcessionDefaultDiagnosticsPercent = Percent(map, KeyConcessionDefaultDiagnostics),
            ConcessionDefaultLabPercent = Percent(map, KeyConcessionDefaultLab),
            ConcessionDefaultProceduresPercent = Percent(map, KeyConcessionDefaultProcedures),
            ConcessionDefaultDentalPercent = Percent(map, KeyConcessionDefaultDental),
            ConcessionDefaultInpatientPercent = Percent(map, KeyConcessionDefaultInpatient),
            WhatsAppBills = Bool(map, KeyWhatsAppBills),
            WhatsAppPrescriptions = Bool(map, KeyWhatsAppPrescriptions),
            WhatsAppReminders = Bool(map, KeyWhatsAppReminders),
            WhatsAppWelcome = Bool(map, KeyWhatsAppWelcome),
            FestiveDecorations = BoolDefault(map, KeyFestiveDecorations, true),
        };
    }

    /// <summary>A kind of bill as Settings names it.</summary>
    private static string ConcessionBillName(ConcessionBill bill) => bill switch
    {
        ConcessionBill.Opd => "OPD fee",
        ConcessionBill.Pharmacy => "pharmacy bill",
        ConcessionBill.Diagnostics => "diagnostics bill",
        ConcessionBill.Lab => "lab bill",
        ConcessionBill.Procedures => "procedure bill",
        ConcessionBill.Dental => "dental case",
        ConcessionBill.Inpatient => "IP bill",
        _ => bill.ToString()
    };

    /// <summary>
    /// Refuses to write a state where every module — OPD, Pharmacy and every
    /// newer one — is off at once: that would empty the nav bar and leave
    /// nothing to turn a module back on from. See
    /// <see cref="GeneralSettings.AnyModuleEnabled"/>.
    /// </summary>
    public async Task SaveGeneralAsync(GeneralSettings settings)
    {
        if (!settings.AnyModuleEnabled)
            throw new InvalidOperationException(
                "At least one module — OPD, Pharmacy, or one of the others — has to stay switched on.");

        // A default over the limit would open every bill already refused for anyone but an Admin.
        foreach (var bill in Enum.GetValues<ConcessionBill>())
        {
            var start = Math.Clamp(settings.ConcessionDefaultPercent(bill), 0, 100);
            var limit = Math.Clamp(settings.ConcessionMaxPercent(bill), 0, 100);
            if (start > limit)
                throw new InvalidOperationException(
                    $"The default concession on the {ConcessionBillName(bill)} ({start:0.##}%) is more than its limit ({limit:0.##}%). Lower the default or raise the limit.");
        }

        await using var db = await factory.CreateDbContextAsync();

        await SetAsync(db, KeyQueueLayout, settings.QueueLayout.ToString());
        await SetAsync(db, KeyTheme, settings.Theme.ToString());
        await SetAsync(db, KeyDiagnosticsEnabled, settings.DiagnosticsEnabled.ToString());
        await SetAsync(db, KeyOpdEnabled, settings.OpdEnabled.ToString());
        await SetAsync(db, KeyPharmacyEnabled, settings.PharmacyEnabled.ToString());
        await SetAsync(db, KeyAppointmentsEnabled, settings.AppointmentsEnabled.ToString());
        await SetAsync(db, KeyPediatricsEnabled, settings.PediatricsEnabled.ToString());
        await SetAsync(db, KeyGynecologyEnabled, settings.GynecologyEnabled.ToString());
        await SetAsync(db, KeyDentistEnabled, settings.DentistEnabled.ToString());
        await SetAsync(db, KeyPathologyLabEnabled, settings.PathologyLabEnabled.ToString());
        await SetAsync(db, KeyInpatientEnabled, settings.InpatientEnabled.ToString());
        await SetAsync(db, KeyIpBedDayRule, settings.IpBedDayRule.ToString());
        await SetAsync(db, KeyIpGraceHours, Math.Clamp(settings.IpGraceHours, 0, 12).ToString());
        await SetAsync(db, KeyIpAllowDischargeWithDues, settings.IpAllowDischargeWithDues.ToString());
        await SetAsync(db, KeyIpLinkedBilling, settings.IpLinkedBilling.ToString());
        await SetAsync(db, KeyConcessionOpd, PercentText(settings.ConcessionMaxOpdPercent));
        await SetAsync(db, KeyConcessionPharmacy, PercentText(settings.ConcessionMaxPharmacyPercent));
        await SetAsync(db, KeyConcessionDiagnostics, PercentText(settings.ConcessionMaxDiagnosticsPercent));
        await SetAsync(db, KeyConcessionLab, PercentText(settings.ConcessionMaxLabPercent));
        await SetAsync(db, KeyConcessionProcedures, PercentText(settings.ConcessionMaxProceduresPercent));
        await SetAsync(db, KeyConcessionDental, PercentText(settings.ConcessionMaxDentalPercent));
        await SetAsync(db, KeyConcessionInpatient, PercentText(settings.ConcessionMaxInpatientPercent));
        await SetAsync(db, KeyConcessionDefaultOpd, PercentText(settings.ConcessionDefaultOpdPercent));
        await SetAsync(db, KeyConcessionDefaultPharmacy, PercentText(settings.ConcessionDefaultPharmacyPercent));
        await SetAsync(db, KeyConcessionDefaultDiagnostics, PercentText(settings.ConcessionDefaultDiagnosticsPercent));
        await SetAsync(db, KeyConcessionDefaultLab, PercentText(settings.ConcessionDefaultLabPercent));
        await SetAsync(db, KeyConcessionDefaultProcedures, PercentText(settings.ConcessionDefaultProceduresPercent));
        await SetAsync(db, KeyConcessionDefaultDental, PercentText(settings.ConcessionDefaultDentalPercent));
        await SetAsync(db, KeyConcessionDefaultInpatient, PercentText(settings.ConcessionDefaultInpatientPercent));
        await SetAsync(db, KeyWhatsAppBills, settings.WhatsAppBills.ToString());
        await SetAsync(db, KeyWhatsAppPrescriptions, settings.WhatsAppPrescriptions.ToString());
        await SetAsync(db, KeyWhatsAppReminders, settings.WhatsAppReminders.ToString());
        await SetAsync(db, KeyWhatsAppWelcome, settings.WhatsAppWelcome.ToString());
        await SetAsync(db, KeyFestiveDecorations, settings.FestiveDecorations.ToString());

        await db.SaveChangesAsync();
    }

    public async Task<WaitingDisplaySettings> GetWaitingDisplayAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var map = await SettingsCache.MapAsync(db);

        return new WaitingDisplaySettings
        {
            Enabled = Bool(map, KeyWaitingDisplayEnabled),
            Key = Get(map, KeyWaitingDisplayKey, ""),
        };
    }

    /// <summary>
    /// Turns the waiting-room display on or off, and mints its key.
    ///
    /// A key is made the first time the display is switched on, and never
    /// thrown away afterwards: switching the display off and on again should
    /// not silently kill a television somebody set up months ago. Replacing
    /// it is a separate, deliberate act — <paramref name="regenerate"/> —
    /// which is also how a clinic revokes an address that got out.
    /// </summary>
    public async Task<WaitingDisplaySettings> SaveWaitingDisplayAsync(bool enabled, bool regenerate = false)
    {
        await using var db = await factory.CreateDbContextAsync();
        var map = await SettingsCache.MapAsync(db);

        var key = Get(map, KeyWaitingDisplayKey, "");
        if (regenerate || (enabled && key.Length == 0)) key = NewDisplayKey();

        await SetAsync(db, KeyWaitingDisplayEnabled, enabled.ToString());
        await SetAsync(db, KeyWaitingDisplayKey, key);
        await db.SaveChangesAsync();

        return new WaitingDisplaySettings { Enabled = enabled, Key = key };
    }

    /// <summary>256 bits, URL-safe: it is typed into a television's address bar and
    /// lives in a bookmark, so no padding and nothing that needs escaping.</summary>
    private static string NewDisplayKey()
    {
        var bytes = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes).Replace('+', '-').Replace('/', '_').TrimEnd('=');
    }

    private static string Get(Dictionary<string, string> map, string key, string fallback)
        => map.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value : fallback;

    private static bool Bool(Dictionary<string, string> map, string key)
        => bool.TryParse(Get(map, key, ""), out var value) && value;

    /// <summary>Like <see cref="Bool"/>, but for a toggle that defaults to
    /// <c>true</c> rather than <c>false</c> when the row does not exist yet —
    /// see <see cref="GeneralSettings.OpdEnabled"/> and
    /// <see cref="GeneralSettings.PharmacyEnabled"/>.</summary>
    /// <summary>
    /// A stored enum, falling back when the key was never written or no
    /// longer names a member. A value saved by a later version of the product
    /// and read back by an earlier one must not throw - the clinic gets the
    /// fallback layout and can pick again, which beats a settings screen that
    /// will not load.
    /// </summary>
    private static TEnum EnumDefault<TEnum>(Dictionary<string, string> map, string key, TEnum fallback)
        where TEnum : struct, Enum =>
        map.TryGetValue(key, out var raw) && Enum.TryParse<TEnum>(raw, ignoreCase: true, out var parsed)
        && Enum.IsDefined(parsed)
            ? parsed
            : fallback;

    private static bool BoolDefault(Dictionary<string, string> map, string key, bool fallback)
        => bool.TryParse(Get(map, key, ""), out var value) ? value : fallback;

    /// <summary>
    /// A stored time, or the default when the row is missing or unreadable. An
    /// unparseable session window would otherwise hide the whole queue.
    /// </summary>
    private static TimeSpan Time(Dictionary<string, string> map, string key, TimeSpan fallback)
        => TimeSpan.TryParse(Get(map, key, ""), out var parsed) ? parsed : fallback;

    /// <summary>A stored number, or the default when the row is missing or
    /// unreadable — same reasoning as <see cref="Time"/>.</summary>
    private static double Double(Dictionary<string, string> map, string key, double fallback)
        => double.TryParse(Get(map, key, ""), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var parsed) ? parsed : fallback;

    /// <summary>A concession limit: 0 to 100, 0 when missing or unreadable.</summary>
    private static decimal Percent(Dictionary<string, string> map, string key)
        => decimal.TryParse(Get(map, key, ""), System.Globalization.NumberStyles.Number,
            System.Globalization.CultureInfo.InvariantCulture, out var parsed) ? Math.Clamp(parsed, 0, 100) : 0;

    private static string PercentText(decimal value)
        => Math.Clamp(Math.Round(value, 2), 0, 100).ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static async Task SetAsync(AppDbContext db, string key, string? value)
    {
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == key);
        if (row is null)
            db.Settings.Add(new Setting { Key = key, Value = value ?? "" });
        else
            row.Value = value ?? "";
    }
}
