import { useEffect, useMemo, useState, type FormEvent } from 'react';
import { api, ApiError } from '../api/client';
import type { DiagnosticTest, Doctor, HealthPackage } from '../api/types';
import { useModalBehaviour } from '../shell/useModalBehaviour';
import { ClearAndCancel } from '../shell/ClearAndCancel';

interface Props {
  existing: HealthPackage | null;
  onClose: () => void;
  onSaved: (message: string) => void;
}

/**
 * A health package: "Diabetes package - six tests and one consultation with a
 * doctor for ₹1999". The tests come from the test master; the consultation is
 * used later at the OPD desk, where booking the patient finds it and charges
 * no fee. Bills already raised keep the package as it was sold.
 */
export function PackageEditorDialog({ existing, onClose, onSaved }: Props) {
  const [name, setName] = useState(existing?.name ?? '');
  const [price, setPrice] = useState(existing ? String(existing.price) : '');
  const [consultation, setConsultation] = useState(existing?.includesConsultation ?? true);
  const [doctorId, setDoctorId] = useState(existing?.consultationDoctorId ?? '');
  const [validDays, setValidDays] = useState(existing ? String(existing.validDays) : '30');
  const [description, setDescription] = useState(existing?.description ?? '');
  const [active, setActive] = useState(existing?.active ?? true);
  const [testIds, setTestIds] = useState<string[]>(existing?.tests.map((t) => t.testId) ?? []);

  const [tests, setTests] = useState<DiagnosticTest[]>([]);
  const [doctors, setDoctors] = useState<Doctor[]>([]);
  const [search, setSearch] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    void api.get<DiagnosticTest[]>('/api/diagnostics/tests?activeOnly=true').then(setTests).catch(() => setTests([]));
    void api.get<Doctor[]>('/api/doctors').then(setDoctors).catch(() => setDoctors([]));
  }, []);

  const chosen = useMemo(() => testIds
    .map((id) => tests.find((t) => t.id === id) ?? existing?.tests.find((t) => t.testId === id))
    .filter((t) => t !== undefined), [testIds, tests, existing]);

  /** What the tests would cost one by one - so the desk sees what the package saves. */
  const listTotal = useMemo(() => testIds.reduce((sum, id) => sum + (tests.find((t) => t.id === id)?.price ?? 0), 0), [testIds, tests]);

  const matches = useMemo(() => {
    const term = search.trim().toLowerCase();
    if (!term) return [];
    return tests.filter((t) => !testIds.includes(t.id)
      && (t.name.toLowerCase().includes(term) || t.category.toLowerCase().includes(term))).slice(0, 8);
  }, [search, tests, testIds]);

  /**
   * Back to how this opened — empty for a new record, the saved values for
   * one being edited. Nothing is written, so Clear can lose only what has
   * been typed since.
   */
  const clear = () => {
    setName(existing?.name ?? '');
    setPrice(existing ? String(existing.price) : '');
    setConsultation(existing?.includesConsultation ?? true);
    setDoctorId(existing?.consultationDoctorId ?? '');
    setValidDays(existing ? String(existing.validDays) : '30');
    setDescription(existing?.description ?? '');
    setActive(existing?.active ?? true);
    setTestIds(existing?.tests.map((t) => t.testId) ?? []);
    setSearch('');
    setError(null);
  };

  const save = async (e: FormEvent) => {
    e.preventDefault();
    if (!name.trim()) { setError('Package name is required.'); return; }
    if (testIds.length === 0 && !consultation) { setError('Add at least one test, or include a consultation.'); return; }

    setError(null);
    setBusy(true);
    try {
      const saved = await api.post<HealthPackage>('/api/diagnostics/packages', {
        id: existing?.id ?? null,
        name: name.trim(),
        price: Number(price) || 0,
        includesConsultation: consultation,
        consultationDoctorId: consultation && doctorId ? doctorId : null,
        validDays: Math.max(0, Math.floor(Number(validDays) || 0)),
        description: description.trim() || null,
        active,
        testIds,
      });
      onSaved(`${saved.name} saved.`);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not save the package.');
      setBusy(false);
    }
  };

  const remove = async () => {
    if (!existing) return;
    if (!window.confirm(`Delete the ${existing.name} package?`)) return;
    setError(null);
    setBusy(true);
    try {
      await api.post(`/api/diagnostics/packages/${existing.id}/remove`);
      onSaved(`${existing.name} deleted.`);
    } catch (err) {
      // "Already sold, deactivate instead" lands here.
      setError(err instanceof ApiError ? err.message : 'Could not delete the package.');
      setBusy(false);
    }
  };

  const cardRef = useModalBehaviour(onClose);

  return (
    <div className="overlay" role="dialog" aria-modal="true" aria-label="Health package">
      <div className="overlay-card" ref={cardRef}>
        <div className="overlay-head">
          <h2>{existing ? existing.name : 'New package'}</h2>
          <button type="button" onClick={onClose}>Close</button>
        </div>

        <form className="overlay-body settings-form" onSubmit={save}>
          {error && <p className="auth-error">{error}</p>}

          <div className="settings-row">
            <label>Package name</label>
            <input value={name} onChange={(e) => setName(e.target.value)} placeholder="Diabetes package" autoFocus />
          </div>

          <div className="settings-row">
            <label>Package price</label>
            <input type="number" min={0} step="0.01" value={price} onChange={(e) => setPrice(e.target.value)} />
            {listTotal > 0 && (
              <p className="hint">The tests on their own: ₹{listTotal.toFixed(2)}{consultation ? ', plus the consultation' : ''}.</p>
            )}
          </div>

          <div className="settings-row">
            <label>Tests</label>
            <input placeholder="Search tests to add" value={search} onChange={(e) => setSearch(e.target.value)} />
            {matches.length > 0 && (
              <div className="package-matches">
                {matches.map((t) => (
                  <button key={t.id} type="button" className="ghost"
                          onClick={() => { setTestIds((ids) => [...ids, t.id]); setSearch(''); }}>
                    + {t.name} <span className="hint">₹{t.price.toFixed(0)}</span>
                  </button>
                ))}
              </div>
            )}
            <ul className="package-tests">
              {chosen.map((t) => {
                const id = 'testId' in t ? t.testId : t.id;
                const label = 'testName' in t ? t.testName : t.name;
                return (
                  <li key={id}>
                    {label}
                    <button type="button" className="ghost" onClick={() => setTestIds((ids) => ids.filter((x) => x !== id))}>Remove</button>
                  </li>
                );
              })}
              {chosen.length === 0 && <li className="hint">No tests yet.</li>}
            </ul>
          </div>

          <label className="checkbox-label">
            <input type="checkbox" checked={consultation} onChange={() => setConsultation(!consultation)} />
            <span>Includes one doctor consultation</span>
          </label>

          {consultation && (
            <>
              <div className="settings-row">
                <label>Consultation with</label>
                <select value={doctorId} onChange={(e) => setDoctorId(e.target.value)}>
                  <option value="">Any doctor</option>
                  {doctors.filter((d) => d.isActive || d.id === doctorId).map((d) => <option key={d.id} value={d.id}>{d.name}</option>)}
                </select>
              </div>
              <div className="settings-row">
                <label>Use within (days)</label>
                <input type="number" min={0} step={1} value={validDays} onChange={(e) => setValidDays(e.target.value)} />
                <p className="hint">Days after the bill that the consultation can still be used. 0 for no limit.</p>
              </div>
            </>
          )}

          <div className="settings-row span-2">
            <label>Description</label>
            <input value={description} onChange={(e) => setDescription(e.target.value)} placeholder="Optional" />
          </div>

          <label className="checkbox-label">
            <input type="checkbox" checked={active} onChange={() => setActive(!active)} />
            <span>Active <span className="hint">(only active packages can be sold)</span></span>
          </label>

          <div className="settings-actions">
            <button type="submit" className="primary" disabled={busy}>Save</button>
            {existing && <button type="button" className="danger" disabled={busy} onClick={() => void remove()}>Delete</button>}
            <ClearAndCancel onClear={clear} onCancel={onClose} busy={busy} />
          </div>
        </form>
      </div>
    </div>
  );
}
