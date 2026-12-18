import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { api, ApiError, openPdf } from '../api/client';
import type {
  AnesthesiaTypeMaster,
  DentalCase,
  DentalCaseStatus,
  DentalPackageMaster,
  DentalPayment,
  DentalReplacementMaster,
  DentalToothCondition,
  DentalToothRecord,
  DentalWorkspace,
  Doctor,
  LabOrder,
  MedicalHistory,
  PaymentMode,
  PatientLookup,
  Procedure,
} from '../api/types';
import { PatientPicker } from '../shell/PatientPicker';
import { ConcessionFields } from '../shell/ConcessionFields';
import { useConcession } from '../shell/concessionLimit';
import { WhatsAppSendButton } from '../shell/WhatsAppSendButton';
import { ShortcutHints } from '../shell/ShortcutHints';
import { useHotkey } from '../shell/hotkeys';
import { useNavigate } from 'react-router-dom';
import { PatientEditorDialog } from '../opd/PatientEditorDialog';
import { useCarriedPatient } from '../shell/carriedPatient';
import { usePatientSearch } from '../shell/usePatientSearch';
import { useLoadedList } from '../shell/useLoadedList';
import { MedicalAlerts } from '../dental/MedicalAlerts';
import { ChartTab } from '../dental/ChartTab';
import { PlansTab } from '../dental/PlansTab';
import { LabWorkTab } from '../dental/LabWorkTab';
import { XraysTab } from '../dental/XraysTab';
import { LabTestsTab } from '../dental/LabTestsTab';
import { CancelWithTestsDialog } from '../dental/CancelWithTests';
import { newResults } from '../dental/labTests';
import { useGeneralSettings } from '../settings/SettingsContext';
import { CaseProcedureList, NewCaseCard } from '../dental/CaseProcedures';

const PAYMENT_MODES: PaymentMode[] = ['Cash', 'Upi', 'Card'];

const STATUS_LABELS: Record<DentalCaseStatus, string> = {
  Planned: 'Planned',
  InProgress: 'In progress',
  Completed: 'Completed',
  Cancelled: 'Cancelled',
};

type Tab = 'cases' | 'chart' | 'plans' | 'treatment' | 'payments' | 'xrays' | 'tests' | 'lab';

const TABS: { id: Tab; label: string }[] = [
  { id: 'cases', label: 'Cases' },
  { id: 'chart', label: 'Chart' },
  { id: 'plans', label: 'Plans' },
  { id: 'treatment', label: 'Treatment' },
  { id: 'payments', label: 'Payments' },
  { id: 'xrays', label: 'X-rays' },
  { id: 'tests', label: 'Lab tests' },
  { id: 'lab', label: 'Dental lab work' },
];

const money = (n: number) => `₹${n.toFixed(2)}`;

/** The parts of a patient's dental record, in the words for saying one did not load. */
const PARTS: Record<string, string> = {
  cases: 'the cases', chart: 'the tooth chart', medicalHistory: 'the medical alert', labTests: 'the lab tests',
};

export function DentistPage() {
  const navigate = useNavigate();
  const [tab, setTab] = useState<Tab>('cases');
  // Pathology tests are ordered from here only when the clinic runs its own lab.
  const labOn = useGeneralSettings()?.pathologyLabEnabled ?? false;

  // ── Patient ────────────────────────────────────────────────────────────
  const [patient, setPatient] = useState<PatientLookup | null>(null);
  const [addingPatient, setAddingPatient] = useState(false);

  // ── Catalogues ─────────────────────────────────────────────────────────
  // Loaded through useLoadedList so an empty list and a failed request stay
  // tellable apart. The empty states below say "none set up yet", which is a
  // statement about the clinic's data and must not be printed when the truth
  // is that the request did not arrive.
  const { items: procedures } = useLoadedList<Procedure>('/api/dentist/procedures');
  const { items: packages, failed: packagesFailed } = useLoadedList<DentalPackageMaster>('/api/dentist/packages');
  const { items: replacements, failed: replacementsFailed } = useLoadedList<DentalReplacementMaster>('/api/dentist/replacements');
  const { items: anesthesiaTypes, failed: anesthesiaFailed } = useLoadedList<AnesthesiaTypeMaster>('/api/dentist/anesthesia-types');
  const [doctors, setDoctors] = useState<Doctor[]>([]);

  // ── Cases ──────────────────────────────────────────────────────────────
  const [cases, setCases] = useState<DentalCase[]>([]);
  const [selectedCaseId, setSelectedCaseId] = useState<string | null>(null);

  const [medicalHistory, setMedicalHistory] = useState<MedicalHistory | null>(null);
  const [medicalConditions, setMedicalConditions] = useState<string[]>([]);

  // The tooth chart, loaded with the patient: the Chart tab shows it, and every teeth
  // picker colours the teeth by it.
  const [chart, setChart] = useState<DentalToothRecord[]>([]);
  const marks = useMemo(
    () => Object.fromEntries(chart.map((r) => [r.tooth, r.condition])) as Record<string, DentalToothCondition>,
    [chart],
  );

  // Sitting form
  const [workDone, setWorkDone] = useState('');
  const [anesthesiaTypeId, setAnesthesiaTypeId] = useState('');
  const [anesthesiaCost, setAnesthesiaCost] = useState('');
  const [nextSittingOn, setNextSittingOn] = useState('');
  const [nextSittingAt, setNextSittingAt] = useState('10:00');
  const [bookNext, setBookNext] = useState(true);

  // Replacement form
  const [replacementId, setReplacementId] = useState('');
  const [replacementQty, setReplacementQty] = useState('1');

  // Payment form
  const [amount, setAmount] = useState('');
  const [paymentMode, setPaymentMode] = useState<PaymentMode>('Cash');
  const [transactionNo, setTransactionNo] = useState('');

  const [status, setStatus] = useState('');
  const [error, setError] = useState<string | null>(null);
  // "Case marked completed." is a confirmation, not something still to do - it goes by itself.
  useEffect(() => {
    if (!status) return;
    const t = setTimeout(() => setStatus(''), 4000);
    return () => clearTimeout(t);
  }, [status]);

  // The case as it stands in the list right now — never a held object. The
  // same lesson Appointments recorded: a captured row goes stale the moment
  // the list behind it reloads.
  const selectedCase = cases.find((c) => c.id === selectedCaseId) ?? null;

  useEffect(() => {
    void api.remembered<Doctor[]>('/api/doctors').then(setDoctors).catch(() => {
      // Optional enrichment: an empty list here costs a little typing, not
      // correctness, and no screen states anything about it being empty.
    });
  }, []);

  const loadCases = useCallback(async (patientId: string) => {
    try {
      setCases(await api.get<DentalCase[]>(`/api/dentist/cases/by-patient/${patientId}`));
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not load the cases.');
    }
  }, []);

  const loadChart = useCallback(async (patientId: string) => {
    try {
      setChart(await api.get<DentalToothRecord[]>(`/api/dentist/patients/${patientId}/chart`));
    } catch {
      setChart([]);
    }
  }, []);

  // The patient's lab tests: the Lab tests tab, its "new" count, and the results beside the alert.
  const [labTests, setLabTests] = useState<LabOrder[]>([]);
  const loadLabTests = useCallback(async (patientId: string) => {
    try {
      setLabTests(await api.get<LabOrder[]>(`/api/dentist/patients/${patientId}/lab-tests`));
    } catch {
      setLabTests([]);
    }
  }, []);

  /** Whose record was asked for last: a slow answer about the previous patient is not theirs. */
  const openFor = useRef('');

  /** The whole record in one call - cases, chart, medical alert and lab tests. */
  const selectPatient = useCallback(async (p: PatientLookup) => {
    openFor.current = p.id;
    setPatient(p);
    setError(null);
    setSelectedCaseId(null);
    setCases([]);
    setChart([]);
    setMedicalHistory(null);
    setLabTests([]);
    try {
      const w = await api.get<DentalWorkspace>(`/api/dentist/patients/${p.id}/workspace`);
      if (openFor.current !== p.id) return;
      setCases(w.cases ?? []);
      setChart(w.chart ?? []);
      setMedicalHistory(w.medicalHistory);
      setMedicalConditions(w.medicalConditions);
      setLabTests(w.labTests ?? []);
      // The medical alert above all: its absence must never read as "nothing recorded".
      if (w.notLoaded.length > 0) setError(`Could not load ${w.notLoaded.map((n) => PARTS[n] ?? n).join(', ')}. Choose the patient again to retry.`);
    } catch (err) {
      if (openFor.current === p.id) setError(err instanceof ApiError ? err.message : 'Could not load the cases.');
    }
  }, []);
  useCarriedPatient(patient?.id ?? null, selectPatient);
  const reloadLabTests = useCallback(async () => { if (patient) await loadLabTests(patient.id); }, [patient, loadLabTests]);

  // One hook for the debounce, the fetch, the cancel and the single-match
  // rule - see usePatientSearch for why this stopped being written per page.
  // A whole phone or patient number chooses its one patient; part of a name never does,
  // and the list stays up for the desk to choose from - a click, or Enter for the first one.
  const { search, setSearch, matches, reset: resetSearch } = usePatientSearch({
    onSingleMatch: selectPatient,
    enabled: !patient,
  });

  /** A case belonging to the previous patient must not survive the switch. */
  const changePatient = () => {
    openFor.current = '';
    setPatient(null);
    setMedicalHistory(null);
    resetSearch();
    setCases([]);
    setChart([]);
    setLabTests([]);
    setSelectedCaseId(null);
  };

  const refreshKeepingSelection = async () => {
    if (patient) await loadCases(patient.id);
  };

  const run = async (fn: () => Promise<string>) => {
    setError(null);
    try {
      setStatus(await fn());
      await refreshKeepingSelection();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'That did not go through.');
    }
  };

  // Same meanings as the other counters where they apply. A dental case is
  // opened rather than billed, so F2 opens the case and F7 adds a sitting.
  const G = 'Dentist';

  // ── Actions ────────────────────────────────────────────────────────────

  /** By the case itself, not "the selected one": a status change must land on the case
   * whose button was pressed even if the selection moved a moment before. */
  const [cancelling, setCancelling] = useState<DentalCase | null>(null);
  const testsOn = (c: DentalCase) => labTests.filter((o) => o.dentalCaseId === c.id);
  const setCaseStatus = (target: DentalCase, next: DentalCaseStatus) => {
    // Cancelling asks why (for the audit log), and warns about lab tests on the case.
    if (next === 'Cancelled') { setCancelling(target); return; }
    void run(async () => {
      await api.post(`/api/dentist/cases/${target.id}/status`, { status: next });
      return next === 'Completed' ? 'Case marked completed.' : 'Case reopened.';
    });
  };
  /** Back to work: In progress once it has had a sitting, Planned before that. */
  const reopenCase = (target: DentalCase) =>
    setCaseStatus(target, target.sittings.length > 0 ? 'InProgress' : 'Planned');

  const addSitting = () => {
    if (!selectedCase) return;
    void run(async () => {
      const sitting = await api.post<{
        sittingNumber: number; appointmentNo: string | null; appointmentOn: string | null; appointmentNote: string | null;
      }>(
        `/api/dentist/cases/${selectedCase.id}/sittings`,
        {
          workDone: workDone.trim() || null,
          anesthesiaTypeId: anesthesiaTypeId || null,
          anesthesiaCost: anesthesiaCost === '' ? null : Number(anesthesiaCost),
          nextSittingOn: nextSittingOn ? `${nextSittingOn}T${nextSittingAt || '10:00'}:00` : null,
          bookAppointment: bookNext,
        },
      );
      setWorkDone('');
      setAnesthesiaTypeId('');
      setAnesthesiaCost('');
      setNextSittingOn('');
      // Said in full: whether the next sitting is now on the appointment book is the point.
      const next = sitting.appointmentNote
        ?? (sitting.appointmentOn
          ? `next sitting booked for ${new Date(sitting.appointmentOn).toLocaleString([], { dateStyle: 'medium', timeStyle: 'short' })} (${sitting.appointmentNo}).`
          : null);
      return next ? `Sitting ${sitting.sittingNumber} added - ${next}` : `Sitting ${sitting.sittingNumber} added.`;
    });
  };

  const addReplacement = () => {
    if (!selectedCase) return;
    if (!replacementId) { setError('Pick a replacement first.'); return; }

    void run(async () => {
      const added = await api.post<{ name: string; amount: number }>(
        `/api/dentist/cases/${selectedCase.id}/replacements`,
        { replacementId, quantity: Number(replacementQty) || 1 },
      );
      setReplacementId('');
      setReplacementQty('1');
      return `${added.name} added — ${money(added.amount)}.`;
    });
  };

  const recordPayment = (print: boolean) => {
    if (!selectedCase) return;
    void run(async () => {
      const payment = await api.post<DentalPayment>(
        `/api/dentist/cases/${selectedCase.id}/payments`,
        {
          amount: Number(amount) || 0,
          paymentMode,
          transactionNo: transactionNo.trim() || null,
        },
      );
      setAmount('');
      setTransactionNo('');
      if (print) await openPdf(`/api/print/dental-receipt/${payment.id}`);
      return `${payment.receiptNo} · ${money(payment.amount)} recorded.`;
    });
  };

  /** Choosing an anesthesia type pre-fills its default cost — still
   * editable, since a longer sitting can cost more. */
  const pickAnesthesia = (id: string) => {
    setAnesthesiaTypeId(id);
    const type = anesthesiaTypes.find((a) => a.id === id);
    if (type) setAnesthesiaCost(String(type.defaultCost));
  };

  const canWork = selectedCase !== null
    && selectedCase.status !== 'Completed'
    && selectedCase.status !== 'Cancelled';

  const printCaseSheet = () => {
    if (!selectedCase) return;
    void openPdf(`/api/print/dental-case/${selectedCase.id}`).catch(() => setError('Could not open the case sheet.'));
  };

  /** Shown at the top of Treatment and Payments so which case is active is
   * never lost switching tabs. */
  const caseStrip = selectedCase ? (
    <section className="card sub-card">
      <div className="counter-selected">
        <strong>{selectedCase.procedureName ?? selectedCase.packageName}</strong>
        <span className="hint">
          {selectedCase.toothNumber && ` · tooth ${selectedCase.toothNumber}`}
          {' · '}<span className="badge">{STATUS_LABELS[selectedCase.status]}</span>
          {selectedCase.concession > 0 && <>{' · concession '}{money(selectedCase.concession)}</>}
          {' · total '}{money(selectedCase.totalCost)}
          {' · paid '}{money(selectedCase.amountPaid)}
          {' · balance '}<strong>{money(selectedCase.balance)}</strong>
        </span>
        <button type="button" className="ghost" onClick={printCaseSheet}>
          Print case sheet
        </button>
        <button type="button" className="ghost" onClick={() => setTab('cases')}>Switch case</button>
      </div>
    </section>
  ) : (
    <p className="hint">Pick a case on the Cases tab first.</p>
  );

  // Registered after the actions they call, so no binding refers to a
  // function declared further down the file.
  useHotkey('f7', 'Add a sitting', G, () => { if (selectedCase) addSitting(); });

  return (
    <div className="page">
      <div className="page-head">
        <div>
          <h1>Dentist</h1>
          <p className="hint">{cases.length === 0 ? 'No cases for this patient' : `${cases.length} case(s)`}</p>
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
            group={G}
            search={search}
            onSearchChange={setSearch}
            matches={matches}
            onPick={(p) => { selectPatient(p); resetSearch(); }}
            enterTakesFirst
            onNewPatient={() => setAddingPatient(true)}
          />
        )}
      </section>

      {patient && (
        <MedicalAlerts
          // Its own key: the tab below is keyed by the same patient, beside it.
          key={`alerts-${patient.id}`}
          patient={patient}
          history={medicalHistory}
          conditions={medicalConditions}
          onHistory={setMedicalHistory}
          onStatus={setStatus}
          labTests={labOn ? labTests : null}
          onOrderTests={() => setTab('tests')}
        />
      )}

      <div className="tabs">
        {TABS.filter((t) => t.id !== 'tests' || labOn).map((t) => {
          const fresh = t.id === 'tests' ? newResults(labTests) : 0;
          return (
            <button key={t.id} type="button" className={tab === t.id ? 'tab active' : 'tab'} onClick={() => setTab(t.id)}>
              {t.label}{fresh > 0 && <span className="tab-count">{fresh} new</span>}
            </button>
          );
        })}
      </div>

      {error && <p className="auth-error">{error}</p>}
      {status && <p className="hint status-line">{status}</p>}

      {tab === 'cases' && (
        <>
          {/* The patient's cases come first - most visits are a sitting or a payment on a case
              already open - and opening a new one sits below them. */}
          <section className="card">
            <h2>Cases</h2>
            <table className="rc-5 rc-6 rc-7">
              <thead>
                <tr>
                  <th>Against</th><th>Tooth</th><th>Started</th><th>Status</th>
                  <th>Total</th><th>Paid</th><th>Balance</th>
                </tr>
              </thead>
              <tbody>
                {cases.map((c) => (
                  <tr
                    key={c.id}
                    tabIndex={0}
                    title="Click for this case's actions"
                    onClick={() => setSelectedCaseId(c.id)}
                    onKeyDown={(e) => { if (e.key === 'Enter') { e.preventDefault(); setSelectedCaseId(c.id); } }}
                    className={selectedCaseId === c.id ? 'case-row selected-row' : 'case-row'}
                  >
                    <td>
                      {c.procedureName ?? c.packageName}
                      {c.packageName && <div className="hint">package</div>}
                    </td>
                    <td>{c.toothNumber ?? '—'}</td>
                    <td>{new Date(c.startedOn).toLocaleDateString()}</td>
                    <td><span className="badge">{STATUS_LABELS[c.status]}</span></td>
                    <td>{money(c.totalCost)}</td>
                    <td>{money(c.amountPaid)}</td>
                    <td><strong>{money(c.balance)}</strong></td>
                  </tr>
                ))}
                {cases.length === 0 && (
                  <tr><td colSpan={7}>{patient ? 'No cases for this patient yet — open one below.' : 'Choose a patient to see their cases.'}</td></tr>
                )}
              </tbody>
            </table>
            {cases.length > 0 && !selectedCase && (
              <p className="hint">Click a case for its sittings, payments, case sheet, and to complete, cancel or reopen it.</p>
            )}
          </section>

          {/* Everything that can be done to the chosen case, in one place. */}
          {selectedCase && (
            <section className="card case-panel">
              <h2>
                {selectedCase.procedureName ?? selectedCase.packageName}
                {selectedCase.toothNumber && <span className="hint"> · tooth {selectedCase.toothNumber}</span>}
              </h2>
              <p className="hint">
                <span className="badge">{STATUS_LABELS[selectedCase.status]}</span>
                {' · started '}{new Date(selectedCase.startedOn).toLocaleDateString()}
                {selectedCase.completedOn && <>{' · completed '}{new Date(selectedCase.completedOn).toLocaleDateString()}</>}
                {' · '}{selectedCase.sittings.length} sitting(s)
                {' · total '}{money(selectedCase.totalCost)}
                {' · paid '}{money(selectedCase.amountPaid)}
                {' · balance '}<strong>{money(selectedCase.balance)}</strong>
              </p>
              <CaseProcedureList
                key={selectedCase.id}
                dentalCase={selectedCase}
                procedures={procedures}
                marks={marks}
                editable={canWork}
                labTests={testsOn(selectedCase)}
                onChanged={async (message) => { setError(null); setStatus(message); await refreshKeepingSelection(); await reloadLabTests(); }}
                onError={setError}
              />
              {!canWork && (
                <p className="hint">
                  This case is {STATUS_LABELS[selectedCase.status].toLowerCase()}
                  {selectedCase.cancelReason ? <> - <strong>{selectedCase.cancelReason}</strong>{selectedCase.cancelledOn ? ` (${new Date(selectedCase.cancelledOn).toLocaleDateString()})` : ''}</> : ''}.
                  {' '}Reopen it to add sittings{selectedCase.status === 'Cancelled' ? ' or take payments' : ''}.
                </p>
              )}
              <div className="settings-actions">
                {canWork ? (
                  <>
                    <button type="button" onClick={() => setTab('treatment')}>Add sitting</button>
                    <button type="button" className="ghost" onClick={() => setTab('payments')}>Payments</button>
                    <button type="button" className="ghost" onClick={printCaseSheet}>Print case sheet</button>
                    <button type="button" className="ghost" onClick={() => setCaseStatus(selectedCase, 'Completed')}>Complete case</button>
                    <button type="button" className="danger" onClick={() => setCaseStatus(selectedCase, 'Cancelled')}>Cancel case</button>
                  </>
                ) : (
                  <>
                    <button type="button" onClick={() => reopenCase(selectedCase)}>Reopen case</button>
                    <button type="button" className="ghost" onClick={() => setTab('treatment')}>Sittings</button>
                    <button type="button" className="ghost" onClick={() => setTab('payments')}>Payments</button>
                    <button type="button" className="ghost" onClick={printCaseSheet}>Print case sheet</button>
                  </>
                )}
                <button type="button" className="ghost" onClick={() => setSelectedCaseId(null)}>Close</button>
              </div>
            </section>
          )}

          <NewCaseCard
            patient={patient}
            doctors={doctors}
            procedures={procedures}
            packages={packages}
            packagesFailed={packagesFailed}
            marks={marks}
            onCancel={() => navigate(-1)}
            onOpened={async (opened) => {
              setError(null);
              setStatus(`Case opened: ${opened.procedureName ?? opened.packageName}, ${money(opened.baseCost)}.`);
              await refreshKeepingSelection();
              setSelectedCaseId(opened.id);
            }}
          />
        </>
      )}

      {tab === 'treatment' && (
        <>
          {caseStrip}

          {selectedCase && (
            <>
              <section className="card">
                <h2>Add a sitting</h2>
                {!canWork && (
                  <p className="hint">
                    This case is {STATUS_LABELS[selectedCase.status]} — no more sittings can be added.
                  </p>
                )}
                <div className="settings-form">
                  <div className="settings-row">
                    <label>Work done</label>
                    <input value={workDone} disabled={!canWork} onChange={(e) => setWorkDone(e.target.value)} />
                  </div>
                  <div className="settings-row">
                    <label>Anesthesia</label>
                    <select value={anesthesiaTypeId} disabled={!canWork} onChange={(e) => pickAnesthesia(e.target.value)}>
                      <option value="">None</option>
                      {anesthesiaTypes.map((a) => <option key={a.id} value={a.id}>{a.name}</option>)}
                    </select>
                    {anesthesiaTypes.length === 0 && (
                      <p className={anesthesiaFailed ? "hint warn" : "hint"}>{anesthesiaFailed ? "Anesthesia types could not be loaded." : "No anesthesia types set up yet — they arrive with the Masters module."}</p>
                    )}
                  </div>
                  <div className="settings-row">
                    <label>Anesthesia cost</label>
                    <input
                      type="number"
                      min={0}
                      step="0.01"
                      value={anesthesiaCost}
                      disabled={!canWork}
                      onChange={(e) => setAnesthesiaCost(e.target.value)}
                    />
                  </div>
                  <div className="settings-row">
                    <label>Next sitting on</label>
                    <div className="inline-form">
                      <input type="date" value={nextSittingOn} disabled={!canWork} onChange={(e) => setNextSittingOn(e.target.value)} />
                      <input type="time" value={nextSittingAt} disabled={!canWork || !nextSittingOn} onChange={(e) => setNextSittingAt(e.target.value)} aria-label="Next sitting time" />
                    </div>
                    {nextSittingOn && (
                      <label className="checkbox-label">
                        <input type="checkbox" checked={bookNext} disabled={!canWork} onChange={() => setBookNext(!bookNext)} />
                        <span>Book it as an appointment (shows under Appointments and gets the reminder)</span>
                      </label>
                    )}
                  </div>
                </div>
                <div className="settings-actions">
                  <button type="button" disabled={!canWork} onClick={addSitting}>Add sitting</button>
                </div>

                <table className="rc-5">
                  <thead><tr><th>#</th><th>Date</th><th>Work done</th><th>Anesthesia</th><th>Cost</th><th>Next on</th></tr></thead>
                  <tbody>
                    {selectedCase.sittings.map((s) => (
                      <tr key={s.id}>
                        <td>{s.sittingNumber}</td>
                        <td>{new Date(s.sittingDate).toLocaleDateString()}</td>
                        <td>{s.workDone ?? '—'}</td>
                        <td>{s.anesthesiaTypeName ?? '—'}</td>
                        <td>{s.anesthesiaCost != null ? money(s.anesthesiaCost) : '—'}</td>
                        <td>{s.nextSittingOn ? new Date(s.nextSittingOn).toLocaleDateString() : '—'}</td>
                      </tr>
                    ))}
                    {selectedCase.sittings.length === 0 && <tr><td colSpan={6}>No sittings yet.</td></tr>}
                  </tbody>
                </table>
              </section>

              <section className="card">
                <h2>Replacements</h2>
                <div className="inline-form">
                  <select value={replacementId} disabled={!canWork} onChange={(e) => setReplacementId(e.target.value)}>
                    <option value="">Replacement…</option>
                    {replacements.map((r) => <option key={r.id} value={r.id}>{r.name} — {money(r.unitCost)}</option>)}
                  </select>
                  <input
                    type="number"
                    min={1}
                    value={replacementQty}
                    disabled={!canWork}
                    onChange={(e) => setReplacementQty(e.target.value)}
                    style={{ width: '5rem' }}
                  />
                  <button type="button" disabled={!canWork} onClick={addReplacement}>Add</button>
                </div>
                {replacements.length === 0 && (
                  <p className={replacementsFailed ? "hint warn" : "hint"}>{replacementsFailed ? "Replacements could not be loaded." : "No replacements set up yet — they arrive with the Masters module."}</p>
                )}

                <table className="rc-2 rc-3 rc-4">
                  <thead><tr><th>Replacement</th><th>Unit cost</th><th>Qty</th><th>Amount</th></tr></thead>
                  <tbody>
                    {selectedCase.replacements.map((r) => (
                      <tr key={r.id}>
                        <td>{r.name}</td>
                        <td>{money(r.unitCost)}</td>
                        <td>{r.quantity}</td>
                        <td>{money(r.amount)}</td>
                      </tr>
                    ))}
                    {selectedCase.replacements.length === 0 && <tr><td colSpan={4}>No replacements yet.</td></tr>}
                  </tbody>
                </table>
              </section>
            </>
          )}
        </>
      )}

      {tab === 'payments' && (
        <>
          {caseStrip}

          {selectedCase && (
            <>
              <section className="card">
                <h2>Record a payment</h2>
                {selectedCase.status === 'Cancelled' && (
                  <p className="hint">This case is cancelled — no further payment can be taken against it.</p>
                )}
                <div className="settings-form">
                  <div className="settings-row">
                    <label>Amount</label>
                    <input
                      type="number"
                      min={0}
                      step="0.01"
                      value={amount}
                      disabled={selectedCase.status === 'Cancelled'}
                      onChange={(e) => setAmount(e.target.value)}
                    />
                    <p className="hint">Balance outstanding: {money(selectedCase.balance)}</p>
                  </div>
                  <div className="settings-row">
                    <label>Mode</label>
                    <select
                      value={paymentMode}
                      disabled={selectedCase.status === 'Cancelled'}
                      onChange={(e) => setPaymentMode(e.target.value as PaymentMode)}
                    >
                      {PAYMENT_MODES.map((m) => <option key={m} value={m}>{m}</option>)}
                    </select>
                  </div>
                  {(paymentMode === 'Upi' || paymentMode === 'Card') && (
                    <div className="settings-row">
                      <label>Reference no.</label>
                      <input
                        value={transactionNo}
                        disabled={selectedCase.status === 'Cancelled'}
                        onChange={(e) => setTransactionNo(e.target.value)}
                      />
                    </div>
                  )}
                </div>
                <div className="settings-actions">
                  <button
                    type="button"
                    disabled={selectedCase.status === 'Cancelled'}
                    onClick={() => recordPayment(false)}
                  >
                    Record payment
                  </button>
                  <button
                    type="button"
                    disabled={selectedCase.status === 'Cancelled'}
                    onClick={() => recordPayment(true)}
                  >
                    Record &amp; print
                  </button>
                </div>
              </section>

              <DentalConcessionCard
                key={`${selectedCase.id}-${selectedCase.concession}`}
                dentalCase={selectedCase}
                onSave={(amount, reason) => run(async () => {
                  await api.post(`/api/dentist/cases/${selectedCase.id}/concession`, { amount, reason });
                  return amount > 0 ? `Concession of ${money(amount)} set on the case.` : 'Concession removed.';
                })}
              />

              <section className="card">
                <h2>Payments</h2>
                <table className="rc-3">
                  <thead><tr><th>Receipt</th><th>Paid on</th><th>Amount</th><th>Mode</th><th></th></tr></thead>
                  <tbody>
                    {selectedCase.payments.map((p) => (
                      <tr key={p.id}>
                        <td>{p.receiptNo}</td>
                        <td>{new Date(p.paidOn).toLocaleString()}</td>
                        <td>{money(p.amount)}</td>
                        <td>{p.paymentMode}{p.transactionNo && <div className="hint">{p.transactionNo}</div>}</td>
                        <td className="row-actions">
                          <button
                            type="button"
                            className="ghost"
                            onClick={() => void openPdf(`/api/print/dental-receipt/${p.id}?reprint=true`)}
                          >
                            Reprint
                          </button>
                          <WhatsAppSendButton kind="DentalReceipt" id={p.id} label="WhatsApp" />
                        </td>
                      </tr>
                    ))}
                    {selectedCase.payments.length === 0 && <tr><td colSpan={5}>Nothing paid yet.</td></tr>}
                  </tbody>
                </table>
              </section>
            </>
          )}
        </>
      )}

      {(tab === 'chart' || tab === 'plans' || tab === 'xrays' || tab === 'tests' || tab === 'lab') && !patient && (
        <p className="hint">Choose a patient first.</p>
      )}

      {tab === 'chart' && patient && (
        <ChartTab
          key={patient.id}
          patient={patient}
          records={chart}
          onChanged={() => loadChart(patient.id)}
          onStatus={setStatus}
        />
      )}

      {tab === 'plans' && patient && (
        <PlansTab
          key={patient.id}
          patient={patient}
          doctors={doctors}
          procedures={procedures}
          marks={marks}
          onStatus={setStatus}
          onCasesOpened={async (opened) => {
            await refreshKeepingSelection();
            if (opened[0]) setSelectedCaseId(opened[0].id);
          }}
        />
      )}

      {tab === 'xrays' && patient && (
        <XraysTab
          key={patient.id}
          patient={patient}
          cases={cases}
          marks={marks}
          onStatus={setStatus}
          onCaseChanged={refreshKeepingSelection}
        />
      )}

      {tab === 'tests' && patient && labOn && (
        <LabTestsTab
          key={patient.id}
          patient={patient}
          cases={cases}
          doctors={doctors}
          orders={labTests}
          onReload={reloadLabTests}
          onStatus={setStatus}
          onCaseChanged={refreshKeepingSelection}
        />
      )}

      {tab === 'lab' && patient && (
        <LabWorkTab key={patient.id} patient={patient} cases={cases} marks={marks} onStatus={setStatus} />
      )}

      <ShortcutHints keys={[['f2', 'open case'], ['f3', 'find patient'], ['f7', 'add sitting']]} />

      {cancelling && (
        <CancelWithTestsDialog
          mode="case"
          title="Cancel case"
          question={`Cancel the case "${cancelling.procedureName ?? cancelling.packageName}"? It can be reopened later.`}
          confirmLabel="Cancel case"
          orders={testsOn(cancelling)}
          onClose={() => setCancelling(null)}
          onConfirm={async (reason) => {
            const target = cancelling;
            const done = await api.post<{ labTestsCancelled: number }>(`/api/dentist/cases/${target.id}/status`, { status: 'Cancelled', reason });
            setCancelling(null);
            setStatus(done.labTestsCancelled > 0 ? `Case cancelled, with ${done.labTestsCancelled} lab test order(s).` : 'Case cancelled.');
            await refreshKeepingSelection();
            await reloadLabTests();
          }}
        />
      )}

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
    </div>
  );
}

/**
 * The concession on a whole dental case: one amount off its cost, with a reason,
 * within the dental limit in Settings. Setting it again replaces it; 0 removes it.
 */
function DentalConcessionCard({ dentalCase, onSave }: {
  dentalCase: DentalCase;
  onSave: (amount: number, reason: string | null) => void;
}) {
  // A case with no concession starts with the clinic's default for dental cases, filled in but
  // not on the case until Set concession is pressed.
  const concession = useConcession('Dental', dentalCase.grossCost,
    { amount: dentalCase.concession, reason: dentalCase.concessionReason ?? null });
  const { amount, reason, value } = concession;
  const cancelled = dentalCase.status === 'Cancelled';

  return (
    <section className="card">
      <h2>Concession</h2>
      <div className="totals">
        <div><span>Case cost</span><span>{money(dentalCase.grossCost)}</span></div>
        <ConcessionFields
          bill="Dental"
          billAmount={dentalCase.grossCost}
          amount={amount}
          reason={reason}
          onAmount={concession.setAmount}
          onReason={concession.setReason}
          disabled={cancelled}
        />
        <div className="net"><span>Case total</span><span>{money(Math.max(0, dentalCase.grossCost - value))}</span></div>
      </div>
      {concession.fromDefault && !cancelled && (
        <p className="hint">The clinic's standard concession, filled in. It comes off the case once you press Set concession.</p>
      )}
      {dentalCase.concessionBy && dentalCase.concession > 0 && (
        <p className="hint">Given by {dentalCase.concessionBy}{dentalCase.concessionReason ? ` - ${dentalCase.concessionReason}` : ''}.</p>
      )}
      <div className="settings-actions">
        <button
          type="button"
          disabled={cancelled || value === dentalCase.concession}
          onClick={() => onSave(value, value > 0 ? reason.trim() || null : null)}
        >
          {value > 0 ? 'Set concession' : 'Remove concession'}
        </button>
      </div>
    </section>
  );
}
