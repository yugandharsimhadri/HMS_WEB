import { useCallback, useState } from 'react';
import { api, ApiError, openPdf } from '../api/client';
import type { PatientLabOrder, PatientLabTest } from '../api/types';
import { LAB_STATUS } from '../dental/labTests';
import { useLoad } from '../shell/useLoad';
import { LabPrintDialog } from './LabPrintDialog';
import { labReportPath, printChoiceOfPatientOrder } from './labPrint';

const day = (iso: string) =>
  new Date(iso).toLocaleDateString('en-GB', { day: '2-digit', month: 'short', year: 'numeric' });

/** One test's readings, as every department shows them: what is out of range stands out. */
export function LabResultBlock({ test }: { test: Pick<PatientLabTest, 'name' | 'notReported' | 'results' | 'summary'> }) {
  return (
    <div className="lab-result-block">
      <strong>{test.name}</strong>
      {test.results.length === 0 ? <p className="hint">{test.notReported ? 'The lab could not report this test.' : 'No values entered.'}</p> : (
        <table className="lab-result-table">
          <thead><tr><th>Test</th><th>Result</th><th>Normal range</th></tr></thead>
          <tbody>
            {test.results.map((x, i) => (
              <tr key={`${x.analyte}-${i}`} className={x.flag === 'Normal' ? undefined : 'lab-out'}>
                <td>{x.analyte}</td>
                <td><strong>{x.value}</strong> {x.units}{x.flag !== 'Normal' && <span className="lab-flag"> ({x.flag})</span>}</td>
                <td>{x.range || '—'}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      {test.summary && <p className="test-summary-text"><span className="hint">Summary</span> {test.summary}</p>}
    </div>
  );
}

/**
 * A patient's lab orders, newest first: the readings once the lab has verified them, and
 * until then only that they are on their way. Prints the lab's own report.
 */
export function LabResults({ orders }: { orders: PatientLabOrder[] }) {
  // The newest finished one opens by itself; the rest are one click away.
  const [open, setOpen] = useState<string | null>(() => orders.find((o) => o.released)?.id ?? null);
  const [error, setError] = useState<string | null>(null);
  /** The order whose print window is open: one with more than one test to choose from. */
  const [printing, setPrinting] = useState<PatientLabOrder | null>(null);

  const print = (o: PatientLabOrder) => {
    setError(null);
    if (printChoiceOfPatientOrder(o).tests.length > 1) {
      setPrinting(o);
      return;
    }
    void openPdf(labReportPath(o.id)).catch((err: unknown) =>
      setError(err instanceof ApiError ? err.message : 'Could not open the report.'));
  };

  return (
    <>
      {error && <p className="auth-error">{error}</p>}
      <table className="lab-tests">
        <thead><tr><th>Date</th><th>Tests</th><th>Status</th><th></th></tr></thead>
        <tbody>
          {orders.map((o) => {
            const flagged = o.tests.flatMap((t) => t.results).filter((x) => x.flag !== 'Normal').length;
            const expanded = open === o.id && o.released;
            return [
              <tr key={o.id} className={expanded ? 'selected-row' : undefined}>
                <td>{day(o.orderDate)}<div className="hint">{o.orderNo}</div></td>
                <td>
                  {o.packageName && <strong>{o.packageName}: </strong>}
                  {o.tests.map((t) => t.name).join(', ')}
                  {o.referredBy && <div className="hint">by {o.referredBy}</div>}
                </td>
                <td>
                  <span className={`badge ${o.released ? (flagged > 0 ? 'lab-bad' : 'lab-good') : 'lab-wait'}`}>{LAB_STATUS[o.status]}</span>
                  {flagged > 0 && <div className="hint lab-flag">{flagged} out of range</div>}
                </td>
                <td><div className="row-actions">
                  {o.released && (
                    <button type="button" aria-expanded={expanded} onClick={() => setOpen(expanded ? null : o.id)}>
                      {expanded ? 'Hide' : 'Results'}
                    </button>
                  )}
                  {o.released && <button type="button" className="ghost" onClick={() => print(o)}>Print</button>}
                </div></td>
              </tr>,
              expanded && (
                <tr key={`${o.id}-results`} className="lab-results-row">
                  <td colSpan={4}>{o.tests.map((t) => <LabResultBlock key={t.id} test={t} />)}</td>
                </tr>
              ),
            ];
          })}
          {orders.length === 0 && <tr><td colSpan={4}>No lab tests for this patient yet.</td></tr>}
        </tbody>
      </table>
      {printing && (
        <LabPrintDialog orderId={printing.id} orderNo={printing.orderNo} {...printChoiceOfPatientOrder(printing)}
          onClose={() => setPrinting(null)} />
      )}
    </>
  );
}

/**
 * The same for a screen that has not read them: asked for when this is shown, so a screen
 * opens as fast as before and a doctor who does not look at them costs nothing. Give it the
 * patient as its key, and render it only where `useSeesLabResults` says so.
 */
export function LabResultsPanel({ patientId }: { patientId: string }) {
  const [orders, setOrders] = useState<PatientLabOrder[] | null>(null);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    try {
      setOrders(await api.get<PatientLabOrder[]>(`/api/patients/${patientId}/lab-results`));
      setError(null);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not load the lab results.');
    }
  }, [patientId]);
  useLoad(load);

  return (
    <section className="card">
      <h2>Lab results</h2>
      {error ? <p className="auth-error">{error}</p>
        : orders === null ? <p className="hint">Loading…</p>
        : <LabResults orders={orders} />}
      <p className="hint">Readings show here once the lab has verified them.</p>
    </section>
  );
}
