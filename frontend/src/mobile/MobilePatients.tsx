import { useCallback, useEffect, useRef, useState, type ReactNode } from 'react';
import { useSearchParams } from 'react-router-dom';
import { api, ApiError, openPdf } from '../api/client';
import type { Patient, PatientRecord } from '../api/types';
import { LabResults } from '../clinical/LabResults';
import { PatientEditorDialog } from '../opd/PatientEditorDialog';
import { useGeneralSettings } from '../settings/SettingsContext';
import { useLoad } from '../shell/useLoad';
import { WhatsAppSendButton } from '../shell/WhatsAppSendButton';

/**
 * The patient register on a phone: a search list, and one patient's record on its own screen.
 *
 * The chosen patient is in the address (`?patient=<id>`, the id only, as on the desktop), and
 * opening one adds a step to the history, so the phone's Back button returns to the list.
 * The record is the same single call as the desktop's (GET /api/patients/{id}/record), and the
 * server leaves out what this login may not see.
 */
export function MobilePatients() {
  const [params, setParams] = useSearchParams();
  const chosenId = params.get('patient');

  const [search, setSearch] = useState('');
  const [patients, setPatients] = useState<Patient[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [status, setStatus] = useState('');
  const [editing, setEditing] = useState<Patient | null | undefined>(undefined);

  /** Which search is the latest: a slow answer to "ra" must not land over the answer to "ram". */
  const seq = useRef(0);
  const timer = useRef<ReturnType<typeof setTimeout> | null>(null);
  const find = useCallback(async (term: string) => {
    const mine = ++seq.current;
    try {
      const found = await api.get<Patient[]>(`/api/patients?term=${encodeURIComponent(term)}&take=50`);
      if (mine === seq.current) { setPatients(found); setError(null); }
    } catch (err) {
      if (mine === seq.current) setError(err instanceof ApiError ? err.message : 'Could not load the register.');
    }
  }, []);
  const findAll = useCallback(() => find(''), [find]);
  useLoad(findAll);

  const onType = (term: string) => {
    setSearch(term);
    if (timer.current) clearTimeout(timer.current);
    timer.current = setTimeout(() => void find(term), 300);
  };

  const openPatient = (id: string) => setParams({ patient: id });
  const closePatient = () => {
    // Back to the list the way the phone's own Back button would go, when it came from there.
    if (window.history.state?.idx > 0) window.history.back();
    else setParams({}, { replace: true });
  };

  const saved = async (message: string, patient: Patient | null) => {
    setEditing(undefined);
    setStatus(message);
    await find(search);
    if (!patient) setParams({}, { replace: true });
  };

  return (
    <>
      {chosenId ? (
        <PatientRecordScreen
          key={chosenId}
          id={chosenId}
          fromList={patients.find((p) => p.id === chosenId) ?? null}
          onBack={closePatient}
          onEdit={(p) => setEditing(p)}
        />
      ) : (
        <div className="m-page">
          <header className="m-head">
            <div className="m-row">
              <h1>Patients</h1>
              <button type="button" className="primary" onClick={() => setEditing(null)}>+ New</button>
            </div>
            <input
              type="search"
              className="m-search"
              aria-label="Find a patient"
              placeholder="Name, phone or patient no."
              value={search}
              onChange={(e) => onType(e.target.value)}
              enterKeyHint="search"
            />
          </header>

          {error && <p className="auth-error" role="alert">{error}</p>}
          {status && <p className="hint status-line" role="status">{status}</p>}

          <section className="m-list" aria-label="Register">
            {patients.map((p) => (
              <button type="button" key={p.id} className="m-card" onClick={() => openPatient(p.id)}>
                <span className="m-row">
                  <strong className="m-name">{p.name}</strong>
                  <span className="m-sub">{p.patientNo}</span>
                </span>
                <span className="m-sub">{p.ageText} {p.gender.charAt(0)}{p.phone ? ` · ${p.phone}` : ''}</span>
                {p.allergies && <span className="m-allergy">Allergies: {p.allergies}</span>}
              </button>
            ))}
            {patients.length === 0 && <p className="m-empty">Nobody matches. Use + New to register them.</p>}
          </section>
        </div>
      )}

      {editing !== undefined && (
        <PatientEditorDialog existing={editing} onClose={() => setEditing(undefined)} onSaved={saved} />
      )}
    </>
  );
}

function PatientRecordScreen({ id, fromList, onBack, onEdit }: {
  id: string;
  fromList: Patient | null;
  onBack: () => void;
  onEdit: (patient: Patient) => void;
}) {
  const general = useGeneralSettings();
  const [fetched, setFetched] = useState<Patient | null>(null);
  const [record, setRecord] = useState<PatientRecord | null>(null);
  const [failed, setFailed] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const patient = fromList ?? fetched;

  // The record always; the patient's own row only when the address opened them directly.
  useEffect(() => {
    const controller = new AbortController();
    api.get<PatientRecord>(`/api/patients/${id}/record`, controller.signal)
      .then(setRecord)
      .catch(() => { if (!controller.signal.aborted) setFailed(true); });
    return () => controller.abort();
  }, [id]);
  const needsRow = !fromList;
  useEffect(() => {
    if (!needsRow) return;
    const controller = new AbortController();
    api.get<Patient>(`/api/patients/${id}`, controller.signal)
      .then(setFetched)
      .catch(() => { if (!controller.signal.aborted) setFailed(true); });
    return () => controller.abort();
  }, [id, needsRow]);

  const print = async (path: string, unavailable: string) => {
    setError(null);
    try {
      await openPdf(path);
    } catch (err) {
      setError(err instanceof ApiError && err.status === 400 ? unavailable : err instanceof ApiError ? err.message : String(err));
    }
  };

  const { visits, sales, diagnosticBills, vaccinations, stays, labResults } = record ?? {};

  return (
    <div className="m-page">
      <header className="m-head">
        <div className="m-row m-back-row">
          <button type="button" className="ghost m-back" onClick={onBack} aria-label="Back to the register">‹</button>
          <div className="m-grow">
            <h1>{patient?.name ?? 'Patient'}</h1>
            {patient && <p className="m-sub">{patient.patientNo} · {patient.ageText} {patient.gender.charAt(0)}{patient.phone ? ` · ${patient.phone}` : ''}</p>}
          </div>
        </div>
        {patient?.allergies && <p className="m-allergy">Allergies: {patient.allergies}</p>}
        {patient && (
          <div className="m-grid">
            {patient.phone && <a className="button" href={`tel:${patient.phone}`}>Call</a>}
            <button type="button" onClick={() => onEdit(patient)}>Edit details</button>
          </div>
        )}
      </header>

      {error && <p className="auth-error" role="alert">{error}</p>}
      {failed && <p className="auth-error" role="alert">Could not load this patient's record. Go back and open them again.</p>}
      {!record && !failed && <p className="m-empty">Loading…</p>}
      {record && record.notLoaded.length > 0 && (
        <p className="auth-error">Some of this record could not be loaded, so a list below may be missing rows.</p>
      )}

      {record && (
        <div className="m-list">
          <Section title="Visits" count={visits?.length ?? 0} open>
            {visits?.map((v) => (
              <div className="m-item" key={v.id}>
                <div className="m-row">
                  <strong>{new Date(v.scheduledOn).toLocaleDateString()}</strong>
                  <span className="m-sub">{v.visitNo}</span>
                </div>
                <div className="m-sub">
                  {v.doctor?.name ?? ''} · ₹{(v.feePaid ? v.feeNet : v.fee).toFixed(2)}
                  {v.isReview ? ' (review)' : v.isPackageConsultation ? ' (package)' : v.feePaid ? ' (paid)' : ''}
                  {v.complaint ? ` · ${v.complaint}` : ''}
                </div>
                <div className="m-actions">
                  <button type="button" onClick={() => void print(`/api/print/prescription/${v.id}`, `Visit ${v.visitNo} has no prescription recorded.`)}>Rx</button>
                  {v.feeSettled && (
                    <button type="button" onClick={() => void print(`/api/print/receipt/${v.id}?reprint=true`, 'No receipt recorded.')}>{v.feePaid ? 'Receipt' : 'Slip'}</button>
                  )}
                  <WhatsAppSendButton kind="Prescription" id={v.id} className="" label="WhatsApp Rx" />
                </div>
              </div>
            ))}
            {!visits?.length && <p className="m-empty">No visits recorded.</p>}
          </Section>

          {labResults && (
            <Section title="Lab results" count={labResults.length}>
              <div className="m-scroll-x"><LabResults orders={labResults} /></div>
            </Section>
          )}

          {sales && (
            <Section title="Medicine bills" count={sales.length}>
              {sales.map((b) => (
                <div className="m-item" key={b.id}>
                  <div className="m-row"><strong>{b.billNo}</strong><span>₹{b.netAmount.toFixed(2)}</span></div>
                  <div className="m-sub">{new Date(b.billDate).toLocaleDateString()}</div>
                  <div className="m-actions">
                    <button type="button" onClick={() => void print(`/api/print/bill/${b.id}?reprint=true`, 'Bill not found.')}>Bill</button>
                    <WhatsAppSendButton kind="PharmacyBill" id={b.id} className="" label="WhatsApp" />
                  </div>
                </div>
              ))}
              {sales.length === 0 && <p className="m-empty">No medicine bills.</p>}
            </Section>
          )}

          {general?.diagnosticsEnabled && diagnosticBills && (
            <Section title="Diagnostic bills" count={diagnosticBills.length}>
              {diagnosticBills.map((b) => (
                <div className="m-item" key={b.id}>
                  <div className="m-row"><strong>{b.billNo}</strong><span>₹{b.finalAmount.toFixed(2)}</span></div>
                  <div className="m-sub">{new Date(b.billDate).toLocaleDateString()} · {b.items?.length ?? 0} test(s) · {b.status}</div>
                  <div className="m-actions">
                    <button type="button" onClick={() => void print(`/api/print/diagnostic-bill/${b.id}?reprint=true`, 'Bill not found.')}>Bill</button>
                    <WhatsAppSendButton kind="DiagnosticBill" id={b.id} className="" label="WhatsApp" />
                  </div>
                </div>
              ))}
              {diagnosticBills.length === 0 && <p className="m-empty">No diagnostic bills.</p>}
            </Section>
          )}

          {general?.pediatricsEnabled && vaccinations && (
            <Section title="Vaccinations" count={vaccinations.length}>
              {[...vaccinations].sort((a, b) => b.givenOn.localeCompare(a.givenOn)).map((r) => (
                <div className="m-item" key={r.id}>
                  <div className="m-row"><strong>{r.vaccineName}</strong><span className="m-sub">Dose {r.doseNumber}</span></div>
                  <div className="m-sub">{new Date(r.givenOn).toLocaleDateString()}{r.batchNo ? ` · batch ${r.batchNo}` : ''}</div>
                </div>
              ))}
              {vaccinations.length === 0 && <p className="m-empty">No doses recorded.</p>}
            </Section>
          )}

          {general?.inpatientEnabled && stays && (
            <Section title="In-patient stays" count={stays.length}>
              {stays.map((s) => (
                <div className="m-item" key={s.id}>
                  <div className="m-row"><strong>{s.ipNo}</strong><span>₹{s.net.toFixed(2)}</span></div>
                  <div className="m-sub">
                    {new Date(s.admittedOn).toLocaleDateString()} – {s.dischargedOn ? new Date(s.dischargedOn).toLocaleDateString() : `in, bed ${s.bedNo}`} · {s.doctorName}
                    {s.balance > 0 ? ` · due ₹${s.balance.toFixed(2)}` : ''}
                  </div>
                </div>
              ))}
              {stays.length === 0 && <p className="m-empty">Never admitted.</p>}
            </Section>
          )}
        </div>
      )}
    </div>
  );
}

/** A part of the record that folds, so a long history does not bury the rest. */
function Section({ title, count, open = false, children }: { title: string; count: number; open?: boolean; children: ReactNode }) {
  return (
    <details className="m-card m-section-card" open={open}>
      <summary>
        <span>{title}</span>
        <span className="m-sub">{count}</span>
      </summary>
      <div className="m-section-body">{children}</div>
    </details>
  );
}
