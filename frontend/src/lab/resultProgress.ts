import type { LabOrder, LabResultRow, LabResultType } from '../api/types';

/**
 * One analyte's entry line on the result screen.
 *
 * `savedValue` is the value as the server last gave it, so an edit can be
 * told from a save without a dirty flag on every field — the same baseline
 * idea ConsultationPage uses for the whole form, kept per row here because
 * the dropdown has to mark which TEST has unsaved work.
 */
export interface ResultRow {
  key: string;
  orderReportId: string;
  reportName: string;
  analyteId: string;
  analyteName: string;
  units: string;
  resultType: LabResultType;
  value: string;
  savedValue: string;
  referenceRange: string;
  flag: string;
  /** This analyte has standard phrases, so the row offers them. */
  hasPhrases: boolean;
}

/** One ordered test, with enough about its state to pick it from a list. */
export interface TestProgress {
  orderReportId: string;
  reportName: string;
  rows: ResultRow[];
  /** Cancelled as not reported: no results go on it. */
  cancelled: boolean;
  /** How many analytes carry a value. */
  entered: number;
  total: number;
  /** Its report has no analytes in the master, so there is nothing to type into. */
  notSetUp: boolean;
  /** Every analyte entered. The summary is optional and does not count. */
  done: boolean;
  /** The test's summary as it stands on screen, and as last saved. */
  summary: string;
  savedSummary: string;
  /** Typed into since the last save. */
  dirty: boolean;
}

export const rowFrom = (r: LabResultRow): ResultRow => ({
  key: `${r.orderReportId}:${r.analyteId}`,
  orderReportId: r.orderReportId,
  reportName: r.reportName,
  analyteId: r.analyteId,
  analyteName: r.analyteName,
  units: r.units,
  resultType: r.resultType,
  value: r.value,
  savedValue: r.value,
  referenceRange: r.referenceRange,
  flag: r.flag ?? '',
  hasPhrases: r.hasPhrases,
});

/**
 * Groups the flat rows into the tests they belong to, in the order the tests
 * sit on the order. Keyed on the ordered line, not its name: a line can be
 * cancelled, and two lines could carry the same name.
 *
 * `summaries` holds the summaries typed on this screen, by ordered line; a
 * test without one shows what the server has.
 *
 * Every test on the order comes back, those with no rows too: a billed test
 * left off this list looks lost, and the order cannot be verified without it.
 */
export function groupTests(
  rows: ResultRow[], order: LabOrder | null, summaries: Record<string, string>,
): TestProgress[] {
  const groups = new Map<string, ResultRow[]>();
  for (const row of rows) {
    const list = groups.get(row.orderReportId) ?? [];
    list.push(row);
    groups.set(row.orderReportId, list);
  }
  for (const line of order?.reports ?? []) {
    if (!groups.has(line.id)) groups.set(line.id, []);
  }

  return [...groups.entries()].map(([orderReportId, testRows]) => {
    const line = order?.reports.find((r) => r.id === orderReportId) ?? null;
    const entered = testRows.filter((r) => r.value.trim() !== '').length;
    const savedSummary = line?.notes ?? '';
    const summary = summaries[orderReportId] ?? savedSummary;
    const cancelled = Boolean(line?.cancelledOn);
    return {
      orderReportId,
      reportName: testRows[0]?.reportName ?? line?.reportName ?? '',
      rows: testRows,
      cancelled,
      notSetUp: !cancelled && testRows.length === 0,
      entered,
      total: testRows.length,
      done: testRows.length > 0 && entered === testRows.length,
      summary,
      savedSummary,
      // Compared trimmed: the server stores it trimmed, so a trailing space
      // is not unsaved work.
      dirty: testRows.some((r) => r.value !== r.savedValue) || summary.trim() !== savedSummary.trim(),
    };
  });
}

/** What the dropdown says about a test, so it is picked with eyes open. */
export function testLabel(t: TestProgress): string {
  const state = t.cancelled ? 'not reported'
    : t.notSetUp ? 'not set up'
    : t.done ? 'done'
    : t.entered === 0 ? 'not started'
    : `${t.entered} of ${t.total}`;
  return `${t.reportName} — ${state}${t.dirty ? ' • unsaved' : ''}`;
}

/** A test still wanting results: not cancelled, not fully entered. */
const waiting = (t: TestProgress) => !t.cancelled && !t.done;

/**
 * The test to move to after saving `afterId`. Walks forward from the one just
 * saved and wraps, so "save and continue" keeps finding work wherever the
 * operator started. Null when nothing is left to enter.
 */
export function nextUnfinished(tests: TestProgress[], afterId: string | null): string | null {
  if (tests.length === 0) return null;
  const from = tests.findIndex((t) => t.orderReportId === afterId);
  const start = from < 0 ? 0 : from + 1;

  for (let i = 0; i < tests.length; i++) {
    const t = tests[(start + i) % tests.length];
    if (waiting(t) && t.orderReportId !== afterId) return t.orderReportId;
  }
  // Nothing else wants results. Stay put if the one just saved still does.
  const current = tests.find((t) => t.orderReportId === afterId);
  return current && waiting(current) ? current.orderReportId : null;
}

/** "2 of 5 tests done, 1 not reported" — the order at a glance. */
export function orderSummary(tests: TestProgress[]): string {
  const done = tests.filter((t) => !t.cancelled && t.done).length;
  const cancelled = tests.filter((t) => t.cancelled).length;
  const live = tests.length - cancelled;
  const parts = [`${done} of ${live} test${live === 1 ? '' : 's'} entered`];
  if (cancelled > 0) parts.push(`${cancelled} not reported`);
  return parts.join(' · ');
}
