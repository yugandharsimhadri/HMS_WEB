import { useEffect, useState } from 'react';
import { api, ApiError } from '../api/client';
import type { LabOrder, MedicalHistory, Patient } from '../api/types';
import { useModalBehaviour } from '../shell/useModalBehaviour';
import { day, MEDICAL_LABELS } from './teeth';
import { missingChecks, recentFlagged } from './labTests';

/**
 * The medical alert above every dental tab: what the doctor must know before an injection
 * or an extraction - blood thinners, diabetes, pregnancy, allergies. Loud when there is
 * something, quiet when nothing has been recorded.
 */
export function MedicalAlerts({ patient, onStatus, labTests, onOrderTests }: {
  patient: Patient;
  onStatus: (message: string) => void;
  /** The patient's lab tests, or null when the clinic has no Pathology Lab. */
  labTests: LabOrder[] | null;
  onOrderTests: () => void;
}) {
  const [history, setHistory] = useState<MedicalHistory | null>(null);
  const [conditions, setConditions] = useState<string[]>([]);
  const [editing, setEditing] = useState(false);

  useEffect(() => {
    let live = true;
    void api.get<MedicalHistory>(`/api/dentist/patients/${patient.id}/medical-history`)
      .then((h) => { if (live) setHistory(h); })
      .catch(() => { if (live) setHistory(null); });
    return () => { live = false; };
  }, [patient.id]);

  useEffect(() => {
    void api.get<string[]>('/api/dentist/medical-conditions').then(setConditions).catch(() => setConditions(Object.keys(MEDICAL_LABELS)));
  }, []);

  if (!history) return null;
  const alerts = history.conditions.map((c) => MEDICAL_LABELS[c] ?? c);
  const anything = alerts.length > 0 || !!history.allergies || !!history.notes;
  const flagged = labTests ? recentFlagged(labTests) : [];
  const checks = labTests ? missingChecks(history.conditions, labTests) : [];

  return (
    <>
      <div className={anything ? 'medical-alert' : 'medical-alert none'} role={anything ? 'alert' : undefined}>
        {anything ? (
          <span>
            <strong>Medical alert:</strong>{' '}
            {alerts.join(' · ')}
            {history.allergies && <>{alerts.length > 0 && ' · '}<strong>Allergies:</strong> {history.allergies}</>}
            {history.notes && <span className="hint"> — {history.notes}</span>}
          </span>
        ) : (
          <span className="hint">No medical history recorded for this patient.</span>
        )}
        <button type="button" className="ghost" onClick={() => setEditing(true)}>{anything ? 'Edit' : 'Record'}</button>
      </div>
      {(flagged.length > 0 || checks.length > 0) && (
        <div className="medical-labs">
          {flagged.length > 0 && (
            <span>
              <strong>Recent lab:</strong>{' '}
              {flagged.map((f, i) => (
                <span key={f.name}>{i > 0 && ' · '}{f.name} <span className="lab-flag">{f.value} ({f.flag})</span> <span className="hint">{day(f.on)}</span></span>
              ))}
            </span>
          )}
          {checks.map((c) => <span key={c} className="lab-check">{c}</span>)}
          {checks.length > 0 && <button type="button" className="ghost" onClick={onOrderTests}>Order tests</button>}
        </div>
      )}
      {editing && (
        <MedicalHistoryDialog
          history={history}
          conditions={conditions}
          onClose={() => setEditing(false)}
          onSave={async (chosen, notes) => {
            await api.post(`/api/dentist/patients/${patient.id}/medical-history`, { conditions: chosen, notes });
            setHistory(await api.get<MedicalHistory>(`/api/dentist/patients/${patient.id}/medical-history`));
            onStatus('Medical history saved.');
            setEditing(false);
          }}
        />
      )}
    </>
  );
}

function MedicalHistoryDialog({ history, conditions, onSave, onClose }: {
  history: MedicalHistory;
  conditions: string[];
  onSave: (conditions: string[], notes: string | null) => Promise<void>;
  onClose: () => void;
}) {
  const [chosen, setChosen] = useState(history.conditions);
  const [notes, setNotes] = useState(history.notes ?? '');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const cardRef = useModalBehaviour(onClose);

  const toggle = (c: string) => setChosen((list) => (list.includes(c) ? list.filter((x) => x !== c) : [...list, c]));

  const save = async () => {
    setBusy(true);
    setError(null);
    try {
      await onSave(chosen, notes.trim() || null);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not save the medical history.');
      setBusy(false);
    }
  };

  return (
    <div className="overlay" role="dialog" aria-modal="true" aria-label="Medical history">
      <div className="overlay-card" ref={cardRef}>
        <div className="overlay-head"><h2>Medical history</h2></div>
        <div className="overlay-body">
          {error && <p className="auth-error">{error}</p>}
          <div className="condition-grid">
            {conditions.map((c) => (
              <label key={c} className="checkbox-label">
                <input type="checkbox" checked={chosen.includes(c)} onChange={() => toggle(c)} />
                <span>{MEDICAL_LABELS[c] ?? c}</span>
              </label>
            ))}
          </div>
          <div className="settings-row">
            <label>Other / medicines</label>
            <textarea rows={3} value={notes} onChange={(e) => setNotes(e.target.value)} placeholder="e.g. on Ecosprin 75 mg; had a stent in 2023" />
          </div>
          <p className="hint">Allergies are kept on the patient&apos;s own record (Patients) and show here with the alert.</p>
        </div>
        <div className="overlay-actions">
          <button type="button" disabled={busy} onClick={() => void save()}>Save</button>
          <button type="button" className="ghost" onClick={onClose}>Close</button>
        </div>
      </div>
    </div>
  );
}
