import type { GeneralSettings, ReportKind } from '../api/types';

/**
 * Every report the clinic can open, grouped by the module that owns it.
 *
 * One list, read by two things that must never disagree: the report list in
 * the main menu, and the Reports screen itself. Before this, the screen held
 * three arrays of tabs and the menu would have held a fourth; a report added
 * to one and forgotten in the other is a report that exists in the menu and
 * 404s on the screen.
 *
 * Money sits first and is never gated: the day book, the takings and the GST
 * return span every module and belong to none of them, so a clinic that has
 * bought nothing but OPD still has all five.
 *
 * `None` is the kind for the three reports that are not a `ReportKind` - they
 * have an endpoint of their own and no export. It is not a placeholder, and
 * the order here is the order everywhere, so inserting one can never point an
 * export at the wrong report.
 */
export interface ReportEntry {
  /** What `?tab=` carries, and the key for everything on the screen. */
  id: string;
  label: string;
  kind: ReportKind;
  /** Endpoint override for the reports that are not a `ReportKind`. */
  path?: string;
  /** One line under the name in the picker: what the report is for. */
  about: string;
}

export interface ReportGroup {
  key: string;
  label: string;
  /** Off, and the whole group goes - heading and reports together. */
  enabled: (g: GeneralSettings | null | undefined) => boolean;
  reports: ReportEntry[];
}

/** A module the clinic has not turned off. Absent settings mean "not loaded
 *  yet", and the modules that are on by default stay on through that moment so
 *  the menu does not flicker a shorter list on first paint. */
const onByDefault = (flag: boolean | undefined) => flag !== false;
const offByDefault = (flag: boolean | undefined) => flag === true;

export const REPORT_GROUPS: ReportGroup[] = [
  {
    key: 'money',
    label: 'Money',
    enabled: () => true,
    reports: [
      { id: 'daybook', label: 'Day book', kind: 'DayBook',
        about: 'The counter day: every bill, the tax on it, and what is in the till.' },
      { id: 'collections', label: 'Collections', kind: 'Collections',
        about: 'Every receipt the clinic took, from every module, split by cash, UPI and card.' },
      { id: 'gst', label: 'GST summary', kind: 'GstSummary',
        about: 'Taxable value, CGST and SGST for the return.' },
      { id: 'concessions', label: 'Concessions', kind: 'Concessions',
        about: 'Every discount given, on which bill, by whom and why.' },
      { id: 'cancellations', label: 'Cancellations', kind: 'Cancellations',
        about: 'Everything cancelled, with the reason and who did it.' },
    ],
  },
  {
    key: 'opd',
    label: 'Clinic',
    enabled: (g) => onByDefault(g?.opdEnabled),
    reports: [
      { id: 'opd', label: 'OPD register', kind: 'OpdRegister',
        about: 'The day as it was seen: token, patient, doctor, fee.' },
      { id: 'opd-doctor', label: 'OPD by doctor', kind: 'OpdByDoctor',
        about: 'How much each doctor saw and earned over a range.' },
    ],
  },
  {
    key: 'pharmacy',
    label: 'Pharmacy',
    enabled: (g) => onByDefault(g?.pharmacyEnabled),
    reports: [
      { id: 'lowstock', label: 'Low stock', kind: 'LowStock',
        about: 'What has fallen under its reorder level.' },
      { id: 'expiring', label: 'Expiring soon', kind: 'ExpiringSoon',
        about: 'Batches going out of date in 30, 60, 90 or 180 days.' },
      { id: 'stock', label: 'Stock register', kind: 'StockRegister',
        about: 'Every batch on hand, with its value.' },
      { id: 'partpacks', label: 'Part packs', kind: 'None', path: '/api/reports/part-packs',
        about: 'Opened strips, and what is left of them.' },
      { id: 'reconcile', label: 'Stock to reconcile', kind: 'None', path: '/api/reports/to-reconcile',
        about: 'Counts that do not agree with the books.' },
      { id: 'h1', label: 'Schedule H1 register', kind: 'ScheduleH1',
        about: 'The H1 sales register the drug inspector asks for.' },
    ],
  },
  {
    key: 'diagnostics',
    label: 'Diagnostics',
    enabled: (g) => offByDefault(g?.diagnosticsEnabled),
    reports: [
      { id: 'diagnostics', label: 'Diagnostics summary', kind: 'None', path: '/api/reports/diagnostics',
        about: 'Bills taken, revenue by day, and the tests asked for most.' },
    ],
  },
  {
    key: 'dentist',
    label: 'Dentist',
    enabled: (g) => offByDefault(g?.dentistEnabled),
    reports: [
      { id: 'dental-dues', label: 'Dental dues', kind: 'DentalDues',
        about: 'What each open case still owes.' },
      { id: 'dental-sittings', label: 'Sittings due', kind: 'DentalSittingsDue',
        about: 'Patients with a sitting booked or overdue.' },
      { id: 'dental-takings', label: 'Dental takings', kind: 'DentalTakings',
        about: 'Money taken on dental cases.' },
      { id: 'dental-lab', label: 'Lab work pending', kind: 'DentalLabPending',
        about: 'Crowns and dentures out at the lab.' },
      { id: 'dental-tests', label: 'Lab tests by doctor', kind: 'DentalLabTests',
        about: 'Pathology tests each dentist ordered.' },
    ],
  },
  {
    key: 'inpatients',
    label: 'In-patients',
    enabled: (g) => offByDefault(g?.inpatientEnabled),
    reports: [
      { id: 'ip-census', label: 'IP census', kind: 'IpCensus',
        about: 'Who is in a bed right now.' },
      { id: 'ip-register', label: 'Admissions & discharges', kind: 'IpRegister',
        about: 'Who came in and who went home.' },
      { id: 'ip-bills', label: 'IP bills', kind: 'IpBills',
        about: 'Every in-patient bill raised.' },
      { id: 'ip-dues', label: 'IP dues', kind: 'IpDues',
        about: 'What discharged patients still owe.' },
      { id: 'ip-occupancy', label: 'Bed occupancy', kind: 'BedOccupancy',
        about: 'How full the ward ran, day by day.' },
    ],
  },
];

/** The groups this clinic can actually open. A group with no reports left is
 *  not shown at all - an empty heading tells the user nothing. */
export function reportGroupsFor(general: GeneralSettings | null | undefined): ReportGroup[] {
  return REPORT_GROUPS.filter((g) => g.enabled(general) && g.reports.length > 0);
}

/** Flattened, in the order the groups declare. The Reports screen's tab order. */
export function reportsFor(general: GeneralSettings | null | undefined): ReportEntry[] {
  return reportGroupsFor(general).flatMap((g) => g.reports);
}

/** Which group a report belongs to, for the breadcrumb over the report. Looked
 *  up across every group, gated or not: a link to a report whose module has
 *  since been switched off should still be able to say where it came from. */
export function groupOf(id: string): ReportGroup | undefined {
  return REPORT_GROUPS.find((g) => g.reports.some((r) => r.id === id));
}

/** The report a `?tab=` points at, from the whole catalogue. */
export function reportById(id: string | null): ReportEntry | undefined {
  if (!id) return undefined;
  for (const group of REPORT_GROUPS) {
    const found = group.reports.find((r) => r.id === id);
    if (found) return found;
  }
  return undefined;
}

/** The report a clinic lands on with no `?tab=`: the first one it can open. */
export function firstReportFor(general: GeneralSettings | null | undefined): ReportEntry {
  return reportsFor(general)[0] ?? REPORT_GROUPS[0].reports[0];
}
