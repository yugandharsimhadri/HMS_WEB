import { useGeneralSettings } from '../settings/SettingsContext';
import { useCallback, useEffect, useRef, useState, type FormEvent } from 'react';
import { useNavigate } from 'react-router-dom';
import { api, ApiError, openPdf } from '../api/client';
import type {
  DiagnosticBill, GrowthMeasurement, Patient, PatientAdmission, Sale,
  VaccinationRecord, Visit,
} from '../api/types';
import { PatientEditorDialog } from '../opd/PatientEditorDialog';
import { useHotkey } from '../shell/hotkeys';
import { WhatsAppSendButton } from '../shell/WhatsAppSendButton';
import { ShortcutHints } from '../shell/ShortcutHints';
import { useLoad } from '../shell/useLoad';

/**
 * Patient register: search, everything on record behind each patient, and
 * reprinting any of it however long ago it was.
 *
 * "Everything" is the point of this screen — the desktop shows six histories
 * here, not two. A patient's diagnostic bills, doses given and growth
 * measurements belong to the person, not to the module that happened to
 * record them, and this is the one screen that reads the whole person.
 *
 * Booking still happens on the OPD screen — this is the record, not the queue.
 */
/** One empty array for every "not this patient" answer, so the lists below
 *  keep their identity between renders. */
const NONE: never[] = [];

/**
 * A list that belongs to one patient.
 *
 * It reads as empty for any other patient, so a panel waiting on a slow
 * request never shows the last patient's rows under this one's name, and
 * nothing has to be cleared when the selection changes.
 */
function usePatientList<T>(patientId: string) {
  const [state, setState] = useState<{ id: string; rows: T[] }>({ id: '', rows: [] });
  const rows: T[] = state.id === patientId ? state.rows : NONE;
  const load = useCallback((id: string, loaded: T[]) => setState({ id, rows: loaded }), []);
  return [rows, load] as const;
}

export function PatientsPage() {
  const [search, setSearch] = useState('');
  const [patients, setPatients] = useState<Patient[]>([]);
  const [selected, setSelected] = useState<Patient | null>(null);

  // Each of these belongs to one patient, so each reads as empty for anybody
  // else. Clearing them in an effect instead meant the panel showed the
  // previous patient's visits and bills until the new patient's arrived -
  // under the new patient's name.
  const selectedId = selected?.id ?? '';
  const [history, setHistory] = usePatientList<Visit>(selectedId);
  const [bills, setBills] = usePatientList<Sale>(selectedId);
  const [diagnosticBills, setDiagnosticBills] = usePatientList<DiagnosticBill>(selectedId);
  const [vaccinations, setVaccinations] = usePatientList<VaccinationRecord>(selectedId);
  const [growth, setGrowth] = usePatientList<GrowthMeasurement>(selectedId);
  const [stays, setStays] = usePatientList<PatientAdmission>(selectedId);
  const navigate = useNavigate();
  const general = useGeneralSettings();

  const [editing, setEditing] = useState<Patient | null | undefined>(undefined);
  const [status, setStatus] = useState('');
  const [error, setError] = useState<string | null>(null);

  const searchRef = useRef<HTMLInputElement>(null);

  const G = 'Patients';
  useHotkey('f2', 'Add a patient', G, () => setEditing(null));
  useHotkey('f3', 'Find a patient', G, () => {
    searchRef.current?.focus();
    searchRef.current?.select();
  }, { whileTyping: true });

  /** Which search is the latest: a slow answer to "ra" must not land over the answer to "ram". */
  const searchSeq = useRef(0);
  const typingTimer = useRef<ReturnType<typeof setTimeout> | null>(null);

  const find = useCallback(async (term: string, keepId?: string) => {
    const mine = ++searchSeq.current;
    try {
      const found = await api.get<Patient[]>(`/api/patients?term=${encodeURIComponent(term)}&take=200`);
      if (mine !== searchSeq.current) return;
      setPatients(found);
      if (keepId) setSelected(found.find((p) => p.id === keepId) ?? null);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not load the register.');
    }
  }, []);

  /** Everything, which is what the screen opens on: its own function so the
   *  hook below has something stable to depend on. */
  const findAll = useCallback(() => find(''), [find]);
  useLoad(findAll);

  useEffect(() => {
    const id = selectedId;
    if (!id) return;

    void api.get<Visit[]>(`/api/visits/by-patient/${id}`).then((r) => setHistory(id, r)).catch(() => {
      // Optional enrichment: an empty list here costs a little typing, not
      // correctness, and no screen states anything about it being empty.
    });
    void api.get<Sale[]>(`/api/pharmacy/sales/by-patient/${id}`)
      .then((r) => setBills(id, r)).catch(() => setBills(id, []));
    void api.get<DiagnosticBill[]>(`/api/diagnostics/bills/by-patient/${id}`)
      .then((r) => setDiagnosticBills(id, r)).catch(() => setDiagnosticBills(id, []));
    void api.get<VaccinationRecord[]>(`/api/pediatrics/patients/${id}/vaccinations`)
      .then((r) => setVaccinations(id, r)).catch(() => setVaccinations(id, []));
    void api.get<GrowthMeasurement[]>(`/api/pediatrics/patients/${id}/growth`)
      .then((r) => setGrowth(id, r)).catch(() => setGrowth(id, []));
    if (general?.inpatientEnabled) {
      void api.get<PatientAdmission[]>(`/api/inpatient/by-patient/${id}`)
        .then((r) => setStays(id, r)).catch(() => setStays(id, []));
    }
    // Keyed on the id rather than the patient object, so re-reading the
    // register does not refetch all six lists for the same person.
  }, [selectedId, general?.inpatientEnabled, setHistory, setBills,
      setDiagnosticBills, setVaccinations, setGrowth, setStays]);

  const onSearch = (e: FormEvent) => {
    e.preventDefault();
    if (typingTimer.current) clearTimeout(typingTimer.current);
    void find(search, selected?.id);
  };

  /** The register narrows as a name or number is typed - Enter is no longer needed. */
  const onType = (term: string) => {
    setSearch(term);
    if (typingTimer.current) clearTimeout(typingTimer.current);
    typingTimer.current = setTimeout(() => void find(term, selected?.id), 300);
  };

  const print = async (path: string, unavailable: string) => {
    setError(null);
    try {
      await openPdf(path);
    } catch (err) {
      setStatus(err instanceof ApiError && err.status === 400 ? unavailable : String(err));
    }
  };

  return (
    <div className="page wide">
      <div className="page-head">
        <div>
          <h1>Patients</h1>
          <p className="hint">{patients.length} patient(s) listed</p>
        </div>
        <div className="inline-form">
          <form className="inline-form" onSubmit={onSearch}>
            <input
              ref={searchRef}
              placeholder="Name, phone or patient no."
              value={search}
              onChange={(e) => onType(e.target.value)}
            />
            <button type="submit" className="ghost">Search</button>
          </form>
          <button type="button" disabled={!selected} onClick={() => selected && setEditing(selected)}>
            Edit
          </button>
          <button type="button" className="primary" onClick={() => setEditing(null)}>+ New patient</button>
        </div>
      </div>

      {error && <p className="auth-error">{error}</p>}
      {status && <p className="hint status-line">{status}</p>}

      <div className="queue-columns">
        <section className="card">
          <h2>Register</h2>
          <table>
            <thead><tr><th>Patient no.</th><th>Name</th><th>Age/Sex</th><th>Phone</th></tr></thead>
            <tbody>
              {patients.map((p) => (
                <tr
                  key={p.id}
                  onClick={() => setSelected(p)}
                  className={selected?.id === p.id ? 'selected-row' : undefined}
                >
                  <td>{p.patientNo}</td>
                  <td>
                    {p.name}
                    {p.allergies && <div className="hint">Allergies: {p.allergies}</div>}
                  </td>
                  <td>{p.ageText} {p.gender.charAt(0)}</td>
                  <td>
                    {p.phone}
                    {p.alternatePhone && <div className="hint">Alt: {p.alternatePhone}</div>}
                  </td>
                </tr>
              ))}
              {patients.length === 0 && <tr><td colSpan={4}>Nobody matches.</td></tr>}
            </tbody>
          </table>
        </section>

        <section className="card">
          <h2>History {selected && <span className="hint">· {selected.name}</span>}</h2>

          {!selected ? (
            <p className="hint">Pick a patient to see their visits and bills.</p>
          ) : (
            <>
              <h3 className="sub-heading">Visits</h3>
              <table className="rc-4">
                <thead><tr><th>Visit</th><th>When</th><th>Doctor</th><th>Fee</th><th>Reprint</th></tr></thead>
                <tbody>
                  {history.map((v) => (
                    <tr key={v.id}>
                      <td>{v.visitNo}</td>
                      <td>{new Date(v.scheduledOn).toLocaleDateString()}</td>
                      <td>{v.doctor?.name ?? ''}</td>
                      <td className="num">{(v.feePaid ? v.feeNet : v.fee).toFixed(2)}{v.isReview ? ' (review)' : v.isPackageConsultation ? ' (package)' : v.feePaid ? ' (paid)' : ''}</td>
                      <td className="row-actions">
                        <button
                          type="button"
                          className="ghost"
                          onClick={() => print(`/api/print/prescription/${v.id}`, `Visit ${v.visitNo} has no prescription recorded.`)}
                        >
                          Rx
                        </button>
                        <WhatsAppSendButton kind="Prescription" id={v.id} label="WhatsApp Rx" />
                        {v.feeSettled && (
                          <button
                            type="button"
                            className="ghost"
                            onClick={() => print(`/api/print/receipt/${v.id}?reprint=true`, 'No receipt recorded.')}
                          >
                            {v.feePaid ? 'Receipt' : 'Slip'}
                          </button>
                        )}
                        {v.feeSettled && <WhatsAppSendButton kind="OpdReceipt" id={v.id} label={v.feePaid ? 'WhatsApp receipt' : 'WhatsApp slip'} />}
                      </td>
                    </tr>
                  ))}
                  {history.length === 0 && <tr><td colSpan={5}>No visits recorded.</td></tr>}
                </tbody>
              </table>

              {general?.inpatientEnabled && (
                <>
                  <h3 className="sub-heading">In-patient stays</h3>
                  <table className="rc-6">
                    <thead><tr><th>IP no.</th><th>Admitted</th><th>Discharged</th><th>Doctor</th><th>Bill</th><th>Balance</th></tr></thead>
                    <tbody>
                      {stays.map((s) => (
                        <tr key={s.id} className="clickable" onClick={() => navigate(`/ip/${s.id}`)}>
                          <td>{s.ipNo}</td>
                          <td>{new Date(s.admittedOn).toLocaleDateString()}</td>
                          <td>{s.dischargedOn ? new Date(s.dischargedOn).toLocaleDateString() : <span className="badge">In · {s.bedNo}</span>}</td>
                          <td>{s.doctorName}</td>
                          <td>{s.net.toFixed(2)}</td>
                          <td className={s.balance > 0 ? 'ip-due' : s.balance < 0 ? 'ip-credit' : ''}>
                            {s.balance === 0 ? '—' : s.balance > 0 ? s.balance.toFixed(2) : `${(-s.balance).toFixed(2)} cr`}
                          </td>
                        </tr>
                      ))}
                      {stays.length === 0 && <tr><td colSpan={6}>Never admitted.</td></tr>}
                    </tbody>
                  </table>
                </>
              )}

              <h3 className="sub-heading">Medicine bills</h3>
              <table className="rc-3">
                <thead><tr><th>Bill</th><th>When</th><th>Net</th><th>Reprint</th></tr></thead>
                <tbody>
                  {bills.map((b) => (
                    <tr key={b.id}>
                      <td>{b.billNo}</td>
                      <td>{new Date(b.billDate).toLocaleDateString()}</td>
                      <td>{b.netAmount.toFixed(2)}</td>
                      <td>
                        <button
                          type="button"
                          className="ghost"
                          onClick={() => print(`/api/print/bill/${b.id}?reprint=true`, 'Bill not found.')}
                        >
                          Bill
                        </button>
                        <WhatsAppSendButton kind="PharmacyBill" id={b.id} label="WhatsApp" />
                      </td>
                    </tr>
                  ))}
                  {bills.length === 0 && <tr><td colSpan={4}>No medicine bills.</td></tr>}
                </tbody>
              </table>

              {/* The three histories that belong to the person rather than to
                  the module that recorded them. Each is hidden when its own
                  module has never been switched on, so a clinic that does not
                  run a lab or see children is not shown two empty tables. */}
              {general?.diagnosticsEnabled && (
                <>
                  <h3 className="sub-heading">Diagnostic bills</h3>
                  <table className="rc-4">
                    <thead><tr><th>Bill</th><th>When</th><th>Tests</th><th>Amount</th><th>Status</th><th>Reprint</th></tr></thead>
                    <tbody>
                      {diagnosticBills.map((b) => (
                        <tr key={b.id}>
                          <td>{b.billNo}</td>
                          <td>{new Date(b.billDate).toLocaleDateString()}</td>
                          <td>{b.items?.length ?? 0}</td>
                          <td>{b.finalAmount.toFixed(2)}</td>
                          <td><span className="badge">{b.status}</span></td>
                          <td>
                            <button
                              type="button"
                              className="ghost"
                              onClick={() => print(`/api/print/diagnostic-bill/${b.id}?reprint=true`, 'Bill not found.')}
                            >
                              Bill
                            </button>
                            <WhatsAppSendButton kind="DiagnosticBill" id={b.id} label="WhatsApp" />
                          </td>
                        </tr>
                      ))}
                      {diagnosticBills.length === 0 && <tr><td colSpan={6}>No diagnostic bills.</td></tr>}
                    </tbody>
                  </table>
                </>
              )}

              {general?.pediatricsEnabled && (
                <>
                  <h3 className="sub-heading">Vaccinations</h3>
                  <table>
                    <thead><tr><th>Given on</th><th>Vaccine</th><th>Dose</th><th>Batch</th><th>Site</th></tr></thead>
                    <tbody>
                      {[...vaccinations].sort((a, b) => b.givenOn.localeCompare(a.givenOn)).map((r) => (
                        <tr key={r.id}>
                          <td>{new Date(r.givenOn).toLocaleDateString()}</td>
                          <td>{r.vaccineName}</td>
                          <td>{r.doseNumber}</td>
                          <td>{r.batchNo ?? '—'}</td>
                          <td>{r.siteOfInjection ?? '—'}</td>
                        </tr>
                      ))}
                      {vaccinations.length === 0 && <tr><td colSpan={5}>No doses recorded.</td></tr>}
                    </tbody>
                  </table>

                  <h3 className="sub-heading">Growth</h3>
                  <table>
                    <thead>
                      <tr>
                        <th>Measured on</th><th>Age (days)</th><th>Weight (kg)</th>
                        <th>Height (cm)</th><th>Head circ. (cm)</th><th>BMI</th>
                      </tr>
                    </thead>
                    <tbody>
                      {[...growth].sort((a, b) => b.measuredOn.localeCompare(a.measuredOn)).map((g) => (
                        <tr key={g.id}>
                          <td>{new Date(g.measuredOn).toLocaleDateString()}</td>
                          <td>{g.ageDays}</td>
                          <td>{g.weightKg ?? '—'}</td>
                          <td>{g.heightCm ?? '—'}</td>
                          <td>{g.headCircumferenceCm ?? '—'}</td>
                          <td>{g.bmiValue ?? '—'}</td>
                        </tr>
                      ))}
                      {growth.length === 0 && <tr><td colSpan={6}>Nothing recorded.</td></tr>}
                    </tbody>
                  </table>
                </>
              )}
            </>
          )}
        </section>
      </div>

      <ShortcutHints keys={[['f2', 'new patient'], ['f3', 'find']]} />

      {editing !== undefined && (
        <PatientEditorDialog
          existing={editing}
          onClose={() => setEditing(undefined)}
          onSaved={async (message) => {
            setEditing(undefined);
            // Everything clears, the search included. Leaving the register
            // filtered to the patient just saved reads as "ready for the
            // next one" and is not.
            setSelected(null);
            setSearch('');
            await find('');
            setStatus(`${message} The register is clear for the next patient.`);
          }}
        />
      )}
    </div>
  );
}
