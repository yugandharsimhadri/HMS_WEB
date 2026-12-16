import { useState } from 'react';
import { api, ApiError } from '../api/client';
import type { DentalCase, DentalCaseProcedure, DentalPackageMaster, DentalToothCondition, Doctor, LabOrder, PatientLookup, Procedure } from '../api/types';
import { CancelWithTestsDialog } from './CancelWithTests';
import { ClearAndCancel } from '../shell/ClearAndCancel';
import { useHotkey } from '../shell/hotkeys';
import { TeethField } from './ToothChart';
import { money, OTHER } from './teeth';

interface Line { key: string; procedureId: string; name: string; teeth: string; price: string }
let nextKey = 0;
const blank = (): Line => ({ key: `l${nextKey++}`, procedureId: '', name: '', teeth: '', price: '' });

/**
 * A procedure from the list, or "Others": then what was done is typed in below the choice
 * and the amount is the one entered - for anything the procedure master does not have.
 */
export function ProcedureChoice({ procedureId, name, procedures, onPick, onName, disabled }: {
  procedureId: string;
  name: string;
  procedures: Procedure[];
  /** The master price comes with a procedure; Others has none. */
  onPick: (id: string, price: number | null) => void;
  onName: (name: string) => void;
  disabled?: boolean;
}) {
  return (
    <>
      <select
        value={procedureId}
        disabled={disabled}
        aria-label="Procedure"
        onChange={(e) => onPick(e.target.value, procedures.find((p) => p.id === e.target.value)?.price ?? null)}
      >
        <option value="">Procedure…</option>
        {procedures.map((p) => <option key={p.id} value={p.id}>{p.name} — {money(p.price)}</option>)}
        <option value={OTHER}>Others (type what was done)…</option>
      </select>
      {procedureId === OTHER && (
        <input
          className="other-name"
          value={name}
          disabled={disabled}
          onChange={(e) => onName(e.target.value)}
          placeholder="What is being done - e.g. Frenectomy, splinting 31-41"
          aria-label="Other procedure"
          autoFocus
        />
      )}
    </>
  );
}

/** A line as the API takes it: a procedure, or an Other by its typed name. */
const asRequest = (l: { procedureId: string; name: string; teeth: string; price: string }) => ({
  procedureId: l.procedureId === OTHER ? null : l.procedureId,
  name: l.procedureId === OTHER ? l.name.trim() : null,
  teeth: l.teeth.trim() || null,
  price: l.price === '' ? null : Number(l.price),
});

/** What is missing on a line before it can be sent, or null. */
const lineProblem = (l: { procedureId: string; name: string; price: string }) =>
  l.procedureId === OTHER && !l.name.trim() ? 'Say what the other procedure is.'
    : l.procedureId === OTHER && l.price === '' ? 'Enter the amount for the other procedure.'
      : null;

/**
 * Opening a case: against one procedure or several together ("Root canal + Crown" on 36,
 * each at its own price), or against a package.
 */
export function NewCaseCard({ patient, doctors, procedures, packages, packagesFailed, marks, onOpened, onCancel }: {
  patient: PatientLookup | null;
  doctors: Doctor[];
  procedures: Procedure[];
  packages: DentalPackageMaster[];
  packagesFailed: boolean;
  marks: Record<string, DentalToothCondition>;
  onOpened: (opened: DentalCase) => Promise<void>;
  onCancel: () => void;
}) {
  const [doctorId, setDoctorId] = useState('');
  const [mode, setMode] = useState<'procedures' | 'package'>('procedures');
  const [lines, setLines] = useState<Line[]>(() => [blank()]);
  const [packageId, setPackageId] = useState('');
  const [tooth, setTooth] = useState('');
  const [notes, setNotes] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const doctor = doctorId || doctors[0]?.id || '';
  const change = (key: string, patch: Partial<Line>) => setLines((l) => l.map((x) => (x.key === key ? { ...x, ...patch } : x)));
  const filled = lines.filter((l) => l.procedureId);
  const total = mode === 'procedures'
    ? filled.reduce((s, l) => s + (Number(l.price) || 0), 0)
    : packages.find((p) => p.id === packageId)?.packagePrice ?? 0;

  const clear = () => { setLines([blank()]); setPackageId(''); setTooth(''); setNotes(''); setError(null); };

  const open = async () => {
    if (!patient) { setError('Select a patient first.'); return; }
    if (!doctor) { setError('Select a doctor.'); return; }
    if (mode === 'procedures' && filled.length === 0) { setError('Pick at least one procedure.'); return; }
    const problem = mode === 'procedures' ? filled.map(lineProblem).find(Boolean) : null;
    if (problem) { setError(problem); return; }
    if (mode === 'package' && !packageId) { setError('Pick the package.'); return; }
    setBusy(true);
    setError(null);
    try {
      const opened = await api.post<DentalCase>('/api/dentist/cases', {
        patientId: patient.id,
        doctorId: doctor,
        procedureId: null,
        packageId: mode === 'package' ? packageId : null,
        toothNumber: mode === 'package' ? tooth.trim() || null : null,
        notes: notes.trim() || null,
        procedures: mode === 'procedures'
          ? filled.map(asRequest)
          : null,
      });
      clear();
      await onOpened(opened);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not open the case.');
    } finally {
      setBusy(false);
    }
  };

  useHotkey('f2', 'Open a case', 'Dentist', () => { if (patient && !busy) void open(); });

  return (
    <section className="card">
      <h2>Open a new case</h2>
      {error && <p className="auth-error">{error}</p>}
      <div className="settings-form">
        <div className="settings-row">
          <label htmlFor="nc-doctor">Doctor</label>
          <select id="nc-doctor" value={doctor} onChange={(e) => setDoctorId(e.target.value)}>
            <option value="">Doctor…</option>
            {doctors.map((d) => <option key={d.id} value={d.id}>{d.name}</option>)}
          </select>
        </div>
        <div className="settings-row">
          <label>Against</label>
          <div className="segmented">
            <button type="button" className={mode === 'procedures' ? 'active' : ''} aria-pressed={mode === 'procedures'} onClick={() => setMode('procedures')}>Procedures</button>
            <button type="button" className={mode === 'package' ? 'active' : ''} aria-pressed={mode === 'package'} onClick={() => setMode('package')}>Package</button>
          </div>
        </div>
      </div>

      {mode === 'procedures' ? (
        <>
          <table className="plan-lines">
            <thead><tr><th>Procedure</th><th>Teeth</th><th>Amount</th><th></th></tr></thead>
            <tbody>
              {lines.map((l) => (
                <tr key={l.key}>
                  <td>
                    <ProcedureChoice
                      procedureId={l.procedureId}
                      name={l.name}
                      procedures={procedures}
                      onPick={(id, price) => change(l.key, { procedureId: id, price: price === null ? '' : String(price) })}
                      onName={(name) => change(l.key, { name })}
                    />
                  </td>
                  <td><TeethField value={l.teeth} marks={marks} onChange={(v) => change(l.key, { teeth: v })} /></td>
                  <td>
                    <input type="number" min={0} step="0.01" className="num-input" aria-label="Amount"
                      value={l.price} onChange={(e) => change(l.key, { price: e.target.value })} />
                  </td>
                  <td>
                    {lines.length > 1 && (
                      <button type="button" className="ghost" onClick={() => setLines((x) => x.filter((y) => y.key !== l.key))}>Remove</button>
                    )}
                  </td>
                </tr>
              ))}
              <tr className="total-row"><td><strong>Case total</strong></td><td></td><td><strong>{money(total)}</strong></td><td></td></tr>
            </tbody>
          </table>
          <button type="button" className="ghost" onClick={() => setLines((x) => [...x, blank()])}>+ Add another procedure</button>
          <p className="hint">Several procedures done as one treatment - root canal and crown on the same tooth - go on one case.</p>
        </>
      ) : (
        <div className="settings-form">
          <div className="settings-row">
            <label htmlFor="nc-package">Package</label>
            <select id="nc-package" value={packageId} onChange={(e) => setPackageId(e.target.value)}>
              <option value="">Package…</option>
              {packages.map((p) => <option key={p.id} value={p.id}>{p.name} — {money(p.packagePrice)}</option>)}
            </select>
            {packages.length === 0 && (
              <p className={packagesFailed ? 'hint warn' : 'hint'}>{packagesFailed ? 'Packages could not be loaded.' : 'No packages set up yet.'}</p>
            )}
          </div>
          <div className="settings-row">
            <label htmlFor="nc-tooth">Teeth</label>
            <TeethField id="nc-tooth" value={tooth} marks={marks} onChange={setTooth} />
          </div>
        </div>
      )}

      <div className="settings-form">
        <div className="settings-row span-2">
          <label htmlFor="nc-notes">Notes</label>
          <input id="nc-notes" value={notes} onChange={(e) => setNotes(e.target.value)} />
        </div>
      </div>
      <div className="settings-actions">
        <button type="button" disabled={busy} onClick={() => void open()}>Open case</button>
        <ClearAndCancel onClear={clear} onCancel={onCancel} busy={busy} />
      </div>
    </section>
  );
}

/**
 * The procedures on a case, on the case's own panel: what each one is, its teeth and price.
 * While the case is open, another can be added, a price or the teeth changed, or one taken off.
 */
export function CaseProcedureList({ dentalCase, procedures, marks, editable, labTests, onChanged, onError }: {
  dentalCase: DentalCase;
  /** Lab orders billed on this case: taking a procedure off warns about them. */
  labTests: LabOrder[];
  procedures: Procedure[];
  marks: Record<string, DentalToothCondition>;
  editable: boolean;
  onChanged: (message: string) => Promise<void>;
  onError: (message: string) => void;
}) {
  const [editing, setEditing] = useState<string | null>(null);
  const [teeth, setTeeth] = useState('');
  const [price, setPrice] = useState('');
  const [adding, setAdding] = useState(false);
  const [newId, setNewId] = useState('');
  const [newName, setNewName] = useState('');
  const [newTeeth, setNewTeeth] = useState('');
  const [newPrice, setNewPrice] = useState('');
  const [removing, setRemoving] = useState<DentalCaseProcedure | null>(null);

  if (dentalCase.packageId) return null;

  // A case opened before cases held several procedures shows its one procedure as a line.
  const lines = dentalCase.procedures.length > 0
    ? [...dentalCase.procedures].sort((a, b) => a.sequence - b.sequence)
    : [{ id: '', dentalCaseId: dentalCase.id, sequence: 1, procedureId: dentalCase.procedureId, procedureName: dentalCase.procedureName ?? '', teeth: dentalCase.toothNumber, price: dentalCase.baseCost }];

  const call = async (fn: () => Promise<unknown>, message: string) => {
    try {
      await fn();
      await onChanged(message);
      return true;
    } catch (err) {
      onError(err instanceof ApiError ? err.message : 'That did not go through.');
      return false;
    }
  };

  const saveLine = async (lineId: string, name: string) => {
    if (await call(() => api.put(`/api/dentist/cases/${dentalCase.id}/procedures/${lineId}`, { teeth: teeth.trim() || null, price: Number(price) || 0 }), `${name} updated.`)) setEditing(null);
  };

  const add = async () => {
    if (!newId) { onError('Pick the procedure to add.'); return; }
    const line = { procedureId: newId, name: newName, teeth: newTeeth, price: newPrice };
    const problem = lineProblem(line);
    if (problem) { onError(problem); return; }
    const name = newId === OTHER ? newName.trim() : procedures.find((p) => p.id === newId)?.name ?? 'Procedure';
    if (await call(() => api.post(`/api/dentist/cases/${dentalCase.id}/procedures`, asRequest(line)), `${name} added to the case.`)) {
      setAdding(false); setNewId(''); setNewName(''); setNewTeeth(''); setNewPrice('');
    }
  };

  return (
    <div className="case-procedures">
      <table className="plan-lines">
        <thead><tr><th>Procedure</th><th>Teeth</th><th>Amount</th>{editable && <th></th>}</tr></thead>
        <tbody>
          {lines.map((l) => (
            editing === l.id ? (
              <tr key={l.id || 'legacy'}>
                <td>{l.procedureName}</td>
                <td><TeethField value={teeth} marks={marks} onChange={setTeeth} /></td>
                <td><input type="number" min={0} step="0.01" className="num-input" aria-label="Amount" value={price} onChange={(e) => setPrice(e.target.value)} /></td>
                <td className="row-actions">
                  <button type="button" onClick={() => void saveLine(l.id, l.procedureName)}>Save</button>
                  <button type="button" className="ghost" onClick={() => setEditing(null)}>Close</button>
                </td>
              </tr>
            ) : (
              <tr key={l.id || 'legacy'}>
                <td>{l.procedureName}</td>
                <td>{l.teeth ?? '—'}</td>
                <td>{money(l.price)}</td>
                {editable && (
                  <td className="row-actions">
                    {l.id && <button type="button" className="ghost" onClick={() => { setEditing(l.id); setTeeth(l.teeth ?? ''); setPrice(String(l.price)); }}>Edit</button>}
                    {l.id && lines.length > 1 && (
                      <button type="button" className="ghost" onClick={() => {
                        setRemoving(l);
                      }}>Remove</button>
                    )}
                  </td>
                )}
              </tr>
            )
          ))}
          {adding && (
            <tr>
              <td>
                <ProcedureChoice
                  procedureId={newId}
                  name={newName}
                  procedures={procedures}
                  onPick={(id, p) => { setNewId(id); setNewPrice(p === null ? '' : String(p)); }}
                  onName={setNewName}
                />
              </td>
              <td><TeethField value={newTeeth} marks={marks} onChange={setNewTeeth} /></td>
              <td><input type="number" min={0} step="0.01" className="num-input" aria-label="Amount" value={newPrice} onChange={(e) => setNewPrice(e.target.value)} /></td>
              <td className="row-actions">
                <button type="button" onClick={() => void add()}>Add</button>
                <button type="button" className="ghost" onClick={() => setAdding(false)}>Close</button>
              </td>
            </tr>
          )}
        </tbody>
      </table>
      {editable && !adding && (
        <button type="button" className="ghost" onClick={() => { setAdding(true); setNewTeeth(dentalCase.toothNumber ?? ''); }}>+ Add procedure to this case</button>
      )}
      {removing && (
        <CancelWithTestsDialog
          mode="procedure"
          title="Take a procedure off"
          question={`Take ${removing.procedureName} off this case? The case total drops by ${money(removing.price)}.`}
          confirmLabel="Take it off"
          orders={labTests}
          onClose={() => setRemoving(null)}
          onConfirm={async (reason, cancelTests) => {
            await api.post(`/api/dentist/cases/${dentalCase.id}/procedures/${removing.id}/remove`, { reason, cancelLabTests: cancelTests });
            setRemoving(null);
            await onChanged(`${removing.procedureName} taken off the case${cancelTests ? ', with its waiting lab tests' : ''}.`);
          }}
        />
      )}
    </div>
  );
}
