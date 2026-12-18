import { useEffect, useMemo, useState } from 'react';
import { api, ApiError, openPdf } from '../api/client';
import type { DentalCase, Doctor, LabOrder, LabPackageMaster, LabReport, PatientLookup } from '../api/types';
import { day, money } from './teeth';
import { isReady, LAB_STATUS } from './labTests';
import { LabResultBlock } from '../clinical/LabResults';
import { ReasonDialog } from '../shell/ReasonDialog';
import { LabPrintDialog } from '../clinical/LabPrintDialog';
import { labReportPath, printChoiceOf } from '../clinical/labPrint';

const caseLabel = (c: DentalCase) => `${c.procedureName ?? c.packageName ?? 'Case'}${c.toothNumber ? ` · ${c.toothNumber}` : ''}`;

/**
 * Pathology tests from the clinic's own lab. The dentist picks single tests or a panel; the
 * order goes to the Pathology Lab's "Waiting for the lab" list and its charge onto a case,
 * paid with the case. Results come back here once the lab has checked them.
 */
export function LabTestsTab({ patient, cases, doctors, orders, onReload, onStatus, onCaseChanged }: {
  patient: PatientLookup;
  cases: DentalCase[];
  doctors: Doctor[];
  orders: LabOrder[];
  onReload: () => Promise<void>;
  onStatus: (message: string) => void;
  /** Tests went on, or came off, a case's bill. */
  onCaseChanged: () => Promise<void>;
}) {
  const [ordering, setOrdering] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [cancelling, setCancelling] = useState<LabOrder | null>(null);
  /** The order whose print window is open: one with more than one test to choose from. */
  const [printing, setPrinting] = useState<LabOrder | null>(null);
  const [open, setOpen] = useState<string | null>(() => orders.find(isReady)?.id ?? null);

  // Opening the tab is looking at the results: they stop counting as new.
  const unseen = orders.some((o) => isReady(o) && !o.resultsSeenOn);
  useEffect(() => {
    if (!unseen) return;
    void api.post(`/api/dentist/patients/${patient.id}/lab-tests/seen`).then(onReload).catch(() => {
      // Only the "new" count depends on this; the results are already on screen.
    });
  }, [unseen, patient.id, onReload]);

  const caseName = (id: string | null | undefined) => {
    const c = cases.find((x) => x.id === id);
    return c ? caseLabel(c) : null;
  };

  const cancel = (o: LabOrder) => setCancelling(o);

  const print = (o: LabOrder) => {
    if (printChoiceOf(o).tests.length > 1) {
      setPrinting(o);
      return;
    }
    void openPdf(labReportPath(o.id)).catch((err: unknown) =>
      setError(err instanceof ApiError ? err.message : 'Could not open the report.'));
  };

  return (
    <>
      {error && <p className="auth-error">{error}</p>}
      {ordering ? (
        <LabOrderForm
          patient={patient}
          cases={cases}
          doctors={doctors}
          onClose={() => setOrdering(false)}
          onSaved={async (order) => {
            await onReload();
            await onCaseChanged();
            setOrdering(false);
            onStatus(`Lab order ${order.orderNo} sent to the lab${order.finalAmount > 0 ? ` and ${money(order.finalAmount)} added to the case` : ''}.`);
          }}
        />
      ) : (
        <section className="card">
          <div className="card-head-row">
            <h2>Lab tests</h2>
            <button type="button" onClick={() => setOrdering(true)}>Order tests</button>
          </div>
          <table className="rc-4 lab-tests">
            <thead><tr><th>Date</th><th>Tests</th><th>Status</th><th>Billed</th><th></th></tr></thead>
            <tbody>
              {orders.map((o) => (
                <LabOrderRows
                  key={o.id}
                  order={o}
                  caseName={caseName(o.dentalCaseId)}
                  expanded={open === o.id}
                  onToggle={() => setOpen(open === o.id ? null : o.id)}
                  onCancel={() => cancel(o)}
                  onPrint={() => print(o)}
                />
              ))}
              {orders.length === 0 && <tr><td colSpan={5}>No lab tests for this patient yet.</td></tr>}
            </tbody>
          </table>
          <p className="hint">Results show here once the lab has checked them. Tests can be cancelled until the lab takes the sample.</p>
        </section>
      )}
      {printing && (
        <LabPrintDialog orderId={printing.id} orderNo={printing.orderNo} {...printChoiceOf(printing)}
          onClose={() => setPrinting(null)} />
      )}

      {cancelling && (
        <ReasonDialog
          title="Cancel lab tests"
          question={`Cancel lab order ${cancelling.orderNo} (${cancelling.reports.map((r) => r.reportName).join(', ')})? Its charge of ${money(cancelling.finalAmount)} comes off the case.`}
          confirmLabel="Cancel the tests"
          placeholder="e.g. ordered by mistake, patient had them done elsewhere"
          onClose={() => setCancelling(null)}
          onConfirm={async (reason) => {
            const o = cancelling;
            await api.post(`/api/dentist/lab-tests/${o.id}/cancel`, { reason });
            setCancelling(null);
            await onReload();
            await onCaseChanged();
            onStatus(`Lab order ${o.orderNo} cancelled.`);
          }}
        />
      )}
    </>
  );
}

function LabOrderRows({ order: o, caseName, expanded, onToggle, onCancel, onPrint }: {
  order: LabOrder;
  caseName: string | null;
  expanded: boolean;
  onToggle: () => void;
  onCancel: () => void;
  onPrint: () => void;
}) {
  const ready = isReady(o);
  const flagged = ready ? o.reports.flatMap((r) => r.results).filter((x) => x.flag !== 'Normal').length : 0;
  return (
    <>
      <tr className={expanded ? 'selected-row' : undefined}>
        <td>{day(o.orderDate)}<div className="hint">{o.orderNo}</div></td>
        <td>
          {o.packageName && <strong>{o.packageName}: </strong>}
          {o.reports.map((r) => r.reportName).join(', ')}
          {o.referredBy && <div className="hint">by {o.referredBy}</div>}
        </td>
        <td>
          <span className={`badge ${ready ? (flagged > 0 ? 'lab-bad' : 'lab-good') : 'lab-wait'}`}>{LAB_STATUS[o.status]}</span>
          {flagged > 0 && <div className="hint lab-flag">{flagged} out of range</div>}
          {ready && !o.resultsSeenOn && <div className="hint">New</div>}
        </td>
        <td>
          {money(o.finalAmount)}
          <div className="hint">{o.dentalCaseId ? (caseName ?? 'On a dental case') : o.admissionId ? 'On the IP bill' : 'Paid at the lab'}</div>
        </td>
        <td><div className="row-actions">
          {ready && <button type="button" onClick={onToggle}>{expanded ? 'Hide' : 'Results'}</button>}
          {ready && <button type="button" className="ghost" onClick={onPrint}>Print</button>}
          {o.status === 'Ordered' && o.dentalCaseId && <button type="button" className="ghost" onClick={onCancel}>Cancel</button>}
        </div></td>
      </tr>
      {expanded && ready && (
        <tr className="lab-results-row">
          <td colSpan={5}>
            {o.reports.map((r) => (
              <LabResultBlock
                key={r.id}
                test={{
                  name: r.reportName,
                  notReported: false,
                  results: r.results.map((x) => ({
                    analyte: x.analyteName, value: x.resultValue, units: x.units, range: x.referenceRangeDisplay, flag: x.flag,
                  })),
                  summary: r.notes ?? null,
                }}
              />
            ))}
          </td>
        </tr>
      )}
    </>
  );
}

function LabOrderForm({ patient, cases, doctors, onSaved, onClose }: {
  patient: PatientLookup;
  cases: DentalCase[];
  doctors: Doctor[];
  onSaved: (order: LabOrder) => Promise<void>;
  onClose: () => void;
}) {
  const openCases = cases.filter((c) => c.status === 'Planned' || c.status === 'InProgress');
  const [reports, setReports] = useState<LabReport[]>([]);
  const [panels, setPanels] = useState<LabPackageMaster[]>([]);
  const [panelReports, setPanelReports] = useState<string[]>([]);
  const [caseId, setCaseId] = useState(openCases[0]?.id ?? '');
  const [doctorId, setDoctorId] = useState(openCases[0]?.doctorId ?? '');
  const [panelId, setPanelId] = useState('');
  const [picked, setPicked] = useState<string[]>([]);
  const [remarks, setRemarks] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    void api.remembered<LabReport[]>('/api/lab/reports').then(setReports).catch(() => setError('Could not load the lab\'s tests.'));
    void api.remembered<LabPackageMaster[]>('/api/lab/packages').then(setPanels).catch(() => {
      // Panels are a shortcut; single tests still work without them.
    });
  }, []);

  const choosePanel = async (id: string) => {
    setPanelId(id);
    setPanelReports(id ? (await api.remembered<LabReport[]>(`/api/lab/packages/${id}/reports`)).map((r) => r.id) : []);
  };

  const panel = panels.find((p) => p.id === panelId) ?? null;
  const extra = picked.filter((id) => !panelReports.includes(id));
  const total = useMemo(
    () => (panel ? panel.packagePrice : 0) + extra.reduce((sum, id) => sum + (reports.find((r) => r.id === id)?.price ?? 0), 0),
    [panel, extra, reports],
  );

  /** Choosing a test from the list puts it on the order as a row straight away. */
  const add = (id: string) => {
    if (!id || picked.includes(id) || panelReports.includes(id)) return;
    setPicked([...picked, id]);
  };
  const reportOf = (id: string) => reports.find((r) => r.id === id);

  const save = async () => {
    if (!caseId) { setError('Choose the case to bill the tests on.'); return; }
    if (!panelId && picked.length === 0) { setError('Choose a panel or at least one test.'); return; }
    setBusy(true);
    setError(null);
    try {
      const order = await api.post<LabOrder>('/api/dentist/lab-tests', {
        patientId: patient.id, caseId, doctorId: doctorId || null,
        reportIds: extra, packageId: panelId || null, remarks: remarks.trim() || null,
      });
      await onSaved(order);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not send the order.');
      setBusy(false);
    }
  };

  return (
    <section className="card">
      <h2>Order lab tests</h2>
      {error && <p className="auth-error">{error}</p>}
      {openCases.length === 0 && <p className="hint warn">The tests are billed on a case - open a case for this patient first.</p>}
      <div className="settings-form">
        <div className="settings-row">
          <label htmlFor="lt-case">Bill on case</label>
          <select id="lt-case" value={caseId} onChange={(e) => {
            setCaseId(e.target.value);
            const c = openCases.find((x) => x.id === e.target.value);
            if (c) setDoctorId(c.doctorId);
          }}>
            {openCases.length === 0 && <option value="">— no open case —</option>}
            {openCases.map((c) => <option key={c.id} value={c.id}>{caseLabel(c)}</option>)}
          </select>
          <p className="hint">The charge is a line on this case, paid with the case.</p>
        </div>
        <div className="settings-row">
          <label htmlFor="lt-doctor">Requested by</label>
          <select id="lt-doctor" value={doctorId} onChange={(e) => setDoctorId(e.target.value)}>
            {doctors.map((d) => <option key={d.id} value={d.id}>{d.name}</option>)}
          </select>
        </div>
      </div>

      <div className="entry-row lab-order-entry">
        <label className="field grow">
          <span className="field-label">Add a test</span>
          <select id="lt-test" value="" onChange={(e) => add(e.target.value)}>
            <option value="">Choose a test to add…</option>
            {reports.filter((r) => !picked.includes(r.id) && !panelReports.includes(r.id))
              .map((r) => <option key={r.id} value={r.id}>{r.name} — {money(r.price)}</option>)}
          </select>
        </label>
        <label className="field grow">
          <span className="field-label">Or a panel</span>
          <select id="lt-panel" value={panelId} onChange={(e) => void choosePanel(e.target.value)}>
            <option value="">{panels.length === 0 ? 'No panels set up - add lab packages in Masters' : '— none —'}</option>
            {panels.map((p) => <option key={p.id} value={p.id}>{p.name} — {money(p.packagePrice)}</option>)}
          </select>
        </label>
      </div>

      <table className="rc-3 lab-order-lines">
        <thead><tr><th>Test</th><th>Type</th><th>Price</th><th></th></tr></thead>
        <tbody>
          {panel && (
            <tr>
              <td>
                <strong>{panel.name}</strong> <span className="hint">(panel)</span>
                <div className="hint">{panelReports.map((id) => reportOf(id)?.name).filter(Boolean).join(', ')}</div>
              </td>
              <td>Panel of {panelReports.length}</td>
              <td>{money(panel.packagePrice)}</td>
              <td><button type="button" className="ghost" onClick={() => void choosePanel('')}>Remove</button></td>
            </tr>
          )}
          {extra.map((id) => (
            <tr key={id}>
              <td>{reportOf(id)?.name}</td>
              <td>{reportOf(id)?.category || '—'}</td>
              <td>{money(reportOf(id)?.price ?? 0)}</td>
              <td><button type="button" className="ghost" onClick={() => setPicked(picked.filter((x) => x !== id))}>Remove</button></td>
            </tr>
          ))}
          {!panel && extra.length === 0 && <tr><td colSpan={4} className="hint">No tests yet - choose a test or a panel above.</td></tr>}
        </tbody>
        <tfoot>
          <tr><td colSpan={2}><strong>Charge</strong> <span className="hint">added to the case</span></td><td><strong>{money(total)}</strong></td><td></td></tr>
        </tfoot>
      </table>
      <div className="settings-form lab-order-note">
        <div className="settings-row span-2">
          <label htmlFor="lt-notes">Note for the lab</label>
          <input id="lt-notes" value={remarks} onChange={(e) => setRemarks(e.target.value)} placeholder="e.g. before extraction 48, patient fasting" />
        </div>
      </div>
      <div className="settings-actions">
        <button type="button" disabled={busy || openCases.length === 0} onClick={() => void save()}>Send to lab</button>
        <button type="button" className="ghost" onClick={onClose}>Close</button>
      </div>
    </section>
  );
}
