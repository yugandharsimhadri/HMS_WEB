// Mirrors the shapes SivayaanHMS.Api actually returns (JsonStringEnumConverter
// is registered server-side, so enums arrive as strings like "Male", not 1).

export interface LoginResponse {
  token: string;
  username: string;
  role: string;
  mustChangePassword: boolean;
  clinicName: string;
}

export interface ForgotPasswordResponse {
  /** The same sentence whether or not the account exists — see the API. */
  message: string;
  /** Opaque; identifies this reset to the next two steps. Issued for every
   *  request alike, so it says nothing about whether the account exists. */
  resetToken?: string;
}

/** GET /api/auth/options — deployment settings the sign-in screens need. */
export interface AuthOptionsResponse {
  /** PasswordReset:Enabled. False: no "Forgot password"; the clinic admin resets passwords. */
  passwordResetEnabled: boolean;
  /** SivaCom:Enabled (default false). False: the original reset page. True: the three-step SivaCom page. */
  sivaComEnabled: boolean;
  /** A festive theme meant for every clinic, for the sign-in page. */
  festive: FestiveToday;
}

/** Enums.cs FestiveKind. */
export type FestiveKind = 'Christmas' | 'Sankranthi';

/** GET /api/app/festive (and part of /api/app/start): the theme showing today. `kind` null: none.
 *  `greeting` may hold "{clinic}", filled in with the clinic's name on screen. */
export interface FestiveToday {
  kind: FestiveKind | null;
  greeting: string | null;
  greetingLocal: string | null;
}

/** GET /api/platform/themes - a festive theme as support's console edits it. */
export interface FestiveThemeView {
  kind: FestiveKind;
  isOn: boolean;
  startsOn: string;
  endsOn: string;
  greeting: string;
  greetingLocal: string | null;
  everyClinic: boolean;
  clinicIds: string[];
  updatedAt: string | null;
  updatedBy: string | null;
}

/** PUT /api/platform/themes/{kind}. Dates are plain YYYY-MM-DD. */
export interface FestiveThemeEdit {
  isOn: boolean;
  startsOn: string;
  endsOn: string;
  greeting: string;
  greetingLocal: string | null;
  everyClinic: boolean;
  clinicIds: string[];
}

/** What verify-reset-code and reset-password answer — on success and, as the
 *  ApiError body, on failure. */
export interface ResetStepResponse {
  status:
    | 'VERIFIED'
    | 'PASSWORD_CHANGED'
    | 'INVALID_OTP'
    | 'EXPIRED'
    | 'ATTEMPTS_EXCEEDED'
    | 'ALREADY_USED'
    | 'CANCELLED'
    | 'NOT_VERIFIED'
    | 'INVALID_PASSWORD'
    | 'RATE_LIMITED'
    | 'DISABLED'
    | 'TEMPORARY_ERROR';
  message: string;
  remainingAttempts?: number | null;
}

export interface RegisterTenantResponse {
  tenantId: string;
  slug: string;
  adminUsername: string;
}

// ── Data health ─────────────────────────────────────────────────────────

export type HealthProblem =
  | 'PackSizeDisagrees' | 'BatchPackDisagrees' | 'UnitNotSet' | 'Duplicate';

export interface HealthFinding {
  productId: string;
  productName: string;
  problem: HealthProblem;
  problemLabel: string;
  current: string;
  proposed: string;
  explanation: string;
  quantityBefore: number;
  quantityAfter: number;
  /** The one to read first — a repair that moves a count is a different
   * decision from one that only relabels. */
  changesStock: boolean;
  /** False for duplicates: which of two records to keep is a judgement about
   * the clinic's own catalogue. */
  canRepairAutomatically: boolean;
}

export interface RepairResult {
  repaired: number;
  remainingFindings: number;
}

// ── Purchase bill import ────────────────────────────────────────────────

export interface ImportProfile {
  id: string;
  name: string;
}

export type ImportSeverity = 'Info' | 'Warning' | 'Error';

export interface ImportIssue {
  severity: ImportSeverity;
  line: number;
  field: string;
  message: string;
}

export interface ImportLine {
  sourceLine: number;
  productName: string;
  packSize: string | null;
  batchNo: string;
  expiry: string;
  quantity: number;
  freeQuantity: number;
  rate: number;
  mrp: number;
  status: string;
  unitsPerPack: number;
  /** Nobody stated the pack size, so `unitsReceived` is a guess — and a wrong
   * guess prices singles as whole packs. */
  unitsAssumed: boolean;
  unitsReceived: number;
}

export interface ImportPreview {
  fileName: string;
  profileName: string;
  billNo: string;
  billDate: string;
  supplierName: string | null;
  netAmount: number;
  alreadyImported: boolean;
  blockedReason: string | null;
  canImport: boolean;
  newMedicines: number;
  needsChecking: number;
  totalUnits: number;
  lines: ImportLine[];
  issues: ImportIssue[];
}

export interface ImportResult {
  entryNo: string;
  lines: number;
  productsCreated: number;
  unitsAdded: number;
}

// ── Staff logins (a clinic's own users) ─────────────────────────────────

export type UserRole = 'Admin' | 'Doctor' | 'Pharmacy' | 'Diagnosis' | 'Reception';

/** Note there is no password material here at all — not the hash, not the
 * salt. The API returns a DTO precisely so there cannot be. */
export interface ClinicUser {
  id: string;
  username: string;
  displayName: string;
  role: UserRole;
  isActive: boolean;
  mustChangePassword: boolean;
  lastLoginOn: string | null;
  /** So the list can mark your own row and the editor can explain why some
   * changes to it are refused. */
  isYou: boolean;
  /** Where their password-reset code goes. Null until somebody fills it in;
   * without it this person cannot reset their own password. */
  phone: string | null;
}

export interface TemporaryPasswordResponse {
  username: string;
  /** Empty when the caller supplied the password themselves — there is
   * nothing to hand back that they do not already know. */
  temporaryPassword: string;
}

// ── Platform support console ────────────────────────────────────────────
// Registration metadata only. Note what is absent: no patient, visit or bill
// type, and no endpoint that would return one — support staff have no
// business inside a clinic's records. See PlatformController.

export interface PlatformAdminAccount {
  userId: string;
  username: string;
  displayName: string;
  isActive: boolean;
  lastLoginOn: string | null;
}

export type LicenseStatus = 'Active' | 'Expiring' | 'Expired' | 'No expiry';

export interface PlatformClinic {
  tenantId: string;
  slug: string;
  clinicName: string;
  createdAt: string;
  isActive: boolean;
  licenseExpiresOn: string | null;
  daysRemaining: number;
  licenseStatus: LicenseStatus;
  admins: PlatformAdminAccount[];
  /** Whether this clinic is sent WhatsApp messages. Platform support switches it; the clinic cannot. */
  whatsAppEnabled: boolean;
}

/** The solution-wide WhatsApp settings, from the server's configuration. */
export interface PlatformMessaging {
  solutionWhatsAppEnabled: boolean;
  newClinicsWhatsApp: boolean;
  /** SivaCom, WhatsApp (direct), or a sentence saying nothing is sent. */
  transport: string;
}

/** A count and a date for one kind of record at one clinic — never the records. */
export interface UsageCount {
  total: number;
  /** Entered inside the selected window. */
  recent: number;
  lastAt: string | null;
}

export type UsageStatus = 'Active' | 'SigningInOnly' | 'Dormant' | 'NotStarted';

export interface PlatformClinicUsage {
  tenantId: string;
  slug: string;
  clinicName: string;
  createdAt: string;
  isActive: boolean;
  licenseExpiresOn: string | null;
  licenseStatus: LicenseStatus;
  users: number;
  lastSignIn: string | null;
  lastActivity: string | null;
  recordsTotal: number;
  recordsRecent: number;
  status: UsageStatus;
  patients: UsageCount;
  visits: UsageCount;
  appointments: UsageCount;
  pharmacyBills: UsageCount;
  diagnosticBills: UsageCount;
  labOrders: UsageCount;
  procedureBills: UsageCount;
  dentalCases: UsageCount;
  vaccinations: UsageCount;
  admissions: UsageCount;
}

export interface PlatformUsage {
  since: string;
  days: number;
  clinics: PlatformClinicUsage[];
}

// ── Enterprise Admin watch (EnterpriseController, EnterpriseHealthService) ───
// Counts and times about how each clinic uses the product. Never a record.

export type WatchWindowKey = '4h' | '24h' | '7d' | '30d';
/** Worst first, as the server sorts. */
export type ClinicHealth = 'AtRisk' | 'Slipping' | 'NotStarted' | 'Steady' | 'Thriving' | 'Off';
export type ClientDevice = 'Desktop' | 'Phone' | 'Tablet';
export type WatchIssueKind = 'Refused' | 'Failed';

export interface ClinicHealthRow {
  tenantId: string;
  clinicName: string;
  slug: string;
  registeredOn: string;
  isActive: boolean;
  licenseExpiresOn: string | null;
  licenseStatus: string;
  licenseDaysRemaining: number;
  health: ClinicHealth;
  /** One line saying why the clinic has this health. */
  why: string;
  usersSeen: number;
  users: number;
  records: number;
  /** Records in the window before this one, for the change. */
  recordsBefore: number;
  /** Records in 8 equal parts of the window. */
  trend: number[];
  refusals: number;
  failures: number;
  failedSignIns: number;
  lastSeen: string | null;
  onboardingDone: number;
  onboardingTotal: number;
}

export interface HealthBoard {
  window: WatchWindowKey;
  from: string;
  to: string;
  clinicsWorking: number;
  peopleSeen: number;
  needACall: number;
  licencesDueSoon: number;
  clinics: ClinicHealthRow[];
}

export interface UserWatch {
  userId: string;
  username: string;
  displayName: string;
  role: string;
  isActive: boolean;
  lastSeen: string | null;
  device: ClientDevice | null;
  signIns: number;
  failedSignIns: number;
  records: number;
  refusals: number;
  failures: number;
  /** Requests per slice of the window. */
  use: number[];
  /** Records entered per slice of the window. */
  made: number[];
}

export interface WatchSlice { from: string; records: number; requests: number }
export interface WatchIssueRow { area: string; kind: WatchIssueKind; count: number; who: string }
export interface WatchEvent { at: string; who: string; what: string; tone: 'ok' | 'warn' | 'crit' }
export interface OnboardingStep { name: string; done: boolean }

export interface ClinicWatch {
  clinic: ClinicHealthRow;
  whatsAppEnabled: boolean;
  window: WatchWindowKey;
  from: string;
  to: string;
  sliceMinutes: number;
  slices: WatchSlice[];
  byKind: { kind: string; count: number }[];
  onboarding: OnboardingStep[];
  users: UserWatch[];
  issues: WatchIssueRow[];
  events: WatchEvent[];
}

export interface ResetPasswordResponse {
  username: string;
  /** Shown once and never retrievable again — it is stored hashed the
   * instant it is issued. Losing it means issuing another. */
  temporaryPassword: string;
}

export type Gender = 'Male' | 'Female' | 'Other';

/** One row of a patient search: GET /api/patients/lookup. Any Patient is one too. */
export interface PatientLookup {
  id: string;
  patientNo: string;
  name: string;
  ageText: string;
  gender: Gender;
  phone: string;
}

export interface Patient {
  id: string;
  patientNo: string;
  name: string;
  phone: string;
  /** A second number for follow-ups and reminders; never searched. */
  alternatePhone: string | null;
  gender: Gender;
  /** Whole years. */
  age: number;
  /** Months over the whole years, 0-11; 0 when not given. */
  ageMonths: number;
  /** "4Y 6M", "4Y", or "6M" for a baby under a year - as printed. */
  ageText: string;
  dateOfBirth: string | null;
  bloodGroup: string | null;
  guardianName: string | null;
  address: string | null;
  allergies: string | null;
  display: string;
}

export type VisitStatus = 'Booked' | 'Waiting' | 'InConsultation' | 'Completed' | 'Cancelled';
export type PaymentMode = 'Cash' | 'Upi' | 'Card';

/** One of the day's OPD visits as the pharmacy counter's patient box lists it. */
export interface CounterVisit {
  visitId: string;
  tokenNo: number;
  /** The token as called and printed: the doctor's prefix and number, "DRVL-1". */
  tokenCode: string;
  scheduledOn: string;
  status: VisitStatus;
  patientId: string;
  patientNo: string;
  patientName: string;
  phone: string;
  ageText: string;
  gender: Gender;
  doctorName: string;
  /** Medicines the doctor wrote on this visit. */
  prescriptionItems: number;
  /** The medicine bill already raised against this visit, if any. */
  billedNo: string | null;
}

/** One entry of the clinic's speciality master. `code` is what features key off; the name may be renamed. */
export interface DoctorSpeciality {
  id: string;
  code: string;
  name: string;
  /** Built in: its code is fixed. A clinic's own ones have a "custom-" code. */
  isSystem: boolean;
  active: boolean;
  sortOrder: number;
}

export interface Doctor {
  id: string;
  name: string;
  /** The first of the doctor's specialities, in the master's order. */
  specialityId: string | null;
  /** Every speciality the doctor has, from the master (one or more). Filled on the doctor list. */
  specialityIds: string[];
  /** The specialities' names as they print, built by the server: "General Physician, Gynecology & Obstetrics". */
  speciality: string | null;
  registrationNo: string | null;
  consultationFee: number;
  isActive: boolean;
  /** Degrees as they print beside the name on a receipt. */
  qualification: string | null;
  /** Days one consultation fee covers with this doctor. 0 charges every visit. */
  opdValidDays: number;
  /** What this doctor's tokens start with, "DRVL" for DRVL-1. Made from the name when not set. */
  tokenPrefix: string | null;
  /** Name with degrees, as the server composes it. */
  nameWithQualification: string;
}

export interface ClinicProfile {
  name: string;
  addressLine: string;
  addressLine2: string;
  phone: string;
  gstRegistered: boolean;
  gstin: string;
  footerText: string;
  labSignatoryName: string;
  labSignatoryQualification: string;
  labSignatoryDesignation: string;
  morningFrom: string;
  morningTo: string;
  eveningFrom: string;
  eveningTo: string;
}

export interface PharmacyProfile {
  name: string;
  addressLine: string;
  addressLine2: string;
  phone: string;
  gstRegistered: boolean;
  gstin: string;
  drugLicenceNo: string;
  pharmacistName: string;
  footerText: string;
}

export interface DocumentTheme {
  footer: string;
  /** Whether the clinic's own identity prints at the top of every document.
   *  Off for a clinic feeding pre-printed letterhead paper through the
   *  printer; the space stays reserved either way. */
  printLetterhead: boolean;
  labReportFormat: LabReportFormat;
  logoBase64: string | null;
  logoContentType: string | null;
  printFontFamily: string | null;
  printFontSizeDelta: number;
  titleFontFamily: string | null;
  titleFontSizeDelta: number;

  // Absolute point sizes, one per role that repeats across the documents.
  // The deltas above still apply on top, so the pills move all of these
  // together and these set where "normal" sits.
  letterheadNameSize: number;
  contactLineSize: number;
  documentKindSize: number;
  bodyTextSize: number;
  tableRowSize: number;
  tableHeaderSize: number;
  totalsSize: number;
  footerSize: number;
}

export interface GeneralSettings {
  queueLayout: 'Tiles' | 'Rows';
  theme: 'Light' | 'Dark';
  diagnosticsEnabled: boolean;
  opdEnabled: boolean;
  pharmacyEnabled: boolean;
  appointmentsEnabled: boolean;
  pediatricsEnabled: boolean;
  /** Gynecology and antenatal care - every login; the confidential details for Doctor and Admin only. */
  gynecologyEnabled: boolean;
  dentistEnabled: boolean;
  pathologyLabEnabled: boolean;
  inpatientEnabled: boolean;
  ipBedDayRule: BedDayRule;
  ipGraceHours: number;
  ipAllowDischargeWithDues: boolean;
  /** The counters may put an admitted patient's bill on their IP bill. */
  ipLinkedBilling: boolean;
  /** The clinic's own WhatsApp choices; they work only while platform support has WhatsApp on for the clinic. */
  whatsAppBills: boolean;
  whatsAppPrescriptions: boolean;
  whatsAppReminders: boolean;
  /** The WhatsApp welcome goes out by itself when an appointment is booked. */
  whatsAppWelcome: boolean;
  /** Whether this clinic shows the festive theme support schedules. On by default. */
  festiveDecorations: boolean;
  /** Most concession each bill type may carry without an Admin, as % of the bill. 0 = Admin only. */
  concessionMaxOpdPercent: number;
  concessionMaxPharmacyPercent: number;
  concessionMaxDiagnosticsPercent: number;
  concessionMaxLabPercent: number;
  concessionMaxProceduresPercent: number;
  concessionMaxDentalPercent: number;
  concessionMaxInpatientPercent: number;
  /** The concession each bill type starts with, as % of the bill, already filled in with a reason.
   *  0 = nothing filled in. Never more than that bill type's limit. */
  concessionDefaultOpdPercent: number;
  concessionDefaultPharmacyPercent: number;
  concessionDefaultDiagnosticsPercent: number;
  concessionDefaultLabPercent: number;
  concessionDefaultProceduresPercent: number;
  concessionDefaultDentalPercent: number;
  concessionDefaultInpatientPercent: number;
}

export type ConcessionBill = 'Opd' | 'Pharmacy' | 'Diagnostics' | 'Lab' | 'Procedures' | 'Dental' | 'Inpatient';

/** GET /api/whatsapp/status - which WhatsApp buttons to show. Each flag already includes `available`. */
export interface WhatsAppStatus {
  available: boolean;
  reason: string | null;
  bills: boolean;
  prescriptions: boolean;
  reminders: boolean;
  /** No SivaCom and no WhatsApp settings on the server: messages only go to its log. */
  logOnly: boolean;
  /** The welcome goes out by itself on booking. Without it the desk sends it with a click. */
  welcome: boolean;
}

export type ClinicDocumentKind =
  | 'Prescription' | 'OpdReceipt' | 'PharmacyBill' | 'DiagnosticBill'
  | 'ProcedureBill' | 'DentalReceipt' | 'IpBill' | 'IpReceipt';

export interface WhatsAppSendResult {
  sent: boolean;
  message: string;
}

export type DrugSchedule = 'None' | 'H' | 'H1' | 'X';

/** Exactly Core's DispensingUnit. A children's clinic sells more than
 * tablets — syrup by the bottle, moisturiser and medicated soap over the
 * counter — which is why the list runs past the obvious four. */
export type DispensingUnit =
  | 'Tablet' | 'Capsule' | 'Bottle' | 'Sachet' | 'Tube' | 'Vial'
  | 'Piece' | 'Syrup' | 'Moisturizer' | 'Soap' | 'Others';

export interface Batch {
  id: string;
  productId: string;
  batchNo: string;
  expiryDate: string;
  mrp: number;
  purchaseRate: number;
  unitsPerPack: number;
  qtyOnHand: number;
  receivedOn: string;
  isProvisional: boolean;
  isDeleted: boolean;
}

export interface Product {
  id: string;
  name: string;
  genericName: string | null;
  manufacturer: string | null;
  composition: string | null;
  storage: string | null;
  /** "5 mg", "100 ml". Its own field so five strengths of one drug can be
   * told apart at a counter, and sorted 5 before 10 rather than "10" first
   * because "1" sorts before "5". */
  strength: string | null;
  /** The leading number in `strength` — what the server actually sorts by. */
  strengthValue: number | null;
  packSize: string | null;
  unitsPerPack: number;
  allowLooseSale: boolean;
  dispensingUnit: DispensingUnit;
  gstRate: number;
  hsnCode: string;
  schedule: DrugSchedule;
  rackLocation: string | null;
  reorderLevel: number;
  isActive: boolean;
  stockOnHand: number;
  /** Included by the products endpoint — the counter reads the batch that
   * would actually be dispensed (nearest expiry) to show a unit price. */
  batches: Batch[];
}

/**
 * A medicine named by the duplicate check — either one a save was stopped
 * over, or one of a group already in the catalogue that resemble each other.
 */
export interface SimilarMedicine {
  id: string;
  name: string;
  manufacturer: string | null;
  strength: string | null;
  packSize: string | null;
  stockOnHand: number;
}

/** What a merge moved. */
export interface MergeResult {
  fromName: string;
  intoName: string;
  batches: number;
  units: number;
  stockEntryLines: number;
  soldLines: number;
  adjustments: number;
  vendorCodes: number;
}

/**
 * The batches this medicine can actually be dispensed from, nearest expiry
 * first — the same set, in the same order, that the server allocates from
 * (PharmacyService.AllocateAsync).
 *
 * Expired stock is excluded here as it is there. Quoting the price of a
 * batch that will never leave the shelf is worse than quoting nothing, and
 * it is the first row of this list that the counter charges.
 */
export function sellableBatches(product: Product): Batch[] {
  const today = new Date();
  today.setHours(0, 0, 0, 0);

  return (product.batches ?? [])
    .filter((b) => !b.isDeleted && b.qtyOnHand > 0 && new Date(b.expiryDate) >= today)
    .sort((a, b) => a.expiryDate.localeCompare(b.expiryDate));
}

/** What one unit costs from the batch that would actually be dispensed —
 * the desktop's SaleViewModel.UnitPriceOf. */
export function nextBatchMrp(product: Product): number {
  return sellableBatches(product)[0]?.mrp ?? 0;
}

/**
 * What one unit of a batch costs.
 *
 * Against the *batch's* pack size, not the product's: that field is
 * snapshotted at receiving precisely because a manufacturer changes pack
 * size between consignments, and old stock has to price against the pack it
 * came in.
 */
export function batchUnitPrice(batch: Batch): number {
  const perPack = Math.max(1, batch.unitsPerPack);
  return perPack <= 1 ? batch.mrp : Math.round((batch.mrp / perPack) * 100) / 100;
}

/** What the next unit sold will cost. Zero when there is nothing to sell. */
export function counterUnitPrice(product: Product): number {
  const next = sellableBatches(product)[0];
  return next ? batchUnitPrice(next) : 0;
}

/**
 * The distinct unit prices sitting in sellable stock, cheapest first.
 *
 * More than one is the ordinary consequence of a price rise between
 * consignments: the MRP is printed on the pack, so what the customer pays
 * depends on which batch is handed over, and the counter has to be able to
 * see that before it quotes.
 */
export function sellablePrices(product: Product): number[] {
  const prices = sellableBatches(product).map(batchUnitPrice);
  return [...new Set(prices)].sort((a, b) => a - b);
}

/** The price this medicine was last received at — what Quick stock
 * pre-fills, because it is nearly always right. */
export function lastReceivedMrp(product: Product): number | null {
  const latest = (product.batches ?? [])
    .filter((b) => !b.isDeleted)
    .sort((a, b) => b.receivedOn.localeCompare(a.receivedOn))[0];
  return latest?.mrp ?? null;
}

export interface Sale {
  id: string;
  /** Null for a walk-in sale with no patient record - such a bill cannot go on WhatsApp. */
  patientId?: string | null;
  /** Set when the bill went on an admitted patient's IP bill instead of being paid here. */
  admissionId?: string | null;
  billNo: string;
  billDate: string;
  customerName: string;
  doctorName: string | null;
  paymentMode: PaymentMode;
  isTaxInvoice: boolean;
  grossAmount: number;
  discountAmount: number;
  concessionReason?: string | null;
  concessionBy?: string | null;
  taxableAmount: number;
  cgstAmount: number;
  sgstAmount: number;
  roundOff: number;
  netAmount: number;
}

/** Exactly Core's RxForm: what a prescribed medicine is, as picked on the
 * consultation screen. A Vaccine line prints without frequency, days or qty. */
export type RxForm =
  | 'Tablet' | 'Capsule' | 'Syrup' | 'Drops' | 'Ointment'
  | 'Sachet' | 'Injection' | 'Vaccine' | 'Inhaler' | 'Other';

export interface PrescriptionItem {
  id: string;
  productId: string | null;
  medicineName: string;
  dosage: string | null;
  frequency: string | null;
  days: number;
  quantity: number;
  instructions: string | null;
  /** Null on lines written before the form was recorded. */
  form: RxForm | null;
}

/** GET /api/pharmacy/visit-bills - a medicine bill raised against one of the day's visits. */
export interface VisitPharmacyBill {
  visitId: string;
  saleId: string;
  billNo: string;
  netAmount: number;
}

export interface VisitDiagnosticRequest {
  id: string;
  testId: string | null;
  testName: string;
}

export interface Visit {
  id: string;
  visitNo: string;
  tokenNo: number;
  /** The token as called and printed: the doctor's prefix and number, "DRVL-1". */
  tokenCode: string;
  scheduledOn: string;
  status: VisitStatus;
  patientId: string;
  patient: Patient;
  doctorId: string;
  doctor: Doctor;
  complaint: string | null;
  diagnosis: string | null;
  notes: string | null;
  weightKg: number | null;
  bloodPressure: string | null;
  temperatureF: number | null;
  heightCm: number | null;
  heartRateBpm: number | null;
  spo2Percent: number | null;
  fee: number;
  feeConcession: number;
  feeConcessionReason?: string | null;
  feeConcessionBy?: string | null;
  /** What was actually paid: fee less concession. */
  feeNet: number;
  /** The doctor's case notes; printed on the prescription. */
  caseNotes?: string | null;
  feePaid: boolean;
  feeReceiptNo: string | null;
  feePaymentMode: PaymentMode | null;
  feeTransactionNo: string | null;
  /** The last day this payment covers a return to the same doctor, if the doctor runs a window. */
  freeFollowUpUntil: string | null;
  /** The paid visit this one rides on, when it is a free review inside that window. */
  feeWaivedAgainstVisitId: string | null;
  /** A return inside the paying visit's window — free, and not the same as unpaid. */
  isReview: boolean;
  /** The package bill whose consultation this visit is: free, paid for on that bill. */
  packageBillId: string | null;
  /** The same for a pathology lab package, paid for on that lab order. */
  packageLabOrderId?: string | null;
  isPackageConsultation: boolean;
  /** Paid, or free because it is a review or a package's consultation. `feePaid` alone only means "still owes". */
  feeSettled: boolean;
  /** Whether there is still money to take. False on a review or a package's consultation. */
  canCollectFee: boolean;
  visitKind: 'New' | 'Review' | 'Package';
  feeBadge: string;
  followUpOn: string | null;
  prescription: PrescriptionItem[];
  diagnosticRequests: VisitDiagnosticRequest[];
}

/** What GET /api/visits/fee-cover answers: the earlier paid visit that still covers a patient. */
export interface FeeCover {
  visitId: string;
  fee: number;
  receiptNo: string | null;
  paidOn: string | null;
  freeUntil: string | null;
}

/** What GET /api/visits/fee-cover answers when a health package's consultation is still unused. */
export interface PackageCover {
  billId: string;
  billNo: string;
  packageName: string;
  billDate: string;
  validUntil: string | null;
  /** Bought at the pathology lab: billNo is the lab order's number. */
  fromLabOrder?: boolean;
}

/** Which sitting the OPD screen is showing. Mirrors the desktop's
 * ClinicSession — Full day hides nobody, which matters because an
 * afternoon walk-in belongs to neither sitting. */
export type ClinicSession = 'FullDay' | 'Morning' | 'Evening';

// ── Appointments ─────────────────────────────────────────────────────────
// Exactly Core's enums. Checked against Enums.cs rather than guessed — two
// invented values in the last pass compiled fine and failed only at runtime.

export type AppointmentStatus =
  | 'Scheduled' | 'CheckedIn' | 'Cancelled' | 'Rescheduled' | 'NoShow';

/** Which module an appointment was booked against — decides what checking
 * in actually creates. Only General has somewhere to route to today. */
export type AppointmentModuleContext =
  | 'General' | 'Pediatrics' | 'Dentist' | 'PathologyLab';

export type ReminderSourceKind =
  | 'FollowUp' | 'Appointment' | 'VaccineDue' | 'DentalSitting';

/** Which reminders the Reminders screen shows. FollowUp is the follow-up
 * date the doctor set on the prescription; Vaccination is doses due by the
 * child's age and the schedule. */
export type ReminderFilter = 'All' | 'FollowUp' | 'Vaccination' | 'Appointment';

export interface Appointment {
  id: string;
  appointmentNo: string;
  patientId: string;
  patientName: string;
  patientPhone: string;
  doctorId: string;
  doctorName: string;
  scheduledOn: string;
  durationMinutes: number;
  moduleContext: AppointmentModuleContext;
  status: AppointmentStatus;
  reason: string | null;
  notes: string | null;
  rescheduledFromId: string | null;
  linkedRecordId: string | null;
  /** When the WhatsApp welcome went out, if it has. */
  welcomeSentAt: string | null;
  isPending: boolean;
}

/** POST /api/appointments: the booking, and the automatic WhatsApp welcome (null when the clinic does not send it by itself). */
export interface BookAppointmentResult {
  appointment: Appointment;
  welcome: WhatsAppSendResult | null;
}

/** One row on the shared reminder call list. A reminded row stays on the
 * list carrying isReminded rather than vanishing — the desk needs to see
 * what has been done, not only what is left. */
export interface ReminderItem {
  sourceKind: ReminderSourceKind;
  sourceId: string;
  patientId: string;
  patientName: string;
  patientPhone: string | null;
  /** The patient's second number, when they gave one. */
  patientAlternatePhone: string | null;
  dueOn: string;
  description: string;
  isReminded: boolean;
  statusLabel: string;
  doctorName: string | null;
  vaccineName: string | null;
  remindedVia: 'OnScreen' | 'Whatsapp' | 'Email' | null;
  remindedOn: string | null;
  /** One row per patient: when several things are due (three vaccines, a
   * follow-up and a vaccine) these are the reminders the row combines,
   * earliest first. Empty for a row with only one. */
  parts: ReminderItem[];
  /** The patient's last visit they came to, or null if never seen. */
  lastVisitOn: string | null;
  /** Today's age: "6 weeks", "1Y 6M", "32Y". */
  patientAge: string | null;
  /** The last time the patient was reminded of anything, and how; null if never. */
  lastRemindedOn: string | null;
  lastRemindedVia: 'OnScreen' | 'Whatsapp' | 'Email' | null;
}

/** GET /api/appointments/reminders/summary — the Reminders screen's header.
 * Counts are patients reminded (once a patient a day, however many things one
 * message covered). */
export interface ReminderSummary {
  today: number;
  todayWhatsApp: number;
  thisWeek: number;
  thisWeekWhatsApp: number;
  weekStartsOn: string;
  lastSevenDays: { date: string; count: number; whatsApp: number }[];
  lastSent: {
    on: string;
    patientName: string;
    kind: ReminderSourceKind;
    channel: 'OnScreen' | 'Whatsapp' | 'Email';
    by: string | null;
  } | null;
}

/** GET /api/appointments/reminders/whatsapp — can the WhatsApp button send for this clinic? */
export interface WhatsAppReminderStatus {
  available: boolean;
  reason: string | null;
  template: string;
  /** No SivaCom and no WhatsApp settings on the server: messages only go to its log. */
  logOnly: boolean;
}

export interface ReminderSendResult {
  sourceKind: ReminderSourceKind;
  sourceId: string;
  patientName: string;
  outcome: 'sent' | 'alreadySent' | 'noPhone' | 'failed' | 'notFound';
  message: string | null;
}

export interface ReminderSendSummary {
  sent: number;
  skipped: number;
  failed: number;
  results: ReminderSendResult[];
}

export interface CheckInResult {
  visitId: string;
  tokenNo: number;
  /** The token as called and printed: the doctor's prefix and number, "DRVL-1". */
  tokenCode: string;
  patientName: string;
  /** True when the patient was still inside their doctor's OPD validity window, so no fee is due. */
  isReview: boolean;
  /** Set when the visit is a health package's consultation, so no fee is due. */
  packageName: string | null;
  /** A dental patient back for a sitting on a case already open: paid on the case, no fee. */
  dentalSitting?: boolean;
}

// ── Diagnostics ──────────────────────────────────────────────────────────

/** Exactly Core's DiagnosticBillStatus — the lab workflow, in order. */
export type DiagnosticBillStatus =
  | 'Ordered' | 'SampleCollected' | 'ResultReceived' | 'Completed';

export interface DiagnosticTest {
  id: string;
  name: string;
  category: string;
  price: number;
  active: boolean;
  /** The Pathology Lab report this test runs as; null = the lab report of the same name, if any. */
  labReportId?: string | null;
}

/** GET /api/diagnostics/bills/{id}/lab - a Diagnostics bill's tests at the Pathology Lab. */
export interface DiagnosticBillLab {
  orderId: string;
  orderNo: string;
  status: LabOrderStatus;
  tests: string[];
  notReported: string[];
}

export interface DiagnosticBillItem {
  id: string;
  /** Null once the test it was added from has been deleted from the master,
   * and for a test requested as free text — the line still bills on its own
   * name and price either way. */
  testId: string | null;
  testName: string;
  price: number;
  quantity: number;
  amount: number;
  /** One of the package's tests: charged in the package price, so its amount is 0. */
  inPackage: boolean;
}

/** A health package: tests and, optionally, a doctor's consultation for one price. */
export interface HealthPackage {
  id: string;
  name: string;
  price: number;
  includesConsultation: boolean;
  /** The doctor the consultation is with; null for any doctor. */
  consultationDoctorId: string | null;
  /** Days after billing the consultation can be used; 0 for no limit. */
  validDays: number;
  description: string | null;
  active: boolean;
  tests: { id: string; testId: string; testName: string }[];
}

/** GET /api/diagnostics/bills/{id}/package-consultation */
export interface PackageConsultationStatus {
  included: boolean;
  usedOnVisit: string | null;
  usedOn: string | null;
  validUntil: string | null;
  doctorName: string | null;
}

export interface DiagnosticBill {
  id: string;
  admissionId?: string | null;
  billNo: string;
  billDate: string;
  patientId: string;
  patientName: string;
  patientNo: string;
  totalAmount: number;
  discount: number;
  concessionReason?: string | null;
  concessionBy?: string | null;
  finalAmount: number;
  paymentMode: PaymentMode;
  transactionNo: string | null;
  status: DiagnosticBillStatus;
  remarks: string | null;
  visitId: string | null;
  referredBy: string | null;
  packageId: string | null;
  packageName: string | null;
  packagePrice: number;
  packageIncludesConsultation: boolean;
  packageDoctorId: string | null;
  packageValidUntil: string | null;
  items: DiagnosticBillItem[];
}

// ── Pediatrics ───────────────────────────────────────────────────────────

export type ProcedureDepartment = 'Pediatrics' | 'Dentist' | 'General';

/** Deliberately simpler than DiagnosticBillStatus — a procedure bill has no
 * lab workflow to move through. */

export type ImmunizationStatus = 'Given' | 'Overdue' | 'DueSoon' | 'Upcoming';

export interface Procedure {
  id: string;
  name: string;
  category: string;
  department: ProcedureDepartment;
  price: number;
  active: boolean;
}

export interface VaccineMaster {
  id: string;
  name: string;
  doseNumber: number;
  /** Age at which due, in days from birth — "6 weeks" is 42, so every
   * schedule comparison is one integer subtraction. */
  recommendedAgeDays: number;
  category: string;
  sequenceOrder: number;
  active: boolean;
}

export interface VaccinationRecord {
  id: string;
  patientId: string;
  patientName: string;
  vaccineId: string | null;
  vaccineName: string;
  doseNumber: number;
  givenOn: string;
  batchNo: string | null;
  siteOfInjection: string | null;
  administeredBy: string | null;
  productId: string | null;
  productName: string | null;
  manufacturer: string | null;
  batchId: string | null;
  nextDueOn: string | null;
}

export interface ImmunizationCardRow {
  vaccineId: string;
  vaccineName: string;
  doseNumber: number;
  recommendedAgeDays: number;
  /** Null when the patient has no date of birth on file — in which case
   * every not-yet-given row reads Upcoming. */
  recommendedOn: string | null;
  status: ImmunizationStatus;
  given: VaccinationRecord | null;
}

export interface GrowthMeasurement {
  id: string;
  patientId: string;
  measuredOn: string;
  ageDays: number;
  weightKg: number | null;
  heightCm: number | null;
  headCircumferenceCm: number | null;
  /** Computed and stored server-side on save, not recomputed here — weight
   * and height are not always both present on the same visit, so a BMI that
   * exists is a BMI that was genuinely measurable. */
  bmiValue: number | null;
}

export interface ProcedureBillResult {
  id: string;
  billNo: string;
  finalAmount: number;
  vaccinationsRecorded: number;
  /** Set when the bill saved but a dose did not record — the batch emptied
   * between picking the brand and saving. Not a failed bill, but the desk
   * must see it: the card is now missing a dose the bill charged for. */
  warning: string | null;
}

// ── Dentist ──────────────────────────────────────────────────────────────

export type DentalCaseStatus = 'Planned' | 'InProgress' | 'Completed' | 'Cancelled';

export interface DentalPackageMaster {
  id: string;
  name: string;
  description: string | null;
  packagePrice: number;
  active: boolean;
}

/** What a package includes. Loaded only when a package is opened for
 * editing — the list needs the price, not the contents. */
export interface DentalPackageItem {
  id: string;
  packageId: string;
  procedureId: string | null;
  procedureName: string;
  quantity: number;
}

export interface DentalReplacementMaster {
  id: string;
  name: string;
  category: string;
  unitCost: number;
  active: boolean;
}

export interface AnesthesiaTypeMaster {
  id: string;
  name: string;
  defaultCost: number;
  active: boolean;
}

export interface DentalSitting {
  id: string;
  dentalCaseId: string;
  sittingNumber: number;
  sittingDate: string;
  workDone: string | null;
  anesthesiaTypeId: string | null;
  anesthesiaTypeName: string | null;
  anesthesiaCost: number | null;
  nextSittingOn: string | null;
}

export interface DentalCaseReplacement {
  id: string;
  dentalCaseId: string;
  replacementId: string | null;
  name: string;
  unitCost: number;
  quantity: number;
  amount: number;
}

export interface DentalPayment {
  id: string;
  dentalCaseId: string;
  receiptNo: string;
  paidOn: string;
  amount: number;
  paymentMode: PaymentMode;
  transactionNo: string | null;
}

/** The unit money is tracked against — not a bill. Dentistry runs across
 * several visits and is paid in parts, so total, paid and balance are all
 * derived from the case's own sittings, replacements and payments. */
export interface DentalCase {
  id: string;
  patientId: string;
  patientName: string;
  procedureId: string | null;
  procedureName: string | null;
  packageId: string | null;
  packageName: string | null;
  toothNumber: string | null;
  doctorId: string;
  status: DentalCaseStatus;
  startedOn: string;
  completedOn: string | null;
  notes: string | null;
  /** Snapshotted at opening, so a later master price change never moves the
   * ground under an in-progress case. */
  baseCost: number;
  /** The procedures under the case, when it is not a package. Empty on a case opened before
   * a case could hold several - it then stands for its one procedure (procedureName). */
  procedures: DentalCaseProcedure[];
  sittings: DentalSitting[];
  replacements: DentalCaseReplacement[];
  payments: DentalPayment[];
  /** The case before any concession. */
  grossCost: number;
  concession: number;
  concessionReason?: string | null;
  concessionBy?: string | null;
  totalCost: number;
  amountPaid: number;
  balance: number;
  /** Why the case was cancelled, while it stays cancelled. */
  cancelReason?: string | null;
  cancelledOn?: string | null;
}

/** One procedure inside a dental case, at the price agreed for it. */
export interface DentalCaseProcedure {
  id: string;
  dentalCaseId: string;
  sequence: number;
  procedureId: string | null;
  procedureName: string;
  /** FDI teeth, "36, 37". */
  teeth: string | null;
  price: number;
}

export type DentalToothCondition =
  | 'Decayed' | 'Missing' | 'Filled' | 'RootCanalTreated' | 'Crowned'
  | 'Implant' | 'Fractured' | 'ToBeExtracted' | 'Watch';

/** One tooth on the chart that is not simply healthy. */
export interface DentalToothRecord {
  id: string;
  patientId: string;
  /** FDI, "36"; "55" for a milk tooth. */
  tooth: string;
  condition: DentalToothCondition;
  note: string | null;
  recordedOn: string;
}

/** The medical alert shown above every dental screen for the patient. */
export interface MedicalHistory {
  conditions: string[];
  notes: string | null;
  /** From the patient's own record. */
  allergies: string | null;
  updatedOn: string | null;
  updatedBy: string | null;
}

export type DentalPlanStatus = 'Proposed' | 'Accepted' | 'Declined';

export interface DentalTreatmentPlanItem {
  id: string;
  planId: string;
  sequence: number;
  procedureId: string | null;
  procedureName: string;
  teeth: string | null;
  price: number;
  notes: string | null;
  /** The case this line was started as. */
  caseId: string | null;
}

/** A treatment plan: the estimate, line by line, that becomes cases once the patient agrees. */
export interface DentalTreatmentPlan {
  id: string;
  patientId: string;
  patientName: string;
  doctorId: string;
  title: string;
  createdOn: string;
  status: DentalPlanStatus;
  notes: string | null;
  items: DentalTreatmentPlanItem[];
}

export type DentalLabStatus = 'Sent' | 'Received' | 'Fitted' | 'Cancelled';

/** A crown, bridge or denture sent to an outside dental lab. */
export interface DentalLabWork {
  id: string;
  patientId: string;
  patientName: string;
  caseId: string | null;
  labName: string;
  workType: string;
  teeth: string | null;
  shade: string | null;
  material: string | null;
  sentOn: string;
  dueOn: string | null;
  receivedOn: string | null;
  fittedOn: string | null;
  status: DentalLabStatus;
  labCost: number;
  notes: string | null;
}

export type DentalXrayType = 'Iopa' | 'Bitewing' | 'Opg' | 'Occlusal' | 'Cbct' | 'Photo';

/** An X-ray taken in the clinic, with its picture and what was seen. */
export interface DentalXray {
  id: string;
  patientId: string;
  patientName: string;
  caseId: string | null;
  type: DentalXrayType;
  teeth: string | null;
  takenOn: string;
  findings: string | null;
  /** Added to the case as a line when more than 0. */
  charge: number;
  chargeLineId: string | null;
  imageContentType: string | null;
  imageFileName: string | null;
  hasImage: boolean;
}

// ── Pathology Lab ────────────────────────────────────────────────────────

export type LabResultType = 'Numeric' | 'Text' | 'Selection';

/** Richer than a billing status: a result has to be entered and verified
 * before it can print, which is a real pathology-lab norm. */
export type LabOrderStatus =
  | 'Ordered' | 'SampleCollected' | 'ResultEntered' | 'Verified' | 'Completed';

export type LabResultFlag = 'Normal' | 'Low' | 'High' | 'Abnormal';

/**
 * Which layout the lab report prints in. Shown as "Format A" and "Format B"
 * until the clinic-facing names are settled — the stored value is the letter,
 * so renaming them is a label change and not a migration.
 */
export type LabReportFormat = 'A' | 'B' | 'C';

export interface LabAnalyte {
  id: string;
  name: string;
  category: string;
  units: string;
  /** How it is measured, printed under the name by formats that show it. */
  method: string | null;
  resultType: LabResultType;
  decimalPlaces: number;
  sequenceOrder: number;
  active: boolean;
}

/**
 * One reference range for an analyte. Every bound is optional because real
 * ranges are ragged — some apply to one sex, some only above an age, and
 * some are not numeric at all, where `textRange` ("Non-reactive") takes over
 * the printed range column.
 */
export interface LabAnalyteReferenceRange {
  id: string;
  analyteId: string;
  /** Null applies to everyone. */
  gender: Gender | null;
  minAgeYears: number | null;
  maxAgeYears: number | null;
  lowValue: number | null;
  highValue: number | null;
  textRange: string | null;
  /** What a human reads on the report — "Adult male", "Child 1–5y". */
  label: string;
}

/**
 * A standard phrase a lab reports a descriptive result in - "NORMOCYTIC
 * NORMOCHROMIC RBCS.", "ADEQUATE." - kept so it is not typed again, and so the
 * same finding reaches two reports in the same words.
 */
export interface LabResultPhrase {
  id: string;
  analyteId: string;
  text: string;
  /** The analyte whose value marks this phrase as the likely one, if any. */
  guideAnalyteId: string | null;
  guideAnalyteName: string | null;
  guideLow: number | null;
  guideHigh: number | null;
  sequenceOrder: number;
  active: boolean;
  /**
   * True when this order's own results put the guide analyte inside this
   * phrase's band. A suggestion and never a rule - the technician is looking
   * down a microscope, and the slide wins over the arithmetic.
   */
  suggested: boolean;
}

export interface LabReport {
  id: string;
  name: string;
  category: string;
  /**
   * The laboratory department the test is reported from, printed as the
   * "DEPARTMENT OF ..." heading by formats that show it. Null falls back to
   * the department the category implies.
   */
  department: string | null;
  price: number;
  sequenceOrder: number;
  active: boolean;
}

export interface LabPackageMaster {
  id: string;
  name: string;
  packagePrice: number;
  active: boolean;
  /** One doctor consultation comes with the package, used later at the OPD desk for no fee. */
  includesConsultation: boolean;
  /** The doctor the consultation is with; null for any doctor. */
  consultationDoctorId: string | null;
  /** Days after the order the consultation can be used; 0 for no limit. */
  validDays: number;
}

/** A lab order's package consultation: used on which visit, or still open and until when. */
export interface LabPackageConsultationStatus {
  included: boolean;
  usedOnVisit: string | null;
  usedOn: string | null;
  validUntil: string | null;
  doctorName: string | null;
}

export interface LabResult {
  id: string;
  orderReportId: string;
  analyteId: string | null;
  analyteName: string;
  units: string;
  resultValue: string;
  /** Matched server-side against this patient's gender and age — never
   * chosen by the client. */
  referenceRangeDisplay: string;
  flag: LabResultFlag;
  enteredOn: string | null;
  enteredBy: string | null;
  verifiedOn: string | null;
  verifiedBy: string | null;
}

/**
 * One analyte on one ordered panel, as the result-entry screen needs it.
 * The reference range is matched to the patient and arrives whether or not
 * a result has been saved, so the technician can check a value as it is
 * typed instead of after.
 */
export interface LabResultRow {
  orderReportId: string;
  reportName: string;
  cancelled: boolean;
  analyteId: string;
  analyteName: string;
  units: string;
  resultType: LabResultType;
  value: string;
  referenceRange: string;
  flag: LabResultFlag | null;
  /** This analyte has standard phrases to offer instead of typing. */
  hasPhrases: boolean;
}

/** A ready summary for a whole test, picked at the end of its results. */
export interface LabReportSummary {
  id: string;
  reportId: string;
  text: string;
  sequenceOrder: number;
  active: boolean;
}

export interface LabOrderReport {
  id: string;
  orderId: string;
  reportId: string | null;
  reportName: string;
  price: number;
  amount: number;
  /** The test's summary: shown with its results, printed as "Summary" after them. */
  notes: string | null;
  /** Set when the lab could not report this test; its charge came off the order. */
  cancelledOn?: string | null;
  cancelledBy?: string | null;
  cancelReason?: string | null;
  results: LabResult[];
}

export interface LabOrder {
  id: string;
  admissionId?: string | null;
  orderNo: string;
  orderDate: string;
  patientId: string;
  patientName: string;
  patientNo: string;
  packageId: string | null;
  /** The package as it was sold on this order. */
  packageName?: string | null;
  packageIncludesConsultation?: boolean;
  visitId: string | null;
  referredBy: string | null;
  specimenId: string | null;
  collectedOn: string | null;
  receivedOn: string | null;
  totalAmount: number;
  discount: number;
  /** After the package discount: capped by Settings, with a reason. */
  concession: number;
  concessionReason?: string | null;
  concessionBy?: string | null;
  finalAmount: number;
  paymentMode: PaymentMode;
  transactionNo: string | null;
  status: LabOrderStatus;
  remarks: string | null;
  /** Ordered from the Dentist screen: billed on this dental case, not at the lab counter. */
  dentalCaseId?: string | null;
  /** Billed at the Diagnostics desk: paid on that bill, not at the lab counter. */
  diagnosticBillId?: string | null;
  diagnosticBillNo?: string | null;
  requestedByDoctorId?: string | null;
  /** When the doctor first looked at the verified results. */
  resultsSeenOn?: string | null;
  reports: LabOrderReport[];
}

// ── Dashboard ────────────────────────────────────────────────────────────

export interface DashboardTrendDay {
  day: string;
  opd: number;
  pharmacy: number;
  diagnostics: number;
  inpatient: number;
}

export interface DashboardLowStockRow {
  productId: string;
  name: string;
  stockOnHand: number;
  reorderLevel: number;
}

export interface DashboardActivityRow {
  when: string;
  billNo: string;
  patientName: string;
  department: string;
  amount: number;
}

/** One payload, not several: the KPI tile and the donut only reliably agree
 * when they come out of the same arithmetic over the same snapshot. */
export interface DashboardResponse {
  from: string;
  to: string;
  /** For the range, compared with the same length of time just before it. */
  patients: number;
  patientsDeltaPercent: number;
  inQueueNow: number;
  revenue: number;
  revenueDeltaPercent: number;
  opdRevenue: number;
  pharmacyRevenue: number;
  diagnosticsRevenue: number;
  inpatientRevenue: number;
  revenueTrendTotal: number;
  lowStockCount: number;
  diagnosticsEnabled: boolean;
  pediatricsEnabled: boolean;
  dentistEnabled: boolean;
  pathologyLabEnabled: boolean;
  inpatientEnabled: boolean;
  ipOccupied: number;
  ipBeds: number;
  ipAdmitted: number;
  ipDischarged: number;
  trend: DashboardTrendDay[];
  lowStock: DashboardLowStockRow[];
  /** The day the activity feed is for: the last day of the range. */
  activityDay: string;
  recentActivity: DashboardActivityRow[];
}

// ── Reports ──────────────────────────────────────────────────────────────

export type ReportKind =
  | 'None' | 'DayBook' | 'GstSummary' | 'OpdRegister' | 'ExpiringSoon'
  | 'LowStock' | 'StockRegister' | 'ScheduleH1' | 'Collections' | 'OpdByDoctor'
  | 'IpCensus' | 'IpRegister' | 'IpBills' | 'IpDues' | 'BedOccupancy' | 'Concessions'
  | 'DentalDues' | 'DentalSittingsDue' | 'DentalTakings' | 'DentalLabPending' | 'DentalLabTests' | 'Cancellations';

export type ReportAlign = 'Left' | 'Right' | 'Center';
export type ReportFormat =
  | 'Text' | 'Money' | 'Number' | 'Integer' | 'Date' | 'Time' | 'DateTime' | 'Percent' | 'Check';

/** How the desktop's grid styles a column: the row's name (semibold), supporting detail
 * (muted), a figure, or the amount asked for or paid (a semibold figure). */
export type ReportTone = 'Text' | 'Name' | 'Muted' | 'Number' | 'Amount';

export interface ReportColumn {
  header: string;
  align: ReportAlign;
  format: ReportFormat;
  width: number;
  tone: ReportTone;
}

export interface ReportRow {
  cells: (string | number | boolean | null)[];
  emphasise: boolean;
  /** Why the row is emphasised, in words — so the reason does not depend on
   * seeing a colour. */
  note: string | null;
  /** The record behind the row when there is one worth acting on — a bill to
   * reprint. Null for a row that is only a figure. */
  id: string | null;
}

export interface DiagnosticsReportBill {
  id: string;
  billNo: string;
  billDate: string;
  patientName: string;
  patientNo: string;
  tests: number;
  finalAmount: number;
  status: string;
}

export interface DiagnosticsReport {
  todayTotal: number;
  todaysBills: DiagnosticsReportBill[];
  revenue: { day: string; bills: number; amount: number }[];
  topTests: { test: string; times: number; amount: number }[];
}

export interface ReportTotal {
  label: string;
  value: string | number | null;
  format: ReportFormat;
}

/** One shape for the screen, the PDF and the workbook, so the three cannot
 * disagree about what the report says. */
export interface ReportTable {
  kind: ReportKind;
  title: string;
  dateLabel: string;
  columns: ReportColumn[];
  rows: ReportRow[];
  totals: ReportTotal[];
}

export interface DayBookSummary {
  totalCollected: number;
  cashTotal: number;
  upiTotal: number;
  taxableTotal: number;
  cgstTotal: number;
  sgstTotal: number;
  netTotal: number;
  consultationTotal: number;
  visitCount: number;
  /** Pharmacy bills put on IP bills - sold, but no money taken at the counter. */
  onIpBills: number;
  cardTotal: number;
}

/** The cards above the Collections report: every receipt in the range, from every module, by mode. */
export interface CollectionsSummary {
  receipts: number;
  total: number;
  cash: number;
  upi: number;
  card: number;
  /** An insurer's IP payment, which has no counter mode. */
  insurance: number;
}

/** A catalogue row for a picker — enough to choose and price a medicine,
 * without its batch history. The full `Product` carries every batch because
 * the counter prices from them; a name picker does not need that, and asking
 * for it meant downloading megabytes to fill a dropdown. */
export interface CatalogueEntry {
  id: string;
  name: string;
  genericName: string | null;
  manufacturer: string | null;
  packSize: string | null;
  unitsPerPack: number;
  allowLooseSale: boolean;
  dispensingUnit: DispensingUnit;
  gstRate: number;
  schedule: DrugSchedule;
  stockOnHand: number;
  nextBatchMrp: number | null;
  /** "5 mg", "100 ml". Its own field so five strengths of one drug can be
   * told apart, and sorted 5 before 10 rather than alphabetically. */
  strength: string | null;
  /** The leading number in `strength`, which the server sorts by. */
  strengthValue: number | null;
}

// ── In-patient ─────────────────────────────────────────────────────────────

export type BedStatus = 'Available' | 'Occupied' | 'Cleaning' | 'Blocked';
export type AdmissionStatus = 'Admitted' | 'Discharged' | 'Cancelled';
export type DischargeType = 'Normal' | 'Dama' | 'Lama' | 'Referred' | 'Death';
export type PayerType = 'Self' | 'Insurance';
export type BedDayRule = 'MidnightCount' | 'TwentyFourHours';
export type IpChargeCategory =
  | 'Room' | 'Nursing' | 'DoctorVisit' | 'Procedure' | 'Investigation' | 'Medicine' | 'Other';
export type IpPaymentKind = 'Advance' | 'Settlement' | 'Refund' | 'Insurance';
export type IpBillStatus = 'Final' | 'Cancelled';

export interface RoomType {
  id: string;
  name: string;
  dailyRent: number;
  nursingPerDay: number;
  gstPercent: number;
  active: boolean;
}

export interface Bed {
  id: string;
  bedNo: string;
  ward: string;
  roomTypeId: string;
  roomType: RoomType | null;
  status: BedStatus;
  note: string | null;
  active: boolean;
  sortOrder: number;
}

export interface IpService {
  id: string;
  name: string;
  category: IpChargeCategory;
  rate: number;
  active: boolean;
}

export interface BedBoardItem {
  bedId: string;
  bedNo: string;
  ward: string;
  roomType: string;
  dailyRent: number;
  status: BedStatus;
  note: string | null;
  admissionId: string | null;
  ipNo: string | null;
  patientName: string | null;
  patientAge: string | null;
  gender: string | null;
  admittedOn: string | null;
  hasFinalBill: boolean;
}

export interface AdmissionRow {
  id: string;
  patientId: string;
  ipNo: string;
  patientName: string;
  patientNo: string;
  age: string;
  gender: string;
  doctorName: string;
  bedNo: string;
  ward: string;
  admittedOn: string;
  dischargedOn: string | null;
  status: AdmissionStatus;
  payerType: PayerType;
  balance: number;
  hasFinalBill: boolean;
}

export interface BedStay {
  id: string;
  bedId: string;
  bedNo: string;
  roomTypeName: string;
  dailyRent: number;
  nursingPerDay: number;
  from: string;
  to: string | null;
}

export interface IpCharge {
  id: string;
  chargeDate: string;
  ipServiceId: string | null;
  category: IpChargeCategory;
  description: string;
  doctorId: string | null;
  quantity: number;
  rate: number;
  amount: number;
}

export interface IpPayment {
  id: string;
  receiptNo: string;
  paidOn: string;
  kind: IpPaymentKind;
  amount: number;
  mode: PaymentMode | null;
  reference: string | null;
  remarks: string | null;
}

export interface Admission {
  id: string;
  ipNo: string;
  patientId: string;
  patient: Patient;
  doctorId: string;
  doctor: Doctor;
  visitId: string | null;
  admittedOn: string;
  reason: string | null;
  attendantName: string | null;
  attendantRelation: string | null;
  attendantPhone: string | null;
  payerType: PayerType;
  insurerName: string | null;
  policyNo: string | null;
  isMlc: boolean;
  status: AdmissionStatus;
  dischargedOn: string | null;
  dischargeType: DischargeType | null;
  bedId: string;
  bed: Bed;
  stays: BedStay[];
  charges: IpCharge[];
  payments: IpPayment[];
}

export interface IpBillLineView {
  category: IpChargeCategory;
  chargeDate: string | null;
  description: string;
  quantity: number;
  rate: number;
  amount: number;
  gstPercent: number;
  chargeId: string | null;
  /** The counter a linked bill came from, and that bill. */
  source?: 'Pharmacy' | 'Diagnostics' | 'Lab' | 'Procedures' | null;
  sourceId?: string | null;
}

export interface IpMoney {
  gross: number;
  gst: number;
  discount: number;
  net: number;
  insuranceAdjustment: number;
  advances: number;
  settlements: number;
  insurance: number;
  refunds: number;
  paid: number;
  /** Positive: still owed. Negative: due back to the patient. */
  balance: number;
}

export interface IpBillView {
  isFinal: boolean;
  billId: string | null;
  billNo: string | null;
  upTo: string;
  bedDays: number;
  lines: IpBillLineView[];
  money: IpMoney;
  concessionReason?: string | null;
}

export interface IpBill {
  id: string;
  billNo: string;
  billedOn: string;
  billedUpTo: string;
  bedDays: number;
  gross: number;
  gst: number;
  discount: number;
  concessionBy?: string | null;
  discountReason: string | null;
  net: number;
  insuranceAdjustment: number;
  status: IpBillStatus;
  cancelledOn: string | null;
  cancelReason: string | null;
}

export interface IpNote {
  id: string;
  writtenOn: string;
  author: string;
  text: string;
  temperatureF: number | null;
  pulse: number | null;
  bloodPressure: string | null;
  spo2: number | null;
  respiratoryRate: number | null;
}

export interface DischargeSummary {
  finalDiagnosis: string | null;
  courseInHospital: string | null;
  treatment: string | null;
  conditionAtDischarge: string | null;
  medicines: string | null;
  advice: string | null;
  followUpOn: string | null;
  doctorName: string | null;
}

export interface AdmissionDetail {
  admission: Admission;
  bill: IpBillView;
  bills: IpBill[];
  notes: IpNote[];
  summary: DischargeSummary | null;
  canDiscount: boolean;
}

/** The patient's current admission, which a counter can charge a bill to. */
export interface ActiveAdmission {
  id: string;
  ipNo: string;
  bedNo: string;
  ward: string;
  hasFinalBill: boolean;
}

/** One stay, as the patient's history lists it. */
export interface PatientAdmission {
  id: string;
  ipNo: string;
  admittedOn: string;
  dischargedOn: string | null;
  status: AdmissionStatus;
  doctorName: string;
  bedNo: string;
  reason: string | null;
  net: number;
  balance: number;
}

// ── Gynecology (Doctor and Admin only) ───────────────────────────────────────────
// Every detail is optional. There is deliberately no foetal-sex field (PCPNDT).

export type PregnancyStatus = 'Ongoing' | 'Ended';
export type PregnancyOutcome = 'NormalDelivery' | 'Caesarean' | 'AssistedDelivery' | 'Miscarriage' | 'Other';

export interface GynecProfile {
  gravida: number | null;
  para: number | null;
  living: number | null;
  abortions: number | null;
  previousCaesareans: number | null;
  menarcheAge: number | null;
  cycleLengthDays: number | null;
  cycleRegular: boolean | null;
  rhNegative: boolean | null;
  contraception: string | null;
  pastHistory: string | null;
  notes: string | null;
}

export interface MilestoneView {
  key: string;
  label: string;
  fromWeek: number;
  toWeek: number;
  from: string | null;
  to: string | null;
  done: boolean;
  state: 'done' | 'due' | 'overdue' | 'upcoming';
}

export interface AntenatalVisitView {
  id: string;
  visitedOn: string;
  gestationalAge: string | null;
  weightKg: number | null;
  bloodPressure: string | null;
  fundalHeightCm: number | null;
  fetalHeartRate: number | null;
  presentation: string | null;
  oedema: boolean | null;
  urineAlbumin: string | null;
  urineSugar: string | null;
  hbGdl: number | null;
  notes: string | null;
  nextVisitOn: string | null;
}

export interface PregnancyView {
  id: string;
  status: PregnancyStatus;
  lmp: string | null;
  scanEdd: string | null;
  edd: string | null;
  gestationalWeeks: number | null;
  gestationalDays: number | null;
  trimester: number | null;
  riskNotes: string | null;
  riskFlags: string[];
  milestones: MilestoneView[];
  visits: AntenatalVisitView[];
  nextVisitOn: string | null;
  outcomeOn: string | null;
  outcome: PregnancyOutcome | null;
  babyGender: Gender | null;
  babyWeightKg: number | null;
  babyPatientId: string | null;
  babyPatientNo: string | null;
  outcomeNotes: string | null;
  createdAt: string;
}

export interface GynecChart {
  patientId: string;
  patientName: string;
  patientNo: string;
  ageText: string;
  gender: Gender;
  profile: GynecProfile | null;
  pregnancies: PregnancyView[];
  /** The viewer is not a doctor: the confidential details were left out by the server. */
  restricted: boolean;
}

// ── Clinical history (consultation screen; Doctor and Admin only) ─────────

export interface HistoryRxLine {
  productId: string | null;
  medicineName: string;
  dosage: string | null;
  frequency: string | null;
  days: number;
  quantity: number;
  instructions: string | null;
  form: RxForm | null;
}

export interface HistoryLabReport {
  orderNo: string;
  orderDate: string;
  reportName: string;
  results: { analyte: string; value: string; units: string; range: string; flag: 'Normal' | 'Low' | 'High' | 'Abnormal' }[];
  /** The lab's summary of the test, when it wrote one. */
  summary?: string | null;
}

export interface HistoryVisit {
  id: string;
  visitNo: string;
  scheduledOn: string;
  doctorName: string;
  status: VisitStatus;
  complaint: string | null;
  diagnosis: string | null;
  notes: string | null;
  weightKg: number | null;
  bloodPressure: string | null;
  temperatureF: number | null;
  heightCm: number | null;
  heartRateBpm: number | null;
  spo2Percent: number | null;
  followUpOn: string | null;
  prescription: HistoryRxLine[];
  testsRequested: string[];
  labReports: HistoryLabReport[];
}

/** GET /api/visits/{id}/history */
export interface ClinicalHistory {
  patientId: string;
  allergies: string | null;
  bloodGroup: string | null;
  pregnancy: { edd: string | null; weeks: number | null; days: number | null; riskFlags: string[]; riskNotes: string | null } | null;
  visits: HistoryVisit[];
  otherLabReports: HistoryLabReport[];
  /** Asked for, not verified by the lab yet: named, with no values. */
  labInProgress: { orderNo: string; orderDate: string; status: LabOrderStatus; tests: string[] }[];
}

// ── One call per screen ──────────────────────────────────────────────────
// A part is null when it was left out (its module is off, or not for this login) or could not
// be read; only the second is named in notLoaded.

/** GET /api/patients/{id}/record */
export interface PatientRecord {
  visits: Visit[] | null;
  sales: Sale[] | null;
  diagnosticBills: DiagnosticBill[] | null;
  vaccinations: VaccinationRecord[] | null;
  growth: GrowthMeasurement[] | null;
  stays: PatientAdmission[] | null;
  labResults: PatientLabOrder[] | null;
  notLoaded: string[];
}

/** GET /api/dentist/patients/{id}/workspace */
export interface DentalWorkspace {
  cases: DentalCase[] | null;
  chart: DentalToothRecord[] | null;
  medicalHistory: MedicalHistory | null;
  medicalConditions: string[];
  labTests: LabOrder[] | null;
  notLoaded: string[];
}

/** GET /api/pediatrics/patients/{id}/workspace */
export interface PediatricWorkspace {
  patient: Patient | null;
  growth: GrowthMeasurement[] | null;
  vaccinations: VaccinationRecord[] | null;
  immunizationCard: ImmunizationCardRow[] | null;
  notLoaded: string[];
}

/** GET /api/appointments/reminders/day */
export interface ReminderDay {
  items: ReminderItem[] | null;
  summary: ReminderSummary | null;
  notLoaded: string[];
}

/** GET /api/pharmacy/counter - admitted is null unless medicines go on the IP bill */
export interface CounterDay {
  visits: CounterVisit[] | null;
  admitted: AdmissionRow[] | null;
  notLoaded: string[];
}

/** GET /api/diagnostics/workspace */
export interface DiagnosticsWorkspace {
  bills: DiagnosticBill[] | null;
  pendingVisits: Visit[] | null;
  notLoaded: string[];
}

/** GET /api/diagnostics/bills/{id}/full */
export interface DiagnosticBillView {
  bill: DiagnosticBill;
  patient: Patient | null;
  lab: DiagnosticBillLab | null;
  consultation: PackageConsultationStatus | null;
  notLoaded: string[];
}

/** GET /api/visits/{id}/consultation - history is null for a login that may not see it */
export interface ConsultationStart {
  visit: Visit;
  history: ClinicalHistory | null;
  medicines: CatalogueEntry[] | null;
  notLoaded: string[];
}

/** GET /api/visits/day */
export interface OpdDay {
  visits: Visit[] | null;
  pharmacyBills: VisitPharmacyBill[] | null;
  notLoaded: string[];
}

export interface PatientLabTest {
  id: string;
  name: string;
  /** The lab could not report it - a haemolysed sample, say. */
  notReported: boolean;
  results: { analyte: string; value: string; units: string; range: string; flag: LabResultFlag }[];
  summary: string | null;
}

/** A lab order as any department reads it: GET /api/patients/{id}/lab-results. */
export interface PatientLabOrder {
  id: string;
  orderNo: string;
  orderDate: string;
  packageName: string | null;
  referredBy: string | null;
  status: LabOrderStatus;
  /** Verified by the lab. Until then there are no readings in it at all. */
  released: boolean;
  tests: PatientLabTest[];
  visitId: string | null;
}

/** A supplier import format, a shared master kept once for every clinic and edited in the
 * platform console (PlatformMastersController). */
export interface SharedImportProfile {
  id: string;
  name: string;
  description: string | null;
  columnMap: string;
  dateFormats: string;
  expiryFormats: string;
  defaultGstRate: number;
  isActive: boolean;
}

/** One token as the waiting room sees it. */
export interface DisplayToken {
  tokenCode: string;
  patientName: string;
}

/** One doctor's panel on the waiting-room board. */
export interface DisplayDoctor {
  doctorId: string;
  doctorName: string;
  /** The token in consultation, or null when the doctor is between patients. */
  nowServing: DisplayToken | null;
  /** The next few still to be called. */
  next: DisplayToken[];
  /** How many are still to be called in total, not just the few named. */
  waiting: number;
}

/**
 * The OPD queue as a television in a public room may show it. Token codes,
 * names and counts — there is deliberately nothing else in it, so nothing
 * confidential reaches the machine driving the screen (WaitingDisplayService).
 */
export interface DisplayBoard {
  clinicName: string;
  asOf: string;
  doctors: DisplayDoctor[];
  /** The festive theme the clinic shows today. */
  festive?: FestiveToday | null;
}

/** The waiting-room display's switch and key (Settings, Admin only). */
export interface WaitingDisplaySettings {
  enabled: boolean;
  /** Empty until the display is first switched on. */
  key: string;
}
