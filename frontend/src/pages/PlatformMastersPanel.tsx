import { useCallback, useState } from 'react';
import type { FormEvent } from 'react';
import { api, ApiError } from '../api/client';
import type { SharedImportProfile } from '../api/types';
import { useLoad } from '../shell/useLoad';
import { useModalBehaviour } from '../shell/useModalBehaviour';

const EMPTY_ID = '00000000-0000-0000-0000-000000000000';

const BLANK: SharedImportProfile = {
  id: EMPTY_ID,
  name: '',
  description: '',
  columnMap: '',
  dateFormats: 'dd/MM/yyyy|dd-MM-yyyy|yyyy-MM-dd',
  expiryFormats: 'M/yyyy|MM/yyyy|MMM-yy|MMM-yyyy|MM-yyyy|MM/yy',
  defaultGstRate: 5,
  isActive: true,
};

/**
 * Shared masters: lists kept once for every clinic and maintained here, instead of a copy in
 * each clinic. Clinics see them read-only. Supplier import formats first; the vaccine
 * schedule, medicines and tests follow (docs/SHARED_MASTERS.md).
 */
export function PlatformMastersPanel() {
  const [profiles, setProfiles] = useState<SharedImportProfile[]>([]);
  const [editing, setEditing] = useState<SharedImportProfile | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [status, setStatus] = useState<string | null>(null);

  const load = useCallback(async () => {
    setError(null);
    try {
      setProfiles(await api.get<SharedImportProfile[]>('/api/platform/masters/import-profiles'));
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not load the shared masters.');
    }
  }, []);

  useLoad(load);

  const saved = (profile: SharedImportProfile) => {
    setEditing(null);
    setStatus(`Saved "${profile.name}" - every clinic sees it now.`);
    void load();
  };

  return (
    <section className="card">
      <div className="inline-form">
        <h2>Supplier import formats</h2>
        <button type="button" onClick={() => { setStatus(null); setEditing({ ...BLANK }); }}>+ New format</button>
      </div>
      <p className="hint">
        How each supplier's bill file is read on the Pharmacy import screen. Kept once for every clinic: a format added or
        corrected here is used by all of them at once. Clinics cannot change these; a format switched off disappears from
        their list (stock already imported with it is not touched).
      </p>
      {error && <p className="auth-error">{error}</p>}
      {status && <p className="hint status-line">{status}</p>}

      <table>
        <thead>
          <tr><th>Format</th><th>Bill date as</th><th>Expiry as</th><th className="num">Default GST %</th><th>In use</th><th /></tr>
        </thead>
        <tbody>
          {profiles.map((p) => (
            <tr key={p.id}>
              <td>
                <strong>{p.name}</strong>
                {p.description && <div className="hint">{p.description}</div>}
              </td>
              <td>{p.dateFormats.split('|').join(', ')}</td>
              <td>{p.expiryFormats.split('|').join(', ')}</td>
              <td className="num">{p.defaultGstRate}</td>
              <td>{p.isActive ? 'Yes' : 'Switched off'}</td>
              <td><button type="button" className="ghost" onClick={() => { setStatus(null); setEditing({ ...p }); }}>Edit</button></td>
            </tr>
          ))}
          {profiles.length === 0 && (
            <tr><td colSpan={6} className="hint">No formats yet - they are made when the first clinic registers, or add one.</td></tr>
          )}
        </tbody>
      </table>

      {editing && <ImportProfileDialog profile={editing} onClose={() => setEditing(null)} onSaved={saved} />}
    </section>
  );
}

function ImportProfileDialog({ profile, onClose, onSaved }: {
  profile: SharedImportProfile;
  onClose: () => void;
  onSaved: (p: SharedImportProfile) => void;
}) {
  const [draft, setDraft] = useState(profile);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const cardRef = useModalBehaviour(onClose);
  const set = (change: Partial<SharedImportProfile>) => setDraft((d) => ({ ...d, ...change }));

  const save = async (e: FormEvent) => {
    e.preventDefault();
    setBusy(true);
    setError(null);
    try {
      onSaved(await api.post<SharedImportProfile>('/api/platform/masters/import-profiles', draft));
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not save the format.');
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="overlay" role="dialog" aria-modal="true" aria-label="Supplier import format">
      <div className="overlay-card" ref={cardRef}>
        <div className="overlay-head"><h2>{profile.id === EMPTY_ID ? 'New supplier format' : profile.name}</h2></div>
        <form className="overlay-body" onSubmit={save}>
          <div className="settings-row">
            <label htmlFor="ip-name">Name</label>
            <input id="ip-name" value={draft.name} onChange={(e) => set({ name: e.target.value })} required autoFocus />
          </div>
          <div className="settings-row">
            <label htmlFor="ip-desc">Description</label>
            <input id="ip-desc" value={draft.description ?? ''} onChange={(e) => set({ description: e.target.value })} />
          </div>
          <div className="settings-row">
            <label htmlFor="ip-map">Column map</label>
            <textarea id="ip-map" rows={10} value={draft.columnMap} onChange={(e) => set({ columnMap: e.target.value })} />
          </div>
          <p className="hint">One line per field: our field = the column name in the supplier's file, e.g. BillNo=FeedNo.</p>
          <div className="settings-row">
            <label htmlFor="ip-dates">Bill date formats</label>
            <input id="ip-dates" value={draft.dateFormats} onChange={(e) => set({ dateFormats: e.target.value })} />
          </div>
          <div className="settings-row">
            <label htmlFor="ip-expiry">Expiry formats</label>
            <input id="ip-expiry" value={draft.expiryFormats} onChange={(e) => set({ expiryFormats: e.target.value })} />
          </div>
          <p className="hint">Most likely first, separated by | (for example dd/MM/yyyy|dd-MM-yyyy). An expiry is taken as the month's end.</p>
          <div className="settings-row">
            <label htmlFor="ip-gst">Default GST %</label>
            <input id="ip-gst" type="number" min={0} max={28} step="0.01" value={draft.defaultGstRate}
              onChange={(e) => set({ defaultGstRate: Number(e.target.value) })} />
          </div>
          <div className="settings-row">
            <label htmlFor="ip-active">In use</label>
            <input id="ip-active" type="checkbox" checked={draft.isActive} onChange={(e) => set({ isActive: e.target.checked })} />
          </div>
          {error && <p className="auth-error">{error}</p>}
          <div className="overlay-actions">
            <button type="submit" disabled={busy}>Save for every clinic</button>
            <button type="button" className="ghost" onClick={onClose}>Cancel</button>
          </div>
        </form>
      </div>
    </div>
  );
}
