import { useEffect, useState, type FormEvent } from 'react';
import { api, ApiError } from '../api/client';
import type { DiagnosticTest, LabReport } from '../api/types';
import { useGeneralSettings } from '../settings/SettingsContext';
import { useModalBehaviour } from '../shell/useModalBehaviour';
import { ClearAndCancel } from '../shell/ClearAndCancel';

interface Props {
  existing: DiagnosticTest | null;
  onClose: () => void;
  onSaved: (message: string) => void;
}

/**
 * One diagnostic test, added or edited over the screen — the same shape the
 * Medicines screen uses for a product, rather than a permanent side panel
 * that would sit half-empty beside the grid whenever nothing is selected.
 */
export function TestEditorDialog({ existing, onClose, onSaved }: Props) {
  const [name, setName] = useState(existing?.name ?? '');
  const [category, setCategory] = useState(existing?.category ?? '');
  const [price, setPrice] = useState(existing ? String(existing.price) : '');
  const [active, setActive] = useState(existing?.active ?? true);
  const [labReportId, setLabReportId] = useState(existing?.labReportId ?? '');
  const labOn = useGeneralSettings()?.pathologyLabEnabled ?? false;
  const [labReports, setLabReports] = useState<LabReport[]>([]);

  const [categories, setCategories] = useState<string[]>([]);
  const [nameMissing, setNameMissing] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    if (!labOn) return;
    void api.get<LabReport[]>('/api/lab/reports').then(setLabReports).catch(() => {
      // Without the list the link cannot be changed here; the name match still works.
    });
  }, [labOn]);

  // The lab report this test would go to as it stands: the linked one, else the same name.
  const sameName = labReports.find((r) => r.active && r.name.trim().toLowerCase() === name.trim().toLowerCase());
  const linked = labReports.find((r) => r.id === labReportId);

  useEffect(() => {
    void api.get<string[]>('/api/diagnostics/tests/categories').then(setCategories).catch(() => {
      // Optional enrichment: an empty list here costs a little typing, not
      // correctness, and no screen states anything about it being empty.
    });
  }, []);

  /**
   * Back to how this opened — empty for a new record, the saved values for
   * one being edited. Nothing is written, so Clear can lose only what has
   * been typed since.
   */
  const clear = () => {
    setName(existing?.name ?? '');
    setCategory(existing?.category ?? '');
    setPrice(existing ? String(existing.price) : '');
    setActive(existing?.active ?? true);
    setLabReportId(existing?.labReportId ?? '');
    setNameMissing(false);
    setError(null);
  };

  const save = async (e: FormEvent) => {
    e.preventDefault();

    if (!name.trim()) {
      // Marked as well as said: the field itself is what has to change.
      setNameMissing(true);
      setError('Test name is required.');
      return;
    }

    setNameMissing(false);
    setError(null);
    setBusy(true);
    try {
      const saved = await api.post<DiagnosticTest>('/api/diagnostics/tests', {
        id: existing?.id ?? null,
        name: name.trim(),
        category: category.trim(),
        price: Number(price) || 0,
        active,
        labReportId: labReportId || null,
      });
      onSaved(`${saved.name} saved.`);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not save the test.');
      setBusy(false);
    }
  };

  const remove = async () => {
    if (!existing) return;
    if (!window.confirm(`Delete ${existing.name}?`)) return;

    setError(null);
    setBusy(true);
    try {
      await api.post(`/api/diagnostics/tests/${existing.id}/remove`);
      onSaved(`${existing.name} deleted.`);
    } catch (err) {
      // The "already billed, deactivate instead" refusal lands here, and is
      // the whole reason this message is shown rather than swallowed.
      setError(err instanceof ApiError ? err.message : 'Could not delete the test.');
      setBusy(false);
    }
  };

  const cardRef = useModalBehaviour(onClose);

  return (
    <div className="overlay" role="dialog" aria-modal="true" aria-label="Test">
      <div className="overlay-card" ref={cardRef}>
        <div className="overlay-head">
          <h2>{existing ? existing.name : 'New test'}</h2>
        </div>

        <form className="overlay-body settings-form" onSubmit={save}>
          {error && <p className="auth-error">{error}</p>}

          <div className="settings-row">
            <label>Test name</label>
            <input
              value={name}
              // Never left red once it is right.
              onChange={(e) => { setName(e.target.value); if (e.target.value.trim()) setNameMissing(false); }}
              className={nameMissing ? 'field-missing' : undefined}
              autoFocus
            />
          </div>

          <div className="settings-row">
            <label>Category</label>
            {/* A suggest list, not a closed set — the clinic's own vocabulary
                matters, but a bare box invites eight spellings of one word. */}
            <input value={category} onChange={(e) => setCategory(e.target.value)} list="test-categories" />
            <datalist id="test-categories">
              {categories.map((c) => <option key={c} value={c} />)}
            </datalist>
            <p className="hint">Left blank, this becomes “Others”.</p>
          </div>

          <div className="settings-row">
            <label>Price</label>
            <input type="number" min={0} step="0.01" value={price} onChange={(e) => setPrice(e.target.value)} />
          </div>

          {labOn && (
            <div className="settings-row">
              <label>Pathology Lab report</label>
              <select value={labReportId} onChange={(e) => setLabReportId(e.target.value)}>
                <option value="">{sameName ? `Same name: ${sameName.name}` : 'Not a lab test (stays with Diagnostics)'}</option>
                {labReports.filter((r) => r.active || r.id === labReportId).map((r) => (
                  <option key={r.id} value={r.id}>{r.name}</option>
                ))}
              </select>
              <p className="hint">
                {linked || sameName
                  ? `Billing this test sends it to the Pathology Lab as ${(linked ?? sameName)!.name}, for the sample and results. The patient pays here, once.`
                  : 'Billing this test does not send anything to the Pathology Lab - for an X-ray, an ECG, a test sent outside.'}
              </p>
            </div>
          )}

          <label className="checkbox-label">
            <input type="checkbox" checked={active} onChange={() => setActive(!active)} />
            <span>Active — an inactive test stays in the master but leaves billing</span>
          </label>

          <div className="overlay-actions">
            <button type="submit" disabled={busy}>Save</button>
            {existing && (
              <button type="button" className="ghost" disabled={busy} onClick={() => void remove()}>
                Delete
              </button>
            )}
            <ClearAndCancel onClear={clear} onCancel={onClose} busy={busy} />
          </div>
        </form>
      </div>
    </div>
  );
}
