import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { api, ApiError, openPdf } from '../api/client';
import type {
  DocumentTheme,
  LabOrder,
  LabOrderStatus,
  LabPackageConsultationStatus,
  LabPackageMaster,
  LabReport,
  LabResultRow,
  PaymentMode,
  Patient,
  PatientLookup,
} from '../api/types';
import { PatientPicker } from '../shell/PatientPicker';
import { ConcessionFields } from '../shell/ConcessionFields';
import { useConcession } from '../shell/concessionLimit';
import { ShortcutHints } from '../shell/ShortcutHints';
import { useHotkey } from '../shell/hotkeys';
import { ChargeToIp } from '../inpatient/ChargeToIp';
import { useActiveAdmission } from '../inpatient/useActiveAdmission';
import { PatientEditorDialog } from '../opd/PatientEditorDialog';
import { useCarriedPatient } from '../shell/carriedPatient';
import { usePatientSearch } from '../shell/usePatientSearch';
import { useLoad } from '../shell/useLoad';
import { ClearAndCancel } from '../shell/ClearAndCancel';
import { ReasonDialog } from '../shell/ReasonDialog';
import { BillSavedDialog } from '../shell/BillSavedDialog';
import { paidByLabel, type SavedBill } from '../shell/savedBill';
import { LabWorklist } from '../lab/LabWorklist';
import { ResultEntry } from '../lab/ResultEntry';
import { addToSummary } from '../lab/testSummary';
import { LabPrintDialog } from '../clinical/LabPrintDialog';
import { labReportPath, printChoiceOf } from '../clinical/labPrint';
import {
  groupTests, nextUnfinished, rowFrom, type ResultRow,
  type TestProgress,
} from '../lab/resultProgress';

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

const money = (n: number) => `₹${n.toFixed(2)}`;

export function PathologyLabPage() {
  const navigate = useNavigate();
  // ── Patient ────────────────────────────────────────────────────────────
  const [patient, setPatient] = useState<PatientLookup | null>(null);
  const [addingPatient, setAddingPatient] = useState(false);

  // ── Catalogues ─────────────────────────────────────────────────────────
  const [reports, setReports] = useState<LabReport[]>([]);
  const [packages, setPackages] = useState<LabPackageMaster[]>([]);

  // ── Orders ─────────────────────────────────────────────────────────────
  const [orders, setOrders] = useState<LabOrder[]>([]);
  const [selectedOrderId, setSelectedOrderId] = useState<string | null>(null);
  /** The ordered test the counter is about to cancel, or null. */
  const [cancelling, setCancelling] = useState<{ id: string; name: string } | null>(null);
  /** The print window is open, for the selected order. */
  const [choosingPrint, setChoosingPrint] = useState(false);
  /** The test being corrected after its report went out, awaiting a reason. */
  const [amending, setAmending] = useState<string | null>(null);
  /** Whether this print carries the clinic's letterhead. Null until the
   *  counter touches it, which means "whatever Settings says" - the server
   *  then decides, so the two cannot disagree. Flipping it covers the one
   *  print where the paper in the tray is not the usual. */
  const [printHeader, setPrintHeader] = useState<boolean | null>(null);
  /** The clinic's own Header setting, so the box starts ticked where they
   *  print a letterhead and clear where they do not. */
  const [clinicHeader, setClinicHeader] = useState(true);

  // ── New order builder ──────────────────────────────────────────────────
  const [lines, setLines] = useState<OrderLine[]>([]);
  const [reportToAdd, setReportToAdd] = useState('');
  const [packageToApply, setPackageToApply] = useState('');
  const [packageId, setPackageId] = useState<string | null>(null);
  const [referredBy, setReferredBy] = useState('');
  const [specimenId, setSpecimenId] = useState('');
  const [discount, setDiscount] = useState('0');
  const [paymentMode, setPaymentMode] = useState<PaymentMode>('Cash');
  const [transactionNo, setTransactionNo] = useState('');
  const [chargeToIp, setChargeToIp] = useState(false);
  const admission = useActiveAdmission(patient?.id);
  const onIpBill = chargeToIp && admission !== null && !admission.hasFinalBill;
  const [remarks, setRemarks] = useState('');

  // ── Result entry ───────────────────────────────────────────────────────
  const [resultRows, setResultRows] = useState<ResultRow[]>([]);
  /** The order those rows belong to. Until they are in, a test without rows is
   *  only not loaded yet - not one that has no analytes. */
  const [rowsFor, setRowsFor] = useState<string | null>(null);
  /** Summaries typed on this order, by ordered line; a test not here shows its saved one. */
  const [summaries, setSummaries] = useState<Record<string, string>>({});
  /** The last suggestion put in each box, so asking again replaces it. */
  const lastSuggestion = useRef<Record<string, string>>({});
  /** The test being entered. Null falls back to the first on the order. */
  const [activeTestId, setActiveTestId] = useState<string | null>(null);
  /** Stage 2 shows the order builder rather than this patient's orders. */
  const [creatingOrder, setCreatingOrder] = useState(false);
  /** Leaving an order with unsaved typing asks once before discarding it. */
  const [confirmedLeave, setConfirmedLeave] = useState(false);

  const [status, setStatus] = useState('');
  /** The order just saved, shown in the "Order saved" popup until it is closed. */
  const [savedBill, setSavedBill] = useState<SavedBill | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  // Derived from the live list, never a captured object.
  const selectedOrder = orders.find((o) => o.id === selectedOrderId) ?? null;

  useEffect(() => {
    void api.remembered<LabReport[]>('/api/lab/reports').then(setReports).catch(() => {
      // Optional enrichment: an empty list here costs a little typing, not
      // correctness, and no screen states anything about it being empty.
    });
    void api.remembered<LabPackageMaster[]>('/api/lab/packages').then(setPackages).catch(() => {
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

  const selectPatient = useCallback((p: PatientLookup) => {
    setPatient(p);
    setError(null);
    setSelectedOrderId(null);
    setResultRows([]);
    setSummaries({});
    void loadOrders(p.id);
  }, [loadOrders]);

  useCarriedPatient(patient?.id ?? null, selectPatient);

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

  // Only to start the Header tick where the clinic set it. A failure leaves
  // it ticked, which is the default a clinic that never opened the setting
  // prints with; the print itself still asks the server, not this.
  const loadHeaderDefault = useCallback(async () => {
    try {
      const theme = await api.remembered<DocumentTheme>('/api/settings/document-theme');
      setClinicHeader(theme.printLetterhead);
    } catch {
      setClinicHeader(true);
    }
  }, []);
  useLoad(loadHeaderDefault);

  /** Opens a doctor's request: its patient, with the order picked for sample and results. */
  const openRequest = async (o: LabOrder) => {
    setError(null);
    try {
      selectPatient(await api.get<Patient>(`/api/patients/${o.patientId}`));
      resetSearch();
      setSelectedOrderId(o.id);
    } catch (err) {
      setError(err instanceof ApiError && err.status === 404 ? `Could not find ${o.patientName}.`
        : err instanceof ApiError ? err.message : 'Could not open the request.');
    }
  };

  const changePatient = () => {
    setPatient(null);
    resetSearch();
    setOrders([]);
    setSelectedOrderId(null);
    setResultRows([]);
    setSummaries({});
    setActiveTestId(null);
    setCreatingOrder(false);
    setConfirmedLeave(false);
  };

  // ── Result entry rows ──────────────────────────────────────────────────

  /** Every analyte of every ordered report, flattened onto one list and
   * pre-filled with whatever has already been entered. */
  // One call for the whole screen. The server matches each reference range to
  // this patient and sends it whether or not a result has been saved, so the
  // range is on screen before anything is typed. This used to be a request per
  // panel - 27 of them on a big order - and the range column sat empty until
  // the save came back.
  const loadResultRows = useCallback(async (orderId: string) => {
    try {
      const rows = await api.get<LabResultRow[]>(`/api/lab/orders/${orderId}/result-rows`);
      setResultRows(rows.map(rowFrom));
      setRowsFor(orderId);
    } catch (err) {
      setResultRows([]);
      setRowsFor(null);
      setError(err instanceof ApiError ? err.message : 'Could not load the tests on this order.');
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
  const concession = useConcession('Lab', Math.max(0, total - packageDiscount));
  const finalAmount = Math.max(0, total - packageDiscount - concession.value);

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
      const pkgReports = await api.remembered<LabReport[]>(`/api/lab/packages/${pkg.id}/reports`);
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
    concession.reset();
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
        concession: concession.value,
        concessionReason: concession.value > 0 ? concession.reason.trim() : null,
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

  /**
   * Saves the test on screen and moves to the next one still wanting results.
   * One test, not the whole order: that is the unit the counter works in, and
   * a blank box now clears its stored result rather than being skipped.
   */
  const valuesOf = (test: TestProgress) => test.rows.map((r) => ({
    analyteId: r.analyteId,
    analyteName: r.analyteName,
    units: r.units,
    resultValue: r.value,
    resultType: r.resultType,
  }));

  /** A summary drafted by the server from the values on screen, for editing. */
  const suggestSummary = async () => {
    if (!selectedOrder || !activeTest) return;
    const test = activeTest;
    setError(null);
    try {
      const { text } = await api.post<{ text: string }>(
        `/api/lab/orders/${selectedOrder.id}/reports/${test.orderReportId}/summary-draft`,
        { results: valuesOf(test) });
      if (!text) {
        setStatus('These results give nothing to suggest. Type the summary.');
        return;
      }
      const replacing = lastSuggestion.current[test.orderReportId];
      lastSuggestion.current[test.orderReportId] = text;
      setSummaries((all) => ({
        ...all,
        [test.orderReportId]: addToSummary(all[test.orderReportId] ?? test.savedSummary, text, replacing),
      }));
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not suggest a summary.');
    }
  };

  const saveTest = (reason?: string) => {
    if (!selectedOrder || !activeTest) return;
    const test = activeTest;

    void run(async () => {
      const { saved, cleared, summaryChanged } = await api.post<{ saved: number; cleared: number; summaryChanged: boolean }>(
        `/api/lab/orders/${selectedOrder.id}/reports/${test.orderReportId}/results`,
        {
          results: valuesOf(test),
          summary: test.summary,
          // Only set when the report has already gone out: the server
          // requires it then, and logs the amendment with it.
          reason,
        });

      setSummaries((all) => ({ ...all, [test.orderReportId]: test.summary.trim() }));

      // Worked out before the reload, from the rows as just saved, so the
      // next test is chosen on what the operator actually entered.
      const after = groupTests(
        resultRows.map((r) => (r.orderReportId === test.orderReportId ? { ...r, savedValue: r.value } : r)),
        selectedOrder, summaries);
      const next = nextUnfinished(after, test.orderReportId);
      // A correction to a report already out stays where it is: there is no
      // next test to enter and nothing left to verify.
      setActiveTestId(releasedOrder ? test.orderReportId : next);

      // The server counts what moved, not what was sent - the screen posts
      // every analyte on the panel and most of them are blank, so "6 saved,
      // 16 cleared" was the shape of the request rather than of the work.
      const what = [
        saved > 0 ? `${saved} saved` : null,
        cleared > 0 ? `${cleared} cleared` : null,
        summaryChanged ? (test.summary.trim() ? 'summary saved' : 'summary cleared') : null,
      ].filter(Boolean).join(', ') || 'nothing changed';

      const head = `${test.reportName}: ${what}.`;

      if (releasedOrder) return `${head} Print the report again for the patient.`;
      if (next === null) return `${head} Every test is entered — verify when you are ready.`;
      // nextUnfinished stays on the test just saved when it is the only one
      // still wanting results; "On to" it would be nonsense.
      if (next === test.orderReportId) return `${head} Still the only test waiting for results.`;
      return `${head} On to ${after.find((t) => t.orderReportId === next)?.reportName ?? 'the next test'}.`;
    });
  };

  /**
   * Save, asking why first when the report has already been verified.
   *
   * A verified report is with the patient, so correcting it is an amendment
   * to a released record rather than ordinary data entry - the clinic's rule
   * for anything irreversible is a reason and an audit entry, and the server
   * refuses the save without one. Before verification this is just Save.
   */
  const saveOrAmend = () => {
    if (!activeTest || activeTest.notSetUp) return;
    if (releasedOrder) setAmending(activeTest.reportName);
    else saveTest();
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

  // More than one test with results: the window to tick which, and whether each starts a page.
  const printReport = async () => {
    if (!selectedOrder) return;
    setError(null);
    if (printChoiceOf(selectedOrder).tests.length > 1) {
      setChoosingPrint(true);
      return;
    }
    try {
      await openPdf(labReportPath(selectedOrder.id, { header: printHeader }));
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
  /** Its report has gone to the patient. Results can still be corrected, with
   *  a reason that is logged - they are no longer simply being entered. */
  const releasedOrder = canPrint;

  // The order's tests, each with its own progress - what the dropdown shows
  // and what "save and continue" walks through.
  const tests = useMemo(
    () => (selectedOrder && rowsFor === selectedOrder.id ? groupTests(resultRows, selectedOrder, summaries) : []),
    [resultRows, rowsFor, selectedOrder, summaries],
  );
  const activeTest = tests.find((t) => t.orderReportId === activeTestId) ?? tests[0] ?? null;
  const unsaved = tests.some((t) => t.dirty);

  // The stage the operator is on, read off what they have chosen rather than
  // held as its own state - there is nothing to keep in step that way.
  const stage = !patient ? 1 : !selectedOrderId ? 2 : 3;

  /** The builder leads when there is nothing to pick from yet. */
  const showBuilder = creatingOrder || orders.length === 0;

  const pickOrder = (orderId: string) => {
    setSelectedOrderId(orderId);
    setActiveTestId(null);
    setCreatingOrder(false);
  };

  /** Back to the order list, warning once if a test has unsaved typing. */
  const leaveOrder = () => {
    if (unsaved && !confirmedLeave) {
      setConfirmedLeave(true);
      setError('A test on this order has results typed but not saved. Leave again to discard them.');
      return;
    }
    setSelectedOrderId(null);
    setActiveTestId(null);
    setResultRows([]);
    setSummaries({});
    setConfirmedLeave(false);
    setError(null);
  };

  // Registered after the actions they call, so no binding refers to a
  // function declared further down the file.
  useHotkey('f2', 'Start a new order', G, () => newOrderForm());
  useHotkey('f7', 'Apply a package', G, () => { if (patient) void applyPackage(); });
  useHotkey('f4', 'Save the order', G, () => { if (patient) void saveOrder(); });
  useHotkey('f6', 'Mark sample collected', G, () => markCollected());
  useHotkey('f8', 'Save this test and continue', G, () => saveOrAmend());

  return (
    <div className="page">
      <div className="page-head">
        <div>
          <h1>Pathology Lab</h1>
          <p className="hint">
            {stage === 1 ? 'Pick up waiting work, or find a patient'
              : stage === 2 ? `${patient?.name} · ${orders.length === 0 ? 'no orders yet' : `${orders.length} order(s)`}`
              : `${selectedOrder?.orderNo} · ${orders.length} order(s) for ${patient?.name}`}
          </p>
        </div>
      </div>

      {/* The three steps of the counter's job, in the order they happen.
          Everything used to sit on the page at once, which left the operator
          to work out for themselves which part applied. A finished step walks
          back; one not reached yet does nothing. */}
      <ol className="flow-steps">
        <li className={stage === 1 ? 'on' : 'done'}>
          <button type="button" onClick={changePatient} disabled={stage === 1}>
            <span className="step-no">{stage > 1 ? '✓' : '1'}</span>
            <span className="step-text">Patient<small>{patient ? patient.name : 'pick from the list, or search'}</small></span>
          </button>
        </li>
        <li className={stage === 2 ? 'on' : stage > 2 ? 'done' : undefined}>
          <button type="button" onClick={leaveOrder} disabled={stage !== 3}>
            <span className="step-no">{stage > 2 ? '✓' : '2'}</span>
            <span className="step-text">Order<small>{selectedOrder ? selectedOrder.orderNo : stage === 2 ? 'choose one, or make a new one' : 'after the patient'}</small></span>
          </button>
        </li>
        <li className={stage === 3 ? 'on' : undefined}>
          <button type="button" disabled>
            <span className="step-no">3</span>
            <span className="step-text">Results<small>{stage === 3 && selectedOrder ? STATUS_LABELS[selectedOrder.status] : 'sample and results'}</small></span>
          </button>
        </li>
      </ol>

      {stage === 1 && (
        <LabWorklist orders={requested} statusLabels={STATUS_LABELS} onOpen={(o) => void openRequest(o)} />
      )}

      <section className="card lab-find">
        {!patient && <h2>{requested.length > 0 ? 'Or find a patient' : 'Find a patient'}</h2>}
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

      {stage === 2 && (showBuilder ? (
      <section className="card">
        <div className="sub-head">
          <h2>New order</h2>
          {orders.length > 0 && (
            <button type="button" className="ghost" onClick={() => setCreatingOrder(false)}>← Orders</button>
          )}
        </div>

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
            amount={concession.amount}
            reason={concession.reason}
            onAmount={concession.setAmount}
            onReason={concession.setReason}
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
      ) : (
      <section className="card">
        <div className="sub-head">
          <h2>Orders</h2>
          <button type="button" className="primary" onClick={() => { newOrderForm(); setCreatingOrder(true); }}>
            + New order <span className="field-note">F2</span>
          </button>
        </div>
        <table className="rc-4">
          <thead><tr><th>Order</th><th>Date</th><th>Reports</th><th>Amount</th><th>Status</th></tr></thead>
          <tbody>
            {orders.map((o) => (
              <tr
                key={o.id}
                onClick={() => pickOrder(o.id)}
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
      ))}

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

          <div className="inline-form lab-order-actions">
            <button type="button" className="ghost" onClick={leaveOrder}>← Orders</button>
            {/* Only while the sample is still to be taken: offered after it was, it read as a step left to do. */}
            {selectedOrder.status === 'Ordered' && (
              <button type="button" onClick={markCollected}>Mark sample collected</button>
            )}
            {!canPrint && <button type="button" onClick={verify}>Verify</button>}
            {/* Refused server-side too; disabled here so the reason is
                visible before the click rather than after it. */}
            <button type="button" className="ghost" disabled={!canPrint} onClick={() => void printReport()}
              title={canPrint ? undefined : 'The report prints once the order is verified.'}>
              Print report
            </button>
            <button type="button" className="ghost" onClick={() => void printReceipt()}>
              Print receipt
            </button>
            {canPrint && (
              <label className="checkbox-label" title="The clinic's name and logo at the top of the printed report, and the line at its foot. Untick it when the paper already has them.">
                <input
                  type="checkbox"
                  checked={printHeader ?? clinicHeader}
                  onChange={(e) => setPrintHeader(e.target.checked)}
                />
                Header
              </label>
            )}
            {!canPrint && <span className="hint">The report prints once the order is verified.</span>}
          </div>

          <ResultEntry
            order={selectedOrder}
            tests={tests}
            activeId={activeTest?.orderReportId ?? null}
            onPick={setActiveTestId}
            onChange={(key, value) =>
              setResultRows((current) => current.map((r) => (r.key === key ? { ...r, value } : r)))}
            onSave={saveOrAmend}
            onCancelTest={(id, name) => setCancelling({ id, name })}
            onReload={() => void loadResultRows(selectedOrder.id)}
            onSummaryChange={(id, text) => setSummaries((all) => ({ ...all, [id]: text }))}
            onSummaryAdd={(id, text) => setSummaries((all) => ({
              ...all,
              [id]: addToSummary(all[id] ?? tests.find((t) => t.orderReportId === id)?.savedSummary ?? '', text),
            }))}
            onSuggestSummary={() => void suggestSummary()}
            released={releasedOrder}
          />
        </section>
      )}

      <ShortcutHints keys={[['f2', 'new order'], ['f3', 'find patient'], ['f7', 'apply package'], ['f6', 'sample collected'], ['f4', 'save order'], ['f8', 'save this test']]} />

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

      {choosingPrint && selectedOrder && (
        <LabPrintDialog
          orderId={selectedOrder.id}
          orderNo={selectedOrder.orderNo}
          {...printChoiceOf(selectedOrder)}
          header={printHeader}
          onClose={() => setChoosingPrint(false)}
        />
      )}

      {amending && (
        <ReasonDialog
          title="Change a report that has gone out"
          question={`${amending} was already verified, so its report has been given to the patient. Say why it is being changed — it goes into the audit log with your name and the time, and the corrected report will need printing again.`}
          confirmLabel="Save the correction"
          placeholder="Result read off the wrong analyser tape, sample mixed up..."
          onConfirm={async (reason) => { setAmending(null); saveTest(reason); }}
          onClose={() => setAmending(null)}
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
