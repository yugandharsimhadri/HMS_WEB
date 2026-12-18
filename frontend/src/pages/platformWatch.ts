import type { ClinicHealth, WatchWindowKey } from '../api/types';

/** The console's time windows, in the order of their buttons. */
export const WATCH_WINDOWS: { key: WatchWindowKey; label: string }[] = [
  { key: '4h', label: 'Last 4 hours' },
  { key: '24h', label: '24 hours' },
  { key: '7d', label: '7 days' },
  { key: '30d', label: '30 days' },
];

export const HEALTH_LABEL: Record<ClinicHealth, string> = {
  AtRisk: 'At risk',
  Slipping: 'Slipping',
  NotStarted: 'Not started',
  Steady: 'Steady',
  Thriving: 'Thriving',
  Off: 'Switched off',
};

/** Records counted per kind, in words. */
export const KIND_LABEL: Record<string, string> = {
  Patients: 'Patients',
  Visits: 'Visits',
  Appointments: 'Appointments',
  PharmacyBills: 'Pharmacy bills',
  DiagnosticBills: 'Diagnostic bills',
  LabOrders: 'Lab orders',
  ProcedureBills: 'Procedure bills',
  DentalCases: 'Dental cases',
  Vaccinations: 'Vaccinations',
  Admissions: 'Admissions',
};

const MINUTE = 60_000;

/** "Just now", "12 min ago", "3 h ago", "Yesterday", "5 days ago", or the date. */
export function seenAgo(iso: string | null): string {
  if (!iso) return 'Never';
  const minutes = Math.floor((Date.now() - new Date(iso).getTime()) / MINUTE);
  if (minutes < 2) return 'Just now';
  if (minutes < 60) return `${minutes} min ago`;
  const hours = Math.floor(minutes / 60);
  if (hours < 24) return `${hours} h ago`;
  const days = Math.floor(hours / 24);
  if (days === 1) return 'Yesterday';
  if (days < 60) return `${days} days ago`;
  return new Date(iso).toLocaleDateString('en-IN');
}

/** A slice's label: the time for slices under a day, the day for longer ones. */
export function sliceLabel(iso: string, sliceMinutes: number): string {
  const at = new Date(iso);
  if (sliceMinutes >= 24 * 60) return at.toLocaleDateString('en-IN', { day: 'numeric', month: 'short' });
  if (sliceMinutes >= 6 * 60) return at.toLocaleDateString('en-IN', { weekday: 'short', day: 'numeric' }) + ' ' + at.toLocaleTimeString('en-IN', { hour: 'numeric' });
  return at.toLocaleTimeString('en-IN', { hour: 'numeric', minute: '2-digit' });
}

/** "+40%" / "-12%" / "new" against the window before, or "" when there is nothing to compare. */
export function change(now: number, before: number): string {
  if (before === 0) return now > 0 ? 'new' : '';
  const pct = Math.round((100 * (now - before)) / before);
  return pct === 0 ? 'same' : `${pct > 0 ? '+' : ''}${pct}%`;
}

/** 0 for nothing, else 1-3 by how much of the busiest cell this is. */
export function level(value: number, max: number): 0 | 1 | 2 | 3 {
  if (value <= 0 || max <= 0) return 0;
  const share = value / max;
  return share > 0.66 ? 3 : share > 0.33 ? 2 : 1;
}
