import { useEffect, useRef, useState } from 'react';
import { api, ApiError } from '../api/client';
import type { DentalToothCondition, DentalToothRecord, PatientLookup } from '../api/types';
import { useModalBehaviour } from '../shell/useModalBehaviour';
import { ToothChart, ToothLegend } from './ToothChart';
import { CONDITIONS, conditionLabel, day } from './teeth';
import { ToothShape } from './ToothShape';

/** FDI quadrants of the lower jaw: 3 and 4, and the milk teeth's 7 and 8. */
const LOWER_JAW = ['3', '4', '7', '8'];

/**
 * The patient's tooth chart: every tooth that is not simply healthy, with what is wrong
 * with it. Click a tooth to set or clear its condition.
 */
export function ChartTab({ patient, records, onChanged, onStatus }: {
  patient: PatientLookup;
  records: DentalToothRecord[];
  onChanged: () => Promise<void>;
  onStatus: (message: string) => void;
}) {
  const [milk, setMilk] = useState(() => records.some((r) => Number(r.tooth[0]) >= 5));
  const [editing, setEditing] = useState<string | null>(null);
  const marks = Object.fromEntries(records.map((r) => [r.tooth, r.condition])) as Record<string, DentalToothCondition>;

  return (
    <>
      <section className="card">
        <h2>Tooth chart</h2>
        <p className="hint">Click a tooth to record what is wrong with it, or to set it back to healthy.</p>
        <ToothChart marks={marks} onTooth={setEditing} milk={milk} />
        <label className="checkbox-label">
          <input type="checkbox" checked={milk} onChange={() => setMilk(!milk)} />
          <span>Show milk teeth</span>
        </label>
        <ToothLegend />
      </section>

      <section className="card">
        <h2>Recorded</h2>
        <table>
          <thead><tr><th>Tooth</th><th>Condition</th><th>Note</th><th>Recorded</th></tr></thead>
          <tbody>
            {records.map((r) => (
              <tr key={r.id} className="case-row" tabIndex={0} onClick={() => setEditing(r.tooth)}
                onKeyDown={(e) => { if (e.key === 'Enter') setEditing(r.tooth); }}>
                <td>{r.tooth}</td>
                <td><span className={`tooth-key tooth-${r.condition}`}>{conditionLabel(r.condition)}</span></td>
                <td>{r.note ?? '—'}</td>
                <td>{day(r.recordedOn)}</td>
              </tr>
            ))}
            {records.length === 0 && <tr><td colSpan={4}>Nothing recorded - every tooth is taken as healthy.</td></tr>}
          </tbody>
        </table>
      </section>

      {editing && (
        <ToothDialog
          tooth={editing}
          current={records.find((r) => r.tooth === editing) ?? null}
          onClose={() => setEditing(null)}
          onSave={async (condition, note) => {
            await api.post(`/api/dentist/patients/${patient.id}/chart`, { tooth: editing, condition, note });
            await onChanged();
            onStatus(condition ? `Tooth ${editing} marked ${conditionLabel(condition).toLowerCase()}.` : `Tooth ${editing} set back to healthy.`);
            setEditing(null);
          }}
        />
      )}
    </>
  );
}

function ToothDialog({ tooth, current, onSave, onClose }: {
  tooth: string;
  current: DentalToothRecord | null;
  onSave: (condition: DentalToothCondition | null, note: string | null) => Promise<void>;
  onClose: () => void;
}) {
  const [condition, setCondition] = useState<DentalToothCondition | ''>(current?.condition ?? '');
  const [note, setNote] = useState(current?.note ?? '');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const cardRef = useModalBehaviour(onClose);
  const firstRef = useRef<HTMLInputElement>(null);
  useEffect(() => { const t = setTimeout(() => firstRef.current?.focus(), 0); return () => clearTimeout(t); }, []);

  const save = async (value: DentalToothCondition | null) => {
    setBusy(true);
    setError(null);
    try {
      await onSave(value, value ? note.trim() || null : null);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not save the tooth.');
      setBusy(false);
    }
  };

  return (
    <div className="overlay" role="dialog" aria-modal="true" aria-label={`Tooth ${tooth}`}>
      <div className="overlay-card" ref={cardRef}>
        <div className="overlay-head"><h2>Tooth {tooth}</h2></div>
        <form className="overlay-body" onSubmit={(e) => { e.preventDefault(); if (condition) void save(condition); }}>
          {error && <p className="auth-error">{error}</p>}
          <div className="condition-grid">
            {CONDITIONS.map((c, i) => (
              <label key={c.value} className={`condition-option tooth-${c.value}`}>
                <input
                  ref={i === 0 ? firstRef : undefined}
                  type="radio"
                  name="condition"
                  checked={condition === c.value}
                  onChange={() => setCondition(c.value)}
                />
                <ToothShape tooth={tooth} condition={c.value} lower={LOWER_JAW.includes(tooth[0])} size={0.85} />
                <span>{c.label}</span>
              </label>
            ))}
          </div>
          <div className="settings-row">
            <label>Note</label>
            <input value={note} onChange={(e) => setNote(e.target.value)} placeholder="e.g. distal caries, sensitive to cold" />
          </div>
          <div className="overlay-actions">
            <button type="submit" disabled={busy || !condition}>Save</button>
            {current && <button type="button" className="ghost" disabled={busy} onClick={() => void save(null)}>Set healthy</button>}
            <button type="button" className="ghost" onClick={onClose}>Close</button>
          </div>
        </form>
      </div>
    </div>
  );
}
