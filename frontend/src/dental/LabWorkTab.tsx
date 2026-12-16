import { useCallback, useEffect, useState } from 'react';
import { useLoad } from '../shell/useLoad';
import { api, ApiError } from '../api/client';
import type { DentalCase, DentalLabStatus, DentalLabWork, DentalToothCondition, PatientLookup } from '../api/types';
import { TeethField } from './ToothChart';
import { day, forDateInput, money } from './teeth';
import { ReasonDialog } from '../shell/ReasonDialog';

const WORK_TYPES = ['PFM crown', 'Zirconia crown', 'Metal crown', 'Bridge', 'Complete denture', 'Partial denture', 'Night guard', 'Aligner', 'Post & core'];
const today = () => new Date().toISOString().slice(0, 10);

const STATUS_LABEL: Record<DentalLabStatus, string> = {
  Sent: 'At the lab', Received: 'Received - to fit', Fitted: 'Fitted', Cancelled: 'Cancelled',
};

/**
 * Work sent to an outside dental lab - crowns, bridges, dentures: which lab, the shade,
 * when it went and is due back, when it came and was fitted, and what the lab charges.
 */
export function LabWorkTab({ patient, cases, marks, onStatus }: {
  patient: PatientLookup;
  cases: DentalCase[];
  marks: Record<string, DentalToothCondition>;
  onStatus: (message: string) => void;
}) {
  const [work, setWork] = useState<DentalLabWork[]>([]);
  const [labs, setLabs] = useState<string[]>([]);
  const [editing, setEditing] = useState<DentalLabWork | 'new' | null>(null);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    try {
      setWork(await api.get<DentalLabWork[]>(`/api/dentist/patients/${patient.id}/lab-work`));
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not load the lab work.');
    }
  }, [patient.id]);

  useLoad(load);
  useEffect(() => { void api.get<string[]>('/api/dentist/lab-names').then(setLabs).catch(() => setLabs([])); }, [editing]);

  const [cancelling, setCancelling] = useState<DentalLabWork | null>(null);
  const setStatus = (w: DentalLabWork, status: DentalLabStatus) => {
    // Cancelling asks why, for the audit log.
    if (status === 'Cancelled') { setCancelling(w); return; }
    void (async () => {
      setError(null);
      try {
        await api.post(`/api/dentist/lab-work/${w.id}/status`, { status });
        await load();
        onStatus(status === 'Received' ? `${w.workType} received from ${w.labName}.`
          : status === 'Fitted' ? `${w.workType} fitted.`
            : `${w.workType} back at the lab.`);
      } catch (err) {
        setError(err instanceof ApiError ? err.message : 'That did not go through.');
      }
    })();
  };

  const late = (w: DentalLabWork) => w.status === 'Sent' && w.dueOn && w.dueOn.slice(0, 10) < today();

  return (
    <>
      {error && <p className="auth-error">{error}</p>}
      {editing ? (
        <LabWorkEditor
          patient={patient}
          cases={cases}
          labs={labs}
          marks={marks}
          work={editing === 'new' ? null : editing}
          onClose={() => setEditing(null)}
          onSaved={async (message) => { await load(); setEditing(null); onStatus(message); }}
        />
      ) : (
        <section className="card">
          <div className="card-head-row">
            <h2>Lab work</h2>
            <button type="button" onClick={() => setEditing('new')}>Send to lab</button>
          </div>
          <table className="rc-8">
            <thead><tr><th>Work</th><th>Teeth</th><th>Shade</th><th>Lab</th><th>Sent</th><th>Due</th><th>Status</th><th>Lab cost</th><th></th></tr></thead>
            <tbody>
              {work.map((w) => (
                <tr key={w.id} className={late(w) ? 'row-warn' : undefined}>
                  <td>{w.workType}{w.material && <div className="hint">{w.material}</div>}</td>
                  <td>{w.teeth ?? '—'}</td>
                  <td>{w.shade ?? '—'}</td>
                  <td>{w.labName}</td>
                  <td>{day(w.sentOn)}</td>
                  <td>{day(w.dueOn)}{late(w) && <div className="hint warn">late</div>}</td>
                  <td>
                    <span className="badge">{STATUS_LABEL[w.status]}</span>
                    {w.receivedOn && <div className="hint">in {day(w.receivedOn)}</div>}
                    {w.fittedOn && <div className="hint">fitted {day(w.fittedOn)}</div>}
                  </td>
                  <td>{money(w.labCost)}</td>
                  <td><div className="row-actions">
                    {w.status === 'Sent' && <button type="button" onClick={() => setStatus(w, 'Received')}>Received</button>}
                    {w.status === 'Received' && <button type="button" onClick={() => setStatus(w, 'Fitted')}>Fitted</button>}
                    {w.status === 'Received' && <button type="button" className="ghost" onClick={() => setStatus(w, 'Sent')}>Back to lab</button>}
                    {(w.status === 'Sent' || w.status === 'Received') && (
                      <>
                        <button type="button" className="ghost" onClick={() => setEditing(w)}>Edit</button>
                        <button type="button" className="ghost" onClick={() => setStatus(w, 'Cancelled')}>Cancel</button>
                      </>
                    )}
                  </div></td>
                </tr>
              ))}
              {work.length === 0 && <tr><td colSpan={9}>Nothing sent to a lab for this patient.</td></tr>}
            </tbody>
          </table>
        </section>
      )}
      {cancelling && (
        <ReasonDialog
          title="Cancel lab work"
          question={`Cancel the ${cancelling.workType} with ${cancelling.labName}?`}
          confirmLabel="Cancel the work"
          placeholder="e.g. patient chose a different crown"
          onClose={() => setCancelling(null)}
          onConfirm={async (reason) => {
            const w = cancelling;
            await api.post(`/api/dentist/lab-work/${w.id}/status`, { status: 'Cancelled', reason });
            setCancelling(null);
            await load();
            onStatus(`${w.workType} cancelled.`);
          }}
        />
      )}
    </>
  );
}

function LabWorkEditor({ patient, cases, labs, marks, work, onSaved, onClose }: {
  patient: PatientLookup;
  cases: DentalCase[];
  labs: string[];
  marks: Record<string, DentalToothCondition>;
  work: DentalLabWork | null;
  onSaved: (message: string) => Promise<void>;
  onClose: () => void;
}) {
  const open = cases.filter((c) => c.status === 'Planned' || c.status === 'InProgress');
  const [caseId, setCaseId] = useState(work?.caseId ?? (open.length === 1 ? open[0].id : ''));
  const [labName, setLabName] = useState(work?.labName ?? labs[0] ?? '');
  const [workType, setWorkType] = useState(work?.workType ?? '');
  const [teeth, setTeeth] = useState(work?.teeth ?? (open.length === 1 ? open[0].toothNumber ?? '' : ''));
  const [shade, setShade] = useState(work?.shade ?? '');
  const [material, setMaterial] = useState(work?.material ?? '');
  const [sentOn, setSentOn] = useState(forDateInput(work?.sentOn) || today());
  const [dueOn, setDueOn] = useState(forDateInput(work?.dueOn));
  const [labCost, setLabCost] = useState(work ? String(work.labCost) : '');
  const [notes, setNotes] = useState(work?.notes ?? '');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const save = async () => {
    setBusy(true);
    setError(null);
    try {
      const body = {
        patientId: patient.id, caseId: caseId || null, labName: labName.trim(), workType: workType.trim(),
        teeth: teeth.trim() || null, shade: shade.trim() || null, material: material.trim() || null,
        sentOn: sentOn ? `${sentOn}T00:00:00` : null, dueOn: dueOn ? `${dueOn}T00:00:00` : null,
        labCost: Number(labCost) || 0, notes: notes.trim() || null,
      };
      if (work) await api.put(`/api/dentist/lab-work/${work.id}`, body);
      else await api.post('/api/dentist/lab-work', body);
      await onSaved(work ? 'Lab work saved.' : `${workType.trim()} sent to ${labName.trim()}.`);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not save the lab work.');
      setBusy(false);
    }
  };

  return (
    <section className="card">
      <h2>{work ? 'Edit lab work' : 'Send to lab'}</h2>
      {error && <p className="auth-error">{error}</p>}
      <div className="settings-form">
        <div className="settings-row">
          <label htmlFor="lab-work">Work</label>
          <input id="lab-work" list="lab-work-types" value={workType} onChange={(e) => setWorkType(e.target.value)} placeholder="e.g. Zirconia crown" />
          <datalist id="lab-work-types">{WORK_TYPES.map((t) => <option key={t} value={t} />)}</datalist>
        </div>
        <div className="settings-row">
          <label htmlFor="lab-name">Lab</label>
          <input id="lab-name" list="lab-names" value={labName} onChange={(e) => setLabName(e.target.value)} placeholder="The lab's name" />
          <datalist id="lab-names">{labs.map((l) => <option key={l} value={l} />)}</datalist>
        </div>
        <div className="settings-row">
          <label htmlFor="lab-teeth">Teeth</label>
          <TeethField id="lab-teeth" value={teeth} marks={marks} onChange={setTeeth} />
        </div>
        <div className="settings-row">
          <label htmlFor="lab-shade">Shade</label>
          <input id="lab-shade" value={shade} onChange={(e) => setShade(e.target.value)} placeholder="e.g. A2 (Vita)" />
        </div>
        <div className="settings-row">
          <label htmlFor="lab-material">Material</label>
          <input id="lab-material" value={material} onChange={(e) => setMaterial(e.target.value)} placeholder="e.g. Zirconia, PFM, acrylic" />
        </div>
        <div className="settings-row">
          <label htmlFor="lab-case">For the case</label>
          <select id="lab-case" value={caseId} onChange={(e) => setCaseId(e.target.value)}>
            <option value="">— none —</option>
            {cases.map((c) => <option key={c.id} value={c.id}>{c.procedureName ?? c.packageName}{c.toothNumber ? ` · ${c.toothNumber}` : ''}</option>)}
          </select>
        </div>
        <div className="settings-row">
          <label htmlFor="lab-sent">Sent on</label>
          <input id="lab-sent" type="date" value={sentOn} onChange={(e) => setSentOn(e.target.value)} />
        </div>
        <div className="settings-row">
          <label htmlFor="lab-due">Due back</label>
          <input id="lab-due" type="date" value={dueOn} onChange={(e) => setDueOn(e.target.value)} />
        </div>
        <div className="settings-row">
          <label htmlFor="lab-cost">Lab cost</label>
          <input id="lab-cost" type="number" min={0} step="0.01" value={labCost} onChange={(e) => setLabCost(e.target.value)} />
          <p className="hint">What the lab charges the clinic - not added to the patient&apos;s bill.</p>
        </div>
        <div className="settings-row span-2">
          <label htmlFor="lab-notes">Notes</label>
          <input id="lab-notes" value={notes} onChange={(e) => setNotes(e.target.value)} />
        </div>
      </div>
      <div className="settings-actions">
        <button type="button" disabled={busy} onClick={() => void save()}>{work ? 'Save' : 'Send to lab'}</button>
        <button type="button" className="ghost" onClick={onClose}>Close</button>
      </div>
    </section>
  );
}
