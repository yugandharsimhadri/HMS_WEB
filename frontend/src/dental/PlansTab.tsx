import { useCallback, useState } from 'react';
import { useLoad } from '../shell/useLoad';
import { api, ApiError, openPdf } from '../api/client';
import type { DentalCase, DentalToothCondition, DentalTreatmentPlan, Doctor, PatientLookup, Procedure } from '../api/types';
import { TeethField } from './ToothChart';
import { day, money, OTHER } from './teeth';
import { ProcedureChoice } from './CaseProcedures';

interface Line {
  key: string;
  id: string | null;
  procedureId: string;
  /** What an Others line is - typed. */
  name: string;
  teeth: string;
  price: string;
  notes: string;
  /** Started as a case: kept as it is. */
  caseId: string | null;
}

let nextKey = 0;
const blankLine = (): Line => ({ key: `n${nextKey++}`, id: null, procedureId: '', name: '', teeth: '', price: '', notes: '', caseId: null });

/**
 * Treatment plans: the estimate the dentist draws up - several procedures on several teeth,
 * each at the price quoted - printed for the patient, and started as cases once they agree.
 */
export function PlansTab({ patient, doctors, procedures, marks, onStatus, onCasesOpened }: {
  patient: PatientLookup;
  doctors: Doctor[];
  procedures: Procedure[];
  marks: Record<string, DentalToothCondition>;
  onStatus: (message: string) => void;
  /** Cases were opened from a plan: reload the cases and show the first. */
  onCasesOpened: (cases: DentalCase[]) => Promise<void>;
}) {
  const [plans, setPlans] = useState<DentalTreatmentPlan[]>([]);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [editing, setEditing] = useState<DentalTreatmentPlan | 'new' | null>(null);
  const [picked, setPicked] = useState<string[]>([]);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    try {
      setPlans(await api.get<DentalTreatmentPlan[]>(`/api/dentist/patients/${patient.id}/plans`));
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not load the plans.');
    }
  }, [patient.id]);

  useLoad(load);

  const selected = plans.find((p) => p.id === selectedId) ?? null;
  const notStarted = selected?.items.filter((i) => !i.caseId) ?? [];

  const act = async (fn: () => Promise<string>) => {
    setError(null);
    try {
      onStatus(await fn());
      await load();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'That did not go through.');
    }
  };

  const start = (together: boolean) => {
    if (!selected) return;
    const ids = picked.filter((id) => notStarted.some((i) => i.id === id));
    if (ids.length === 0) { setError('Tick the lines to start.'); return; }
    void act(async () => {
      const opened = await api.post<DentalCase[]>(`/api/dentist/plans/${selected.id}/start`, { itemIds: ids, together });
      setPicked([]);
      await onCasesOpened(opened);
      return opened.length === 1
        ? `Case opened: ${opened[0].procedureName}, ${money(opened[0].baseCost)}.`
        : `${opened.length} cases opened from the plan.`;
    });
  };

  const setPlanStatus = (status: 'Accepted' | 'Declined' | 'Proposed') => {
    if (!selected) return;
    void act(async () => {
      await api.post(`/api/dentist/plans/${selected.id}/status`, { status });
      return status === 'Accepted' ? 'Plan marked accepted.' : status === 'Declined' ? 'Plan marked declined.' : 'Plan back to proposed.';
    });
  };

  if (editing) {
    return (
      <PlanEditor
        patient={patient}
        doctors={doctors}
        procedures={procedures}
        marks={marks}
        plan={editing === 'new' ? null : editing}
        onClose={() => setEditing(null)}
        onSaved={async (saved, message) => {
          await load();
          setSelectedId(saved.id);
          setEditing(null);
          onStatus(message);
        }}
      />
    );
  }

  return (
    <>
      {error && <p className="auth-error">{error}</p>}
      <section className="card">
        <div className="card-head-row">
          <h2>Treatment plans</h2>
          <button type="button" onClick={() => setEditing('new')}>New plan</button>
        </div>
        <table className="rc-4">
          <thead><tr><th>Plan</th><th>Date</th><th>Status</th><th>Estimate</th><th>Lines</th></tr></thead>
          <tbody>
            {plans.map((p) => (
              <tr key={p.id} tabIndex={0}
                className={selectedId === p.id ? 'case-row selected-row' : 'case-row'}
                onClick={() => { setSelectedId(p.id); setPicked([]); }}
                onKeyDown={(e) => { if (e.key === 'Enter') { setSelectedId(p.id); setPicked([]); } }}>
                <td>{p.title}</td>
                <td>{day(p.createdOn)}</td>
                <td><span className="badge">{p.status}</span></td>
                <td>{money(p.items.reduce((s, i) => s + i.price, 0))}</td>
                <td>{p.items.length}{p.items.some((i) => i.caseId) && <span className="hint"> · {p.items.filter((i) => i.caseId).length} started</span>}</td>
              </tr>
            ))}
            {plans.length === 0 && <tr><td colSpan={5}>No plans yet. A plan is the estimate given before treatment - New plan.</td></tr>}
          </tbody>
        </table>
      </section>

      {selected && (
        <section className="card case-panel">
          <h2>{selected.title} <span className="hint">· {day(selected.createdOn)} · <span className="badge">{selected.status}</span></span></h2>
          <table className="rc-4">
            <thead><tr><th></th><th>Treatment</th><th>Teeth</th><th>Amount</th><th>Case</th></tr></thead>
            <tbody>
              {selected.items.map((i) => (
                <tr key={i.id}>
                  <td>
                    {!i.caseId && (
                      <input
                        type="checkbox"
                        aria-label={`Start ${i.procedureName}`}
                        checked={picked.includes(i.id)}
                        onChange={() => setPicked((l) => (l.includes(i.id) ? l.filter((x) => x !== i.id) : [...l, i.id]))}
                      />
                    )}
                  </td>
                  <td>{i.procedureName}{i.notes && <div className="hint">{i.notes}</div>}</td>
                  <td>{i.teeth ?? '—'}</td>
                  <td>{money(i.price)}</td>
                  <td>{i.caseId ? <span className="badge">Started</span> : <span className="hint">not started</span>}</td>
                </tr>
              ))}
              <tr className="total-row"><td></td><td><strong>Estimate</strong></td><td></td><td><strong>{money(selected.items.reduce((s, i) => s + i.price, 0))}</strong></td><td></td></tr>
            </tbody>
          </table>
          {selected.notes && <p className="hint">{selected.notes}</p>}
          {notStarted.length > 0 && selected.status !== 'Declined' && (
            <p className="hint">
              Tick the lines the patient agreed to, then start them - <b>as one case</b> when they are one treatment
              (root canal + crown on 36), or <b>as separate cases</b>.
              {' '}<button type="button" className="link" onClick={() => setPicked(notStarted.map((i) => i.id))}>Tick all</button>
            </p>
          )}
          <div className="settings-actions">
            {notStarted.length > 0 && selected.status !== 'Declined' && (
              <>
                <button type="button" disabled={picked.length === 0} onClick={() => start(true)}>Start as one case</button>
                <button type="button" className="ghost" disabled={picked.length === 0} onClick={() => start(false)}>Start as separate cases</button>
              </>
            )}
            <button type="button" className="ghost" onClick={() => void openPdf(`/api/print/dental-estimate/${selected.id}`).catch(() => setError('Could not open the estimate.'))}>Print estimate</button>
            <button type="button" className="ghost" onClick={() => setEditing(selected)}>Edit</button>
            {selected.status === 'Proposed' && <button type="button" className="ghost" onClick={() => setPlanStatus('Accepted')}>Mark accepted</button>}
            {selected.status === 'Proposed' && !selected.items.some((i) => i.caseId) && (
              <button type="button" className="ghost" onClick={() => setPlanStatus('Declined')}>Mark declined</button>
            )}
            {selected.status === 'Declined' && <button type="button" className="ghost" onClick={() => setPlanStatus('Proposed')}>Back to proposed</button>}
            <button type="button" className="ghost" onClick={() => setSelectedId(null)}>Close</button>
          </div>
        </section>
      )}
    </>
  );
}

function PlanEditor({ patient, doctors, procedures, marks, plan, onSaved, onClose }: {
  patient: PatientLookup;
  doctors: Doctor[];
  procedures: Procedure[];
  marks: Record<string, DentalToothCondition>;
  plan: DentalTreatmentPlan | null;
  onSaved: (plan: DentalTreatmentPlan, message: string) => Promise<void>;
  onClose: () => void;
}) {
  const [title, setTitle] = useState(plan?.title ?? '');
  const [doctorId, setDoctorId] = useState(plan?.doctorId ?? doctors[0]?.id ?? '');
  const [notes, setNotes] = useState(plan?.notes ?? '');
  const [lines, setLines] = useState<Line[]>(() => plan
    ? plan.items.map((i) => ({
      key: i.id, id: i.id, procedureId: i.procedureId ?? OTHER, name: i.procedureId ? '' : i.procedureName, teeth: i.teeth ?? '', price: String(i.price), notes: i.notes ?? '', caseId: i.caseId,
    }))
    : [blankLine()]);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const change = (key: string, patch: Partial<Line>) =>
    setLines((list) => list.map((l) => (l.key === key ? { ...l, ...patch } : l)));
  const total = lines.reduce((s, l) => s + (Number(l.price) || 0), 0);

  const save = async () => {
    const filled = lines.filter((l) => l.procedureId);
    if (filled.length === 0) { setError('Add at least one procedure.'); return; }
    if (!doctorId) { setError('Pick the doctor.'); return; }
    if (filled.some((l) => l.procedureId === OTHER && !l.name.trim())) { setError('Say what each other procedure is.'); return; }
    setBusy(true);
    setError(null);
    try {
      const body = {
        patientId: patient.id,
        doctorId,
        title: title.trim() || null,
        notes: notes.trim() || null,
        items: filled.map((l) => ({
          id: l.id,
          procedureId: l.procedureId === OTHER ? null : l.procedureId,
          name: l.procedureId === OTHER ? l.name.trim() : null,
          teeth: l.teeth.trim() || null, price: Number(l.price) || 0, notes: l.notes.trim() || null })),
      };
      const saved = plan
        ? await api.put<DentalTreatmentPlan>(`/api/dentist/plans/${plan.id}`, body)
        : await api.post<DentalTreatmentPlan>('/api/dentist/plans', body);
      await onSaved(saved, plan ? 'Plan saved.' : `Plan saved - estimate ${money(total)}.`);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not save the plan.');
      setBusy(false);
    }
  };

  return (
    <section className="card">
      <h2>{plan ? `Edit ${plan.title}` : 'New treatment plan'}</h2>
      {error && <p className="auth-error">{error}</p>}
      <div className="settings-form">
        <div className="settings-row">
          <label>Title</label>
          <input value={title} onChange={(e) => setTitle(e.target.value)} placeholder="e.g. Full mouth rehabilitation (left blank: Treatment plan)" />
        </div>
        <div className="settings-row">
          <label>Doctor</label>
          <select value={doctorId} onChange={(e) => setDoctorId(e.target.value)}>
            <option value="">Doctor…</option>
            {doctors.map((d) => <option key={d.id} value={d.id}>{d.name}</option>)}
          </select>
        </div>
      </div>

      <table className="plan-lines">
        <thead><tr><th>Procedure</th><th>Teeth</th><th>Amount</th><th>Note</th><th></th></tr></thead>
        <tbody>
          {lines.map((l) => (
            <tr key={l.key}>
              <td>
                <ProcedureChoice
                  procedureId={l.procedureId}
                  name={l.name}
                  procedures={procedures}
                  disabled={!!l.caseId}
                  onPick={(id, price) => change(l.key, { procedureId: id, price: price === null ? '' : String(price) })}
                  onName={(name) => change(l.key, { name })}
                />
              </td>
              <td><TeethField value={l.teeth} disabled={!!l.caseId} marks={marks} onChange={(v) => change(l.key, { teeth: v })} /></td>
              <td>
                <input type="number" min={0} step="0.01" value={l.price} disabled={!!l.caseId}
                  onChange={(e) => change(l.key, { price: e.target.value })} aria-label="Amount" className="num-input" />
              </td>
              <td><input value={l.notes} disabled={!!l.caseId} onChange={(e) => change(l.key, { notes: e.target.value })} aria-label="Note" /></td>
              <td>
                {l.caseId
                  ? <span className="badge">Started</span>
                  : <button type="button" className="ghost" onClick={() => setLines((list) => list.filter((x) => x.key !== l.key))}>Remove</button>}
              </td>
            </tr>
          ))}
          <tr className="total-row"><td><strong>Estimate</strong></td><td></td><td><strong>{money(total)}</strong></td><td></td><td></td></tr>
        </tbody>
      </table>
      <button type="button" className="ghost" onClick={() => setLines((list) => [...list, blankLine()])}>+ Add procedure</button>

      <div className="settings-row">
        <label>Notes for the patient</label>
        <textarea rows={2} value={notes} onChange={(e) => setNotes(e.target.value)} placeholder="Printed on the estimate" />
      </div>
      <div className="settings-actions">
        <button type="button" disabled={busy} onClick={() => void save()}>Save plan</button>
        <button type="button" className="ghost" onClick={onClose}>Close</button>
      </div>
    </section>
  );
}
