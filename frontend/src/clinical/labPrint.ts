import type { LabOrder, PatientLabOrder } from '../api/types';

/** A test on a lab order that has something to print. */
export interface PrintableTest {
  id: string;
  name: string;
}

/** What the print window offers for one order. */
export interface LabPrintChoice {
  /** The tests with results, in the order the report prints them. */
  tests: PrintableTest[];
  /** Tests the lab could not report: listed on the report only when every test prints. */
  unreported: number;
}

/**
 * The lab report's print address. `tests` limits it to the tests ticked (null or every test:
 * the whole order, which also lists the tests the lab could not report); `newPage` starts each
 * test on a page of its own; `header` overrides the clinic's letterhead setting for this print.
 */
export function labReportPath(
  orderId: string,
  { tests = null, newPage = false, header = null }: { tests?: string[] | null; newPage?: boolean; header?: boolean | null } = {},
): string {
  const query = new URLSearchParams();
  if (header !== null) query.set('header', String(header));
  for (const id of tests ?? []) query.append('tests', id);
  if (newPage) query.set('newPage', 'true');
  const text = query.toString();
  return `/api/print/lab-report/${orderId}${text ? `?${text}` : ''}`;
}

/** The tests of a lab order (Pathology screen, Dentist) that have results typed. */
export function printChoiceOf(order: LabOrder): LabPrintChoice {
  const done = order.reports.filter((r) => r.results.some((x) => x.resultValue.trim() !== ''));
  return {
    tests: done.map((r) => ({ id: r.id, name: r.reportName })),
    unreported: order.reports.length - done.length,
  };
}

/** The same for an order as another department reads it. */
export function printChoiceOfPatientOrder(order: PatientLabOrder): LabPrintChoice {
  const done = order.tests.filter((t) => !t.notReported && t.results.some((x) => x.value.trim() !== ''));
  return {
    tests: done.map((t) => ({ id: t.id, name: t.name })),
    unreported: order.tests.length - done.length,
  };
}
