import { useCallback, useState } from 'react';
import { api, ApiError } from '../api/client';
import type { LabReportSummary } from '../api/types';
import { useLoad } from '../shell/useLoad';

const BLANK = { text: '', active: true };

/**
 * A test's ready summaries, edited in Masters → Lab reports. Like an
 * analyte's phrases they save on their own, one at a time, so this sits
 * outside the report's form.
 */
export function LabReportSummaries({ reportId }: { reportId: string }) {
  const [summaries, setSummaries] = useState<LabReportSummary[]>([]);
  const [draft, setDraft] = useState({ ...BLANK });
  const [editing, setEditing] = useState<LabReportSummary | null>(null);
  const [confirmRemove, setConfirmRemove] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    try {
      setSummaries(await api.get<LabReportSummary[]>(`/api/lab/reports/${reportId}/summaries`));
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not load the summaries.');
    }
  }, [reportId]);
  useLoad(load);

  const stopEditing = () => { setEditing(null); setDraft({ ...BLANK }); };

  const post = async (body: { id: string | null; text: string; sequenceOrder: number; active: boolean }) =>
    api.post(`/api/lab/reports/${reportId}/summaries`, body);

  const attempt = async (work: () => Promise<unknown>, failed: string) => {
    setError(null);
    try {
      await work();
      await load();
      return true;
    } catch (err) {
      setError(err instanceof ApiError ? err.message : failed);
      return false;
    }
  };

  const save = async () => {
    const last = Math.max(-1, ...summaries.map((s) => s.sequenceOrder));
    const saved = await attempt(() => post({
      id: editing?.id ?? null,
      text: draft.text.trim(),
      sequenceOrder: editing?.sequenceOrder ?? last + 1,
      active: draft.active,
    }), 'Could not save the summary.');
    if (saved) stopEditing();
  };

  const remove = async (s: LabReportSummary) => {
    const removed = await attempt(() => api.post(`/api/lab/summaries/${s.id}/remove`), 'Could not delete the summary.');
    if (!removed) return;
    setConfirmRemove(null);
    if (editing?.id === s.id) stopEditing();
  };

  /** Swaps two neighbours, renumbering both so equal numbers cannot stick. */
  const move = (index: number, by: number) => {
    const order = [...summaries];
    const [row] = order.splice(index, 1);
    order.splice(index + by, 0, row);
    void attempt(async () => {
      for (const [i, s] of order.entries())
        if (s.sequenceOrder !== i)
          await post({ id: s.id, text: s.text, sequenceOrder: i, active: s.active });
    }, 'Could not change the order.');
  };

  return (
    <div className="overlay-body settings-form">
      <h3 className="sub-heading">Ready summaries</h3>
      {error && <p className="auth-error">{error}</p>}
      <p className="hint">
        What this test reads overall — “Widal test negative.” The counter picks one at the end of the
        results and can still edit it. It prints as “Summary” under the test.
      </p>

      <table>
        <thead><tr><th>Summary</th><th></th></tr></thead>
        <tbody>
          {summaries.map((s, index) => (
            <tr key={s.id}>
              <td className="test-summary-text">{s.text}{!s.active && ' (inactive)'}</td>
              <td className="row-actions">
                <button type="button" className="ghost" aria-label="Move up" disabled={index === 0} onClick={() => move(index, -1)}>↑</button>
                <button type="button" className="ghost" aria-label="Move down" disabled={index === summaries.length - 1} onClick={() => move(index, 1)}>↓</button>
                <button type="button" className="ghost" onClick={() => {
                  setEditing(s);
                  setConfirmRemove(null);
                  setDraft({ text: s.text, active: s.active });
                }}>
                  Edit
                </button>
                {confirmRemove === s.id ? (
                  <>
                    <button type="button" className="ghost" onClick={() => void remove(s)}>Really delete</button>
                    <button type="button" className="ghost" onClick={() => setConfirmRemove(null)}>Keep</button>
                  </>
                ) : (
                  <button type="button" className="ghost" onClick={() => setConfirmRemove(s.id)}>Delete</button>
                )}
              </td>
            </tr>
          ))}
          {summaries.length === 0 && (
            <tr><td colSpan={2}>None yet — the counter types the summary, or uses Suggest.</td></tr>
          )}
        </tbody>
      </table>

      <div className="settings-row">
        <label htmlFor="lab-summary-text">{editing ? 'Edit summary' : 'Add a summary'}</label>
        <textarea
          id="lab-summary-text"
          rows={2}
          value={draft.text}
          onChange={(e) => setDraft({ ...draft, text: e.target.value })}
          placeholder="Exactly as it should read on the report"
        />
      </div>

      <label className="checkbox-label">
        <input type="checkbox" checked={draft.active} onChange={() => setDraft({ ...draft, active: !draft.active })} />
        <span>Active — an inactive summary is not offered at the counter</span>
      </label>

      <div className="inline-form">
        <button type="button" disabled={!draft.text.trim()} onClick={() => void save()}>
          {editing ? 'Save summary' : 'Add summary'}
        </button>
        {editing && <button type="button" className="ghost" onClick={stopEditing}>Cancel edit</button>}
      </div>
    </div>
  );
}
