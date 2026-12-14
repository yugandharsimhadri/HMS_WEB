import { useCallback, useEffect, useMemo, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { api, ApiError, openPdf } from '../api/client';
import type {
  LabAnalyte,
  LabOrder,
  LabOrderStatus,
  LabPackageConsultationStatus,
  LabPackageMaster,
  LabReport,
  LabResultType,
  PaymentMode,
  Patient,
} from '../api/types';
import { PatientPicker } from '../shell/PatientPicker';
import { ConcessionFields } from '../shell/ConcessionFields';
import { ShortcutHints } from '../shell/ShortcutHints';
import { useHotkey } from '../shell/hotkeys';
import { ChargeToIp } from '../inpatient/ChargeToIp';
import { useActiveAdmission } from '../inpatient/useActiveAdmission';
import { PatientEditorDialog } from '../opd/PatientEditorDialog';
import { usePatientSearch } from '../shell/usePatientSearch';
import { useLoad } from '../shell/useLoad';
import { ClearAndCancel } from '../shell/ClearAndCancel';
import { ReasonDialog } from '../shell/ReasonDialog';
import { BillSavedDialog } from '../shell/BillSavedDialog';
import { paidByLabel, type SavedBill } from '../shell/savedBill';

const PAYMENT_MODES: PaymentMode[] = ['Cash', 'Upi', 'Card'];

const STATUS_LABELS: Record<LabOrderStatus, string> = {
  Ordered: 'Ordered',
  SampleCollected: 'Sample collected',
  ResultEntered: 'Result entered',
  Verified: 'Verified',
  Completed: 'Completed',
};

/** One line on the order being built, before it is persisted. */
interface OrderLine {
  key: string;
  reportId: string;
  reportName: string;
  price: number;
}

/** One analyte's entry line, flattened across every report on the order so
 * the whole panel is entered in one pass. */
interface ResultRow {
  key: string;
  orderReportId: string;
  reportName: string;
  analyteId: string;
  analyteName: string;
  units: string;
  resultType: LabResultType;
  value: string;
  referenceRange: string;
  flag: string;
}

const money = (n: number) => `₹${n.toFixed(2)}`;

export function PathologyLabPage() {
  const navigate = useNavigate();
  // ── Patient ────────────────────────────────────────────────────────────
  const [patient, setPatient] = useState<Patient | null>(null);
  const [addingPatient, setAddingPatient] = useState(false);

  // ── Catalogues ─────────────────────────────────────────────────────────
  const [reports, setReports] = useState<LabReport[]>([]);
  const [packages, setPackages] = useState<LabPackageMaster[]>([]);

  // ── Orders ─────────────────────────────────────────────────────────────
  const [orders, setOrders] = useState<LabOrder[]>([]);
  const [selectedOrderId, setSelectedOrderId] = useState<string | null>(null);
  /** The ordered test the counter is about to cancel, or null. */
  const [cancelling, setCancelling] = useState<{ id: string; name: string } | null>(null);

  // ── New order builder ──────────────────────────────────────────────────
  const [lines, setLines] = useState<OrderLine[]>([]);
  const [reportToAdd, setReportToAdd] = useState('');
  const [packageToApply, setPackageToApply] = useState('');
  const [packageId, setPackageId] = useState<string | null>(null);
  const [referredBy, setReferredBy] = useState('');
  const [specimenId, setSpecimenId] = useState('');
  const [discount, setDiscount] = useState('0');
  const [concession, setConcession] = useState('0');
  const [concessionReason, setConcessionReason] = useState('');
  const [paymentMode, setPaymentMode] = useState<PaymentMode>('Cash');
  const [transactionNo, setTransactionNo] = useState('');
  const [chargeToIp, setChargeToIp] = useState(false);
  const admission = useActiveAdmission(patient?.id);
  const onIpBill = chargeToIp && admission !== null && !admission.hasFinalBill;
  const [remarks, setRemarks] = useState('');

  // ── Result entry ───────────────────────────────────────────────────────
  const [resultRows, setResultRows] = useState<ResultRow[]>([]);

  const [status, setStatus] = useState('');
  /** The order just saved, shown in the "Order saved" popup until it is closed. */
  const [savedBill, setSavedBill] = useState<SavedBill | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  // Derived from the live list, never a captured object.
  const selectedOrder = orders.find((o) => o.id === selectedOrderId) ?? null;

  useEffect(() => {
    void api.get<LabReport[]>('/api/lab/reports').then(setReports).catch(() => {
      // Optional enrichment: an empty list here costs a little typing, not
      // correctness, and no screen states anything about it being empty.
    });
    void api.get<LabPackageMaster[]>('/api/lab/packages').then(setPackages).catch(() => {
      // Optional enrichment: an empty list here costs a little typing, not
      // correctness, and no screen states anything about it being empty.
    });
  }, []);

  const loadOrders = useCallback(async (patientId: string) => {
    try {
      setOrders(await api.get<LabOrder[]>(`/api/lab/orders/by-patient/${patientId}`));
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not load the orders.');
    }
  }, []);

  const selectPatient = useCallback((p: Patient) => {
    setPatient(p);
    setError(null);
    setSelectedOrderId(null);
    setResultRows([]);
    void loadOrders(p.id);
  }, [loadOrders]);

  // One hook for the debounce, the fetch, the cancel and the single-match
  // rule - see usePatientSearch for why this stopped being written per page.
  const { search, setSearch, matches, reset: resetSearch } = usePatientSearch({
    onSingleMatch: selectPatient,
    enabled: !patient,
  });

  // ── Tests doctors asked for from their own screens ─────────────────────
  const [requested, setRequested] = useState<LabOrder[]>([]);
  const loadRequested = useCallback(async () => {
    try {
      setRequested(await api.get<LabOrder[]>('/api/lab/orders/requested'));
    } catch {
      setRequested([]);
    }
  }, []);
  useLoad(loadRequested);

  /** Opens a doctor's request: its patient, with the order picked for sample and results. */
  const openRequest = async (o: LabOrder) => {
    setError(null);
    try {
      const found = await api.get<Patient[]>(`/api/patients?term=${encodeURIComponent(o.patientNo)}`);
      const p = found.find((x) => x.id === o.patientId);
      if (!p) { setError(`Could not find ${o.patientName}.`); return; }
      selectPatient(p);
      resetSearch();
      setSelectedOrderId(o.id);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not open the request.');
    }
  };

  const changePatient = () => {
    setPatient(null);
    resetSearch();
    setOrders([]);
    setSelectedOrderId(null);
    setResultRows([]);
  };

  // ── Result entry rows ──────────────────────────────────────────────────

  /** Every analyte of every ordered report, flattened onto one list and
   * pre-filled with whatever has already been entered. */
  const loadResultRows = useCallback(async (orderId: string) => {
    try {
      const order = await api.get<LabOrder>(`/api/lab/orders/${orderId}`);
      const rows: ResultRow[] = [];

      for (const orderReport of order.reports) {
        if (!orderReport.reportId) continue;
        const analytes = await api.get<LabAnalyte[]>(`/api/lab/reports/${orderReport.reportId}/analytes`);

        for (const analyte of analytes) {
          const existing = orderReport.results.find((r) => r.analyteId === analyte.id);
          rows.push({
            key: `${orderReport.id}:${analyte.id}`,
            orderReportId: orderReport.id,
            reportName: orderReport.reportName,
            analyteId: analyte.id,
            analyteName: analyte.name,
            units: analyte.units,
            resultType: analyte.resultType,
            value: existing?.resultValue ?? '',
            referenceRange: existing?.referenceRangeDisplay ?? '',
            flag: existing?.flag ?? '',
          });
        }
      }

      setResultRows(rows);
    } catch {
      setResultRows([]);
    }
  }, []);

  // Nothing to load until an order is picked. Letting one go - changing
  // patient, or going back to the list - clears the rows where it happens,
  // next to the setSelectedOrderId(null) that causes it.
  const loadRowsForOrder = useCallback(
    () => (selectedOrderId ? loadResultRows(selectedOrderId) : undefined),
    [loadResultRows, selectedOrderId],
  );
  useLoad(loadRowsForOrder);

  // A package's consultation on the selected order: unused (and until when), or used on which visit.
  // Kept with the order it belongs to, so switching orders never shows the last one's.
  const [consult, setConsult] = useState<{ orderId: string; status: LabPackageConsultationStatus } | null>(null);
  const consultOrderId = selectedOrder?.packageIncludesConsultation ? selectedOrder.id : null;
  useEffect(() => {
    if (!consultOrderId) return;
    void api.get<LabPackageConsultationStatus>(`/api/lab/orders/${consultOrderId}/package-consultation`)
      .then((status) => setConsult({ orderId: consultOrderId, status }))
      .catch(() => { /* Optional: the order itself still shows. */ });
  }, [consultOrderId]);
  const consultStatus = consult && consult.orderId === consultOrderId ? consult.status : null;

  // ── Order builder ──────────────────────────────────────────────────────

  const total = useMemo(() => lines.reduce((sum, l) => sum + l.price, 0), [lines]);
  const appliedPackage = packages.find((p) => p.id === packageId) ?? null;
  const packageDiscount = Number(discount) || 0;
  const finalAmount = Math.max(0, total - packageDiscount - (Number(concession) || 0));

  const addReport = () => {
    const report = reports.find((r) => r.id === reportToAdd);
    if (!report) return;
    if (lines.some((l) => l.reportId === report.id)) {
      setError(`${report.name} is already on this order.`);
      return;
    }
    setLines((current) => [
      ...current,
      { key: crypto.randomUUID(), reportId: report.id, reportName: report.name, price: report.price },
    ]);
    setReportToAdd('');
    setError(null);
  };

  /**
   * Expands the package into one line per constituent report, each at its
   * own catalogue price, then discounts the order down to the package's
   * flat price. Not one opaque line: the printed report still shows what
   * each report is worth, and each report's analytes still have to be known
   * for result entry.
   */
  const G = 'Pathology Lab';

  const applyPackage = async () => {
    const pkg = packages.find((p) => p.id === packageToApply);
    if (!pkg) return;

    setError(null);
    try {
      const pkgReports = await api.get<LabReport[]>(`/api/lab/packages/${pkg.id}/reports`);
      if (pkgReports.length === 0) {
        setError('This package has no reports configured.');
        return;
      }

      setLines(pkgReports.map((r) => ({
        key: crypto.randomUUID(), reportId: r.id, reportName: r.name, price: r.price,
      })));
      setDiscount(String(Math.max(0, pkgReports.reduce((s, r) => s + r.price, 0) - pkg.packagePrice)));
      setPackageId(pkg.id);
      setPackageToApply('');
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not apply the package.');
    }
  };

  const newOrderForm = () => {
    setLines([]);
    setReportToAdd('');
    setPackageToApply('');
    setPackageId(null);
    setReferredBy('');
    setSpecimenId('');
    setDiscount('0');
    setConcession('0');
    setConcessionReason('');
    setPaymentMode('Cash');
    setTransactionNo('');
    setChargeToIp(false);
    setRemarks('');
    setError(null);
  };

  const saveOrder = async () => {
    setError(null);
    if (!patient) { setError('Select a patient first.'); return; }
    if (lines.length === 0) { setError('Add at least one report, or apply a package.'); return; }

    setBusy(true);
    try {
      const saved = await api.post<LabOrder>('/api/lab/orders', {
        id: null,
        patientId: patient.id,
        packageId,
        visitId: null,
        referredBy: referredBy.trim() || null,
        specimenId: specimenId.trim() || null,
        discount: packageDiscount,
        concession: Number(concession) || 0,
        concessionReason: (Number(concession) || 0) > 0 ? concessionReason.trim() : null,
        paymentMode,
        transactionNo: transactionNo.trim() || null,
        chargeToIp: onIpBill,
        remarks: remarks.trim() || null,
        lines: lines.map((l) => ({ reportId: l.reportId, reportName: l.reportName, price: l.price })),
      });

      // The "Order saved" popup: number, amount, and Print (the receipt) / New bill / Close.
      setStatus('');
      setSavedBill({
        billNo: saved.orderNo,
        amount: saved.finalAmount,
        paidBy: paidByLabel(saved.paymentMode, !!saved.admissionId),
        customer: patient.name,
        printPath: `/api/print/lab-receipt/${saved.id}`,
      });
      newOrderForm();
      await loadOrders(patient.id);
      setSelectedOrderId(saved.id);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not save the order.');
    } finally {
      setBusy(false);
    }
  };

  // ── Order actions ──────────────────────────────────────────────────────

  const run = async (fn: () => Promise<string>) => {
    setError(null);
    try {
      setStatus(await fn());
      if (patient) await loadOrders(patient.id);
      if (selectedOrderId) await loadResultRows(selectedOrderId);
      await loadRequested();
    } catch (err) {
      // Drop whatever the last action reported. Leaving it up puts "1 result(s)
      // saved." beside the error that says this one was not, which reads as
      // though the save half worked.
      setStatus('');
      setError(err instanceof ApiError ? err.message : 'That did not go through.');
    }
  };

  const markCollected = () => {
    if (!selectedOrder) return;
    void run(async () => {
      await api.post(`/api/lab/orders/${selectedOrder.id}/status`, { status: 'SampleCollected' });
      return 'Sample marked collected.';
    });
  };

  const saveResults = () => {
    if (!selectedOrder) return;
    const entered = resultRows.filter((r) => r.value.trim() !== '');
    if (entered.length === 0) {
      setError('Enter at least one result before saving.');
      return;
    }

    void run(async () => {
      const count = await api.post<number>(`/api/lab/orders/${selectedOrder.id}/results`, {
        results: entered.map((r) => ({
          orderReportId: r.orderReportId,
          analyteId: r.analyteId,
          analyteName: r.analyteName,
          units: r.units,
          resultValue: r.value,
          resultType: r.resultType,
        })),
      });
      return `${count} result(s) saved.`;
    });
  };

  const verify = () => {
    if (!selectedOrder) return;
    void run(async () => {
      await api.post(`/api/lab/orders/${selectedOrder.id}/verify`);
      return 'Order verified — the report can now be printed.';
    });
  };

  // The line stays on the order and prints under "Not reported"; its charge
  // comes off, and the server writes the audit entry.
  const cancelTest = async (reason: string) => {
    if (!selectedOrder || !cancelling) return;
    const { id, name } = cancelling;
    const off = await api.post<number>(`/api/lab/orders/${selectedOrder.id}/reports/${id}/cancel`, { reason });
    setCancelling(null);
    await run(async () => `${name} cancelled — ${money(off)} came off the order.`);
  };

  const printReport = async () => {
    if (!selectedOrder) return;
    setError(null);
    try {
      await openPdf(`/api/print/lab-report/${selectedOrder.id}`);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not open the report.');
    }
  };

  // The bill: printable at any status, since the money is taken at booking.
  const printReceipt = async () => {
    if (!selectedOrder) return;
    setError(null);
    try {
      await openPdf(`/api/print/lab-receipt/${selectedOrder.id}`);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not open the receipt.');
    }
  };

  const canPrint = selectedOrder?.status === 'Verified' || selectedOrder?.status === 'Completed';

  // Rows grouped by report, so the panel reads as panels rather than one
  // undifferentiated column of analytes.
  const groupedRows = useMemo(() => {
    // Keyed on the ordered line, not its name: a line can be cancelled, and
    // two lines could carry the same name.
    const groups = new Map<string, { reportName: string; rows: ResultRow[] }>();
    for (const row of resultRows) {
      const group = groups.get(row.orderReportId) ?? { reportName: row.reportName, rows: [] };
      group.rows.push(row);
      groups.set(row.orderReportId, group);
    }
    return [...groups.entries()].map(([orderReportId, group]) => ({ orderReportId, ...group }));
  }, [resultRows]);

  // Registered after the actions they call, so no binding refers to a
  // function declared further down the file.
  useHotkey('f2', 'Start a new order', G, () => newOrderForm());
  useHotkey('f7', 'Apply a package', G, () => { if (patient) void applyPackage(); });
  useHotkey('f4', 'Save the order', G, () => { if (patient) void saveOrder(); });
  useHotkey('f6', 'Mark sample collected', G, () => markCollected());
  useHotkey('f8', 'Save the results', G, () => saveResults());

  return (
    <div className="page">
      <div className="page-head">
        <div>
          <h1>Pathology Lab</h1>
          <p className="hint">{orders.length === 0 ? 'No orders for this patient' : `${orders.length} order(s)`}</p>
        </div>
      </div>

      <section className="card">
        {patient ? (
          <div className="counter-selected">
            <strong>{patient.name}</strong>
            <span className="hint"> · {patient.patientNo} · {patient.ageText} {patient.gender.charAt(0)}</span>
            <button type="button" className="ghost" onClick={changePatient}>Change patient</button>
          </div>
        ) : (
          <PatientPicker
            enterTakesFirst
            group={G}
            search={search}
            onSearchChange={setSearch}
            matches={matches}
            onPick={(p) => { selectPatient(p); resetSearch(); }}
            onNewPatient={() => setAddingPatient(true)}
          />
        )}
      </section>

      {error && <p className="auth-error">{error}</p>}
      {status && <p className="hint status-line">{status}</p>}

      {requested.length > 0 && (
        <section className="card">
          <h2>Waiting for the lab <span className="hint">· {requested.length}</span></h2>
          <table className="rc-4 lab-requests">
            <thead><tr><th>Ordered</th><th>Patient</th><th>Tests</th><th>From</th><th>Status</th></tr></thead>
            <tbody>
              {requested.map((o) => (
                <tr key={o.id} onClick={() => void openRequest(o)} className={selectedOrderId === o.id ? 'selected-row' : undefined}>
                  <td>{new Date(o.orderDate).toLocaleString('en-GB', { day: '2-digit', month: 'short', hour: '2-digit', minute: '2-digit' })}<div className="hint">{o.orderNo}</div></td>
                  <td>{o.patientName}<div className="hint">{o.patientNo}</div></td>
                  <td>{o.reports.map((r) => r.reportName).join(', ')}{o.remarks && <div className="hint">{o.remarks}</div>}</td>
                  <td>
                    {o.diagnosticBillId ? <>Diagnostics<div className="hint">{o.diagnosticBillNo} · paid there</div></>
                      : o.dentalCaseId ? <>Dentist<div className="hint">on the dental case</div></>
                      : 'Doctor'}
                    {o.referredBy && <div className="hint">{o.referredBy}</div>}
                  </td>
                  <td><span className="badge">{STATUS_LABELS[o.status]}</span></td>
                </tr>
              ))}
            </tbody>
          </table>
          <p className="hint">Already billed where they were ordered - nothing to collect at the counter. Click a row to collect the sample and enter results.</p>
        </section>
      )}

      <section className="card">
        <h2>New order</h2>

        <div className="entry-row">
          <label className="field grow">
            <span className="field-label">Report</span>
            <select value={reportToAdd} onChange={(e) => setReportToAdd(e.target.value)}>
              <option value="">Choose a report…</option>
              {reports.map((r) => <option key={r.id} value={r.id}>{r.name} — {money(r.price)}</option>)}
            </select>
          </label>
          <button type="button" className="primary" onClick={addReport}>Add report</button>

          <label className="field grow">
            <span className="field-label">Package <span className="field-note">F7</span></span>
            <select value={packageToApply} onChange={(e) => setPackageToApply(e.target.value)}>
              <option value="">Choose a package…</option>
              {packages.map((p) => <option key={p.id} value={p.id}>{p.name} — {money(p.packagePrice)}</option>)}
            </select>
          </label>
          <button type="button" onClick={() => void applyPackage()}>Apply package</button>
        </div>
        {packages.length === 0 && (
          <p className="hint">No lab packages set up yet — they arrive with the Masters module.</p>
        )}
        {appliedPackage?.includesConsultation && (
          <p className="hint">
            {appliedPackage.name} includes one doctor consultation. When the patient is booked into OPD
            later, it is used and no fee is charged{appliedPackage.validDays > 0 ? ` (within ${appliedPackage.validDays} days)` : ''}.
          </p>
        )}

        <table className="rc-2">
          <thead><tr><th>Report</th><th className="num">Price</th><th></th></tr></thead>
          <tbody>
            {lines.map((l) => (
              <tr key={l.key}>
                <td>{l.reportName}</td>
                <td className="num">{money(l.price)}</td>
                <td className="row-actions">
                  <button
                    type="button"
                    className="ghost"
                    onClick={() => setLines((c) => c.filter((x) => x.key !== l.key))}
                  >
                    Remove
                  </button>
                </td>
              </tr>
            ))}
            {lines.length === 0 && <tr><td colSpan={3}>Nothing on this order yet.</td></tr>}
          </tbody>
        </table>

        <div className="totals">
          <div><span>Total</span><span>{total.toFixed(2)}</span></div>
          {packageDiscount > 0 && (
            <div><span>Package discount</span><span>-{money(packageDiscount)}</span></div>
          )}
          <ConcessionFields
            bill="Lab"
            billAmount={Math.max(0, total - packageDiscount)}
            amount={concession}
            reason={concessionReason}
            onAmount={setConcession}
            onReason={setConcessionReason}
          />
          <div className="net"><span>Payable</span><span>{money(finalAmount)}</span></div>
        </div>

        <div className="settings-form">
          <div className="settings-row">
            <label>Referred by</label>
            <input value={referredBy} onChange={(e) => setReferredBy(e.target.value)} />
          </div>
          <div className="settings-row">
            <label>Specimen id</label>
            <input value={specimenId} onChange={(e) => setSpecimenId(e.target.value)} />
          </div>
          <ChargeToIp admission={admission} checked={chargeToIp} onChange={setChargeToIp} />
          {!onIpBill && (
          <div className="settings-row">
            <label>Mode</label>
            <select value={paymentMode} onChange={(e) => setPaymentMode(e.target.value as PaymentMode)}>
              {PAYMENT_MODES.map((m) => <option key={m} value={m}>{m}</option>)}
            </select>
          </div>
          )}
          {!onIpBill && (paymentMode === 'Upi' || paymentMode === 'Card') && (
            <div className="settings-row">
              <label>Reference no.</label>
              <input value={transactionNo} onChange={(e) => setTransactionNo(e.target.value)} />
            </div>
          )}
          <div className="settings-row span-2">
            <label>Remarks</label>
            <input value={remarks} onChange={(e) => setRemarks(e.target.value)} />
          </div>
        </div>

        <div className="settings-actions">
          <button type="button" disabled={busy} onClick={() => void saveOrder()}>Save order</button>
          <ClearAndCancel onClear={newOrderForm} onCancel={() => navigate(-1)} busy={busy} />
        </div>
      </section>

      <section className="card">
        <h2>Orders</h2>
        <table className="rc-4">
          <thead><tr><th>Order</th><th>Date</th><th>Reports</th><th>Amount</th><th>Status</th></tr></thead>
          <tbody>
            {orders.map((o) => (
              <tr
                key={o.id}
                onClick={() => setSelectedOrderId(o.id)}
                className={selectedOrderId === o.id ? 'selected-row' : undefined}
              >
                <td>{o.orderNo}</td>
                <td>{new Date(o.orderDate).toLocaleDateString()}</td>
                <td>{o.reports.length}</td>
                <td>
                  {money(o.finalAmount)}
                  {o.dentalCaseId && <div className="hint">On dental case</div>}
                  {o.diagnosticBillId && <div className="hint">Paid at Diagnostics, {o.diagnosticBillNo}</div>}
                </td>
                <td><span className="badge">{STATUS_LABELS[o.status]}</span></td>
              </tr>
            ))}
            {orders.length === 0 && <tr><td colSpan={5}>No orders for this patient.</td></tr>}
          </tbody>
        </table>
      </section>

      {selectedOrder && (
        <section className="card">
          <h2>
            Results — {selectedOrder.orderNo}
            <span className="hint"> · {STATUS_LABELS[selectedOrder.status]}</span>
          </h2>

          {consultStatus?.included && (
            <p className="hint">
              {selectedOrder.packageName ?? 'Package'} consultation
              {consultStatus.doctorName ? ` with ${consultStatus.doctorName}` : ''}:{' '}
              {consultStatus.usedOnVisit
                ? `used on visit ${consultStatus.usedOnVisit}${consultStatus.usedOn ? ` (${new Date(consultStatus.usedOn).toLocaleDateString('en-GB', { day: '2-digit', month: 'short', year: 'numeric' })})` : ''}.`
                : `not used yet${consultStatus.validUntil ? `, use by ${new Date(consultStatus.validUntil).toLocaleDateString('en-GB', { day: '2-digit', month: 'short', year: 'numeric' })}` : ''}. Book the patient in OPD and no fee is charged.`}
            </p>
          )}

          <div className="inline-form">
            <button type="button" onClick={markCollected}>Mark sample collected</button>
            <button type="button" className="primary" onClick={saveResults}>Save results</button>
            <button type="button" onClick={verify}>Verify</button>
            {/* Refused server-side too; disabled here so the reason is
                visible before the click rather than after it. */}
            <button type="button" className="ghost" disabled={!canPrint} onClick={() => void printReport()}>
              Print report
            </button>
            <button type="button" className="ghost" onClick={() => void printReceipt()}>
              Print receipt
            </button>
          </div>
          {!canPrint && (
            <p className="hint">The report prints once the order is verified.</p>
          )}

          {groupedRows.map(({ orderReportId, reportName, rows }) => {
            const line = selectedOrder.reports.find((r) => r.id === orderReportId);
            const cancelled = Boolean(line?.cancelledOn);
            const entered = rows.some((r) => r.value.trim() !== '');
            return (
            <div key={orderReportId} className="sub-card">
              <div className="sub-head">
                <h3 className="sub-heading">{reportName}</h3>
                {cancelled
                  ? <span className="badge">Not reported</span>
                  : !canPrint && (
                      <button
                        type="button"
                        className="ghost"
                        disabled={entered}
                        title={entered
                          ? 'Clear the results entered against this test before cancelling it.'
                          : 'The test was not reported — a bad sample, a failed run. Its charge comes off the order.'}
                        onClick={() => setCancelling({ id: orderReportId, name: reportName })}
                      >
                        Cancel test
                      </button>
                    )}
              </div>
              {cancelled && (
                <p className="hint">
                  Cancelled{line?.cancelReason ? `: ${line.cancelReason}` : ''}
                  {line?.cancelledBy ? ` — ${line.cancelledBy}` : ''}. Its charge came off the order, and it
                  prints under "Not reported".
                </p>
              )}
              <table>
                <thead>
                  <tr><th>Analyte</th><th>Result</th><th>Units</th><th>Reference range</th><th>Flag</th></tr>
                </thead>
                <tbody>
                  {rows.map((row) => (
                    <tr key={row.key}>
                      <td>{row.analyteName}</td>
                      <td>
                        <input
                          value={row.value}
                          // Deliberately not type="number": a real analyser
                          // reports "< 148" below its detection limit and
                          // "> 1000" above its range, and a number input will
                          // not hold the "<". The server takes a plain or a
                          // bounded number and refuses anything else, so the
                          // guard that type lost is kept where it counts.
                          type="text"
                          inputMode={row.resultType === 'Numeric' ? 'decimal' : 'text'}
                          title={row.resultType === 'Numeric'
                            ? 'A number, or "< 148" / "> 1000" when the analyser could not read past its limit'
                            : undefined}
                          disabled={cancelled}
                          onChange={(e) =>
                            setResultRows((current) =>
                              current.map((r) => (r.key === row.key ? { ...r, value: e.target.value } : r)))
                          }
                          style={{ width: '8rem' }}
                        />
                      </td>
                      <td>{row.units}</td>
                      {/* Both of these come back from the server after
                          saving — the range is matched to this patient's
                          gender and age, and the flag computed from it. */}
                      <td>{row.referenceRange || '—'}</td>
                      <td>
                        {row.flag && row.flag !== 'Normal'
                          ? <span className="badge">{row.flag}</span>
                          : row.flag ? '—' : ''}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            );
          })}

          {groupedRows.length === 0 && <p className="hint">This order has no analytes to enter.</p>}
        </section>
      )}

      <ShortcutHints keys={[['f2', 'new order'], ['f3', 'find patient'], ['f7', 'apply package'], ['f6', 'sample collected'], ['f4', 'save order'], ['f8', 'save results']]} />

      {addingPatient && (
        <PatientEditorDialog
          existing={null}
          onClose={() => setAddingPatient(false)}
          onSaved={(_message, saved) => {
            if (saved) selectPatient(saved);
            setAddingPatient(false);
          }}
        />
      )}

      {savedBill && (
        <BillSavedDialog
          bill={savedBill}
          heading="Order saved"
          // New bill = this screen's F2: a fresh order form, cursor on the patient search.
          onNewBill={() => {
            setSavedBill(null);
            newOrderForm();
            setTimeout(() => document.querySelector<HTMLInputElement>('.page input[placeholder]')?.focus(), 0);
          }}
          onClose={() => setSavedBill(null)}
        />
      )}

      {cancelling && (
        <ReasonDialog
          title="Cancel this test"
          question={selectedOrder?.diagnosticBillId
            ? `${cancelling.name} will not be reported, and the report lists it under "Not reported". It was paid at Diagnostics on ${selectedOrder.diagnosticBillNo}: the desk can now take it off that bill to refund it.`
            : `${cancelling.name} will not be reported. Its charge comes off the order, and the report lists it under "Not reported" so the patient can account for it.`}
          confirmLabel="Cancel the test"
          placeholder="Sample haemolysed, insufficient sample, failed run..."
          onConfirm={cancelTest}
          onClose={() => setCancelling(null)}
        />
      )}
    </div>
  );
}
