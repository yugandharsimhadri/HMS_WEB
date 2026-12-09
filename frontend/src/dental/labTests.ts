import type { LabOrder, LabOrderStatus, LabResult } from '../api/types';

/** Where a lab order has got to, in the dentist's words. */
export const LAB_STATUS: Record<LabOrderStatus, string> = {
  Ordered: 'Sent to lab',
  SampleCollected: 'Sample collected',
  ResultEntered: 'Being checked',
  Verified: 'Ready',
  Completed: 'Ready',
};

/** Results show to the doctor only once the lab has checked and signed them off. */
export const isReady = (o: LabOrder) => o.status === 'Verified' || o.status === 'Completed';

/** Ready results the doctor has not opened the Lab tests tab to see yet. */
export const newResults = (orders: LabOrder[]) => orders.filter((o) => isReady(o) && !o.resultsSeenOn).length;

const DAY = 24 * 60 * 60 * 1000;

export interface FlaggedResult { name: string; value: string; flag: string; on: string }

/** The latest out-of-range results from the last 90 days, for the line beside the medical alert. */
export function recentFlagged(orders: LabOrder[], now = Date.now()): FlaggedResult[] {
  const seen = new Set<string>();
  const out: FlaggedResult[] = [];
  for (const o of orders) {
    if (!isReady(o) || now - new Date(o.orderDate).getTime() > 90 * DAY) continue;
    for (const r of o.reports) {
      for (const x of r.results) {
        if (x.flag === 'Normal' || seen.has(x.analyteName)) continue;
        seen.add(x.analyteName);
        out.push({ name: x.analyteName, value: `${x.resultValue}${x.units ? ` ${x.units}` : ''}`, flag: x.flag, on: o.orderDate });
      }
    }
  }
  // What matters before an injection or an extraction comes first; the rest after, as found.
  const rank = (f: FlaggedResult) => KEY_RESULTS.findIndex((p) => p.test(f.name));
  return out
    .map((f, i) => ({ f, i, r: rank(f) }))
    .sort((a, b) => (a.r < 0 ? 99 : a.r) - (b.r < 0 ? 99 : b.r) || a.i - b.i)
    .slice(0, 3)
    .map((x) => x.f);
}

const SUGAR = /sugar|glucose|\brbs\b|\bfbs\b|\bppbs\b|hba1c/i;
const CLOTTING = /\binr\b|prothrombin|\bpt\b|clotting|bleeding time/i;
const KEY_RESULTS = [/\binr\b/i, SUGAR, /ha?emoglobin|\bhb\b/i, /platelet/i, CLOTTING];

const hasTest = (orders: LabOrder[], pattern: RegExp, days: number, now: number) =>
  orders.some((o) => now - new Date(o.orderDate).getTime() <= days * DAY
    && o.reports.some((r) => pattern.test(r.reportName) || r.results.some((x: LabResult) => pattern.test(x.analyteName))));

/**
 * Gentle reminders from the medical alert: a diabetic with no sugar test this month, a
 * patient on blood thinners (or with a bleeding disorder) with no clotting test this week.
 * They never stop anything - the doctor decides.
 */
export function missingChecks(conditions: string[], orders: LabOrder[], now = Date.now()): string[] {
  const out: string[] = [];
  if (conditions.includes('Diabetes') && !hasTest(orders, SUGAR, 30, now))
    out.push('Diabetic - no blood sugar test in the last 30 days');
  if ((conditions.includes('BloodThinners') || conditions.includes('BleedingDisorder')) && !hasTest(orders, CLOTTING, 7, now))
    out.push(`${conditions.includes('BloodThinners') ? 'On blood thinners' : 'Bleeding disorder'} - no INR / clotting test in the last 7 days`);
  return out;
}
