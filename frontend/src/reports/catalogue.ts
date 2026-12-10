import type { GeneralSettings } from '../api/types';

/**
 * Every report the clinic can open, grouped by the module that owns it.
 *
 * The menu reads this to build the list under Reports; `ReportsPage` keeps its
 * own `TABS` for the moment and the two share the same `id` strings, because a
 * menu entry opens a report with `/reports?tab=<id>`. When the Reports screen
 * moves onto this catalogue the duplication goes - until then, an id added in
 * one place has to be added in the other.
 *
 * Money sits first and is never gated: the day book, the takings and the GST
 * return span every module and belong to none of them, so a clinic that has
 * bought nothing but OPD still has all five.
 */
export interface ReportEntry {
  /** Matches the tab id in `ReportsPage`, and is what `?tab=` carries. */
  id: string;
  label: string;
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
      { id: 'daybook', label: 'Day book' },
      { id: 'collections', label: 'Collections' },
      { id: 'gst', label: 'GST summary' },
      { id: 'concessions', label: 'Concessions' },
      { id: 'cancellations', label: 'Cancellations' },
    ],
  },
  {
    key: 'opd',
    label: 'Clinic',
    enabled: (g) => onByDefault(g?.opdEnabled),
    reports: [
      { id: 'opd', label: 'OPD register' },
      { id: 'opd-doctor', label: 'OPD by doctor' },
    ],
  },
  {
    key: 'pharmacy',
    label: 'Pharmacy',
    enabled: (g) => onByDefault(g?.pharmacyEnabled),
    reports: [
      { id: 'lowstock', label: 'Low stock' },
      { id: 'expiring', label: 'Expiring soon' },
      { id: 'stock', label: 'Stock register' },
      { id: 'partpacks', label: 'Part packs' },
      { id: 'reconcile', label: 'Stock to reconcile' },
      { id: 'h1', label: 'Schedule H1 register' },
    ],
  },
  {
    key: 'diagnostics',
    label: 'Diagnostics',
    enabled: (g) => offByDefault(g?.diagnosticsEnabled),
    reports: [
      { id: 'diagnostics', label: 'Diagnostics summary' },
    ],
  },
  {
    key: 'dentist',
    label: 'Dentist',
    enabled: (g) => offByDefault(g?.dentistEnabled),
    reports: [
      { id: 'dental-dues', label: 'Dental dues' },
      { id: 'dental-sittings', label: 'Sittings due' },
      { id: 'dental-takings', label: 'Dental takings' },
      { id: 'dental-lab', label: 'Lab work pending' },
      { id: 'dental-tests', label: 'Lab tests by doctor' },
    ],
  },
  {
    key: 'inpatients',
    label: 'In-patients',
    enabled: (g) => offByDefault(g?.inpatientEnabled),
    reports: [
      { id: 'ip-census', label: 'IP census' },
      { id: 'ip-register', label: 'Admissions & discharges' },
      { id: 'ip-bills', label: 'IP bills' },
      { id: 'ip-dues', label: 'IP dues' },
      { id: 'ip-occupancy', label: 'Bed occupancy' },
    ],
  },
];

/** The groups this clinic can actually open. A group with no reports left is
 *  not shown at all - an empty heading tells the user nothing. */
export function reportGroupsFor(general: GeneralSettings | null | undefined): ReportGroup[] {
  return REPORT_GROUPS.filter((g) => g.enabled(general) && g.reports.length > 0);
}

/** How many reports the menu would list. Used for the count beside Reports. */
export function reportCountFor(general: GeneralSettings | null | undefined): number {
  return reportGroupsFor(general).reduce((n, g) => n + g.reports.length, 0);
}
