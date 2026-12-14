import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { api, ApiError } from '../api/client';
import type { Gender, LabAnalyte, LabAnalyteReferenceRange, LabResultPhrase } from '../api/types';
import { useModalBehaviour } from '../shell/useModalBehaviour';
import { useLoad } from '../shell/useLoad';
import { ClearAndCancel } from '../shell/ClearAndCancel';
import { ConfirmDialog } from '../shell/ConfirmDialog';

interface Props {
  existing: LabAnalyte | null;
  onClose: () => void;
  onSaved: (message: string) => void;
}

const BLANK_PHRASE = {
  text: '',
  guideAnalyteId: '',
  guideLow: '',
  guideHigh: '',
  sequenceOrder: '0',
  active: true,
};

const BLANK_RANGE = {
  gender: '' as Gender | '',
  minAgeYears: '',
  maxAgeYears: '',
  lowValue: '',
  highValue: '',
  textRange: '',
  label: '',
};

/** Empty box → null, so "no lower bound" is distinct from "zero". A
 * haemoglobin range with a low bound of 0 flags nothing. */
function num(value: string): number | null {
  return value.trim() === '' ? null : Number(value);
}

function describeRange(r: LabAnalyteReferenceRange): string {
  if (r.textRange) return r.textRange;
  if (r.lowValue !== null && r.highValue !== null) return `${r.lowValue} – ${r.highValue}`;
  if (r.lowValue !== null) return `> ${r.lowValue}`;
  if (r.highValue !== null) return `< ${r.highValue}`;
  return '—';
}

/** "Hemoglobin 8 – 10.5", or "Always" for a phrase nothing predicts. */
function describeGuide(p: LabResultPhrase): string {
  if (!p.guideAnalyteName) return 'Always';
  if (p.guideLow !== null && p.guideHigh !== null) return `${p.guideAnalyteName} ${p.guideLow} – ${p.guideHigh}`;
  if (p.guideLow !== null) return `${p.guideAnalyteName} ${p.guideLow} and above`;
  if (p.guideHigh !== null) return `${p.guideAnalyteName} up to ${p.guideHigh}`;
  return 'Always';
}

function describeApplies(r: LabAnalyteReferenceRange): string {
  const parts: string[] = [];
  parts.push(r.gender ?? 'Any sex');
  if (r.minAgeYears !== null && r.maxAgeYears !== null) parts.push(`${r.minAgeYears}–${r.maxAgeYears}y`);
  else if (r.minAgeYears !== null) parts.push(`${r.minAgeYears}y+`);
  else if (r.maxAgeYears !== null) parts.push(`under ${r.maxAgeYears}y`);
  else parts.push('any age');
  return parts.join(' · ');
}

/**
 * One analyte and the reference ranges that decide whether a result reads as
 * normal.
 *
 * The ranges are saved individually and immediately, not with the analyte —
 * a new analyte has no id to hang them off until it is saved once, and
 * pretending otherwise leads to ranges silently lost on a first save. So the
 * range section only appears for an analyte that already exists, and the
 * dialog says so rather than showing dead controls.
 */
export function LabAnalyteEditorDialog({ existing, onClose, onSaved }: Props) {
  const [name, setName] = useState(existing?.name ?? '');
  const [category, setCategory] = useState(existing?.category ?? '');
  const [units, setUnits] = useState(existing?.units ?? '');
  const [method, setMethod] = useState(existing?.method ?? '');
  const [decimalPlaces, setDecimalPlaces] = useState(String(existing?.decimalPlaces ?? 1));
  const [sequenceOrder, setSequenceOrder] = useState(String(existing?.sequenceOrder ?? 0));
  const [active, setActive] = useState(existing?.active ?? true);

  const [categories, setCategories] = useState<string[]>([]);
  const [numericAnalytes, setNumericAnalytes] = useState<LabAnalyte[]>([]);
  const [ranges, setRanges] = useState<LabAnalyteReferenceRange[]>([]);
  const [draft, setDraft] = useState({ ...BLANK_RANGE });
  const [editingRangeId, setEditingRangeId] = useState<string | null>(null);

  const [confirmDelete, setConfirmDelete] = useState(false);
  const [removingRange, setRemovingRange] = useState<LabAnalyteReferenceRange | null>(null);

  const [phrases, setPhrases] = useState<LabResultPhrase[]>([]);
  const [phraseDraft, setPhraseDraft] = useState({ ...BLANK_PHRASE });
  const [editingPhraseId, setEditingPhraseId] = useState<string | null>(null);
  const [confirmRemovePhrase, setConfirmRemovePhrase] = useState<string | null>(null);

  const [nameMissing, setNameMissing] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    void api.get<string[]>('/api/lab/analytes/categories').then(setCategories).catch(() => {
      // Optional enrichment: an empty list here costs a little typing, not
      // correctness, and no screen states anything about it being empty.
    });

    // Only numeric analytes can guide a phrase - a band like "haemoglobin 8
    // to 10.5" means nothing against a worded result.
    void api.get<LabAnalyte[]>('/api/lab/analytes')
      .then((all) => setNumericAnalytes(all.filter((a) => a.resultType === 'Numeric' && a.active)))
      .catch(() => { /* the phrase still saves without a guide */ });
  }, []);

  const loadRanges = useCallback(async () => {
    if (!existing) return;
    try {
      setRanges(await api.get<LabAnalyteReferenceRange[]>(`/api/lab/analytes/${existing.id}/ranges`));
    } catch { /* the analyte is still editable without them */ }
  }, [existing]);

  useLoad(loadRanges);

  const loadPhrases = useCallback(async () => {
    if (!existing) return;
    try {
      setPhrases(await api.get<LabResultPhrase[]>(`/api/lab/analytes/${existing.id}/phrases`));
    } catch { /* the analyte is still editable without them */ }
  }, [existing]);

  useLoad(loadPhrases);

  const savePhrase = async () => {
    if (!existing) return;
    setError(null);
    try {
      await api.post(`/api/lab/analytes/${existing.id}/phrases`, {
        id: editingPhraseId,
        text: phraseDraft.text.trim(),
        guideAnalyteId: phraseDraft.guideAnalyteId || null,
        guideLow: num(phraseDraft.guideLow),
        guideHigh: num(phraseDraft.guideHigh),
        sequenceOrder: Number(phraseDraft.sequenceOrder) || 0,
        active: phraseDraft.active,
      });
      setPhraseDraft({ ...BLANK_PHRASE });
      setEditingPhraseId(null);
      await loadPhrases();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not save the phrase.');
    }
  };

  const editPhrase = (p: LabResultPhrase) => {
    setEditingPhraseId(p.id);
    setConfirmRemovePhrase(null);
    setPhraseDraft({
      text: p.text,
      guideAnalyteId: p.guideAnalyteId ?? '',
      guideLow: p.guideLow?.toString() ?? '',
      guideHigh: p.guideHigh?.toString() ?? '',
      sequenceOrder: p.sequenceOrder.toString(),
      active: p.active,
    });
  };

  const removePhrase = async (p: LabResultPhrase) => {
    setError(null);
    try {
      await api.post(`/api/lab/phrases/${p.id}/remove`);
      setConfirmRemovePhrase(null);
      await loadPhrases();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not delete the phrase.');
    }
  };

  /**
   * Back to how this opened — empty for a new record, the saved values for
   * one being edited. Nothing is written, so Clear can lose only what has
   * been typed since.
   */
  const clear = () => {
    setName(existing?.name ?? '');
    setCategory(existing?.category ?? '');
    setUnits(existing?.units ?? '');
    setMethod(existing?.method ?? '');
    setDecimalPlaces(String(existing?.decimalPlaces ?? 1));
    setSequenceOrder(String(existing?.sequenceOrder ?? 0));
    setActive(existing?.active ?? true);
    setDraft({ ...BLANK_RANGE });
    setEditingRangeId(null);
    setNameMissing(false);
    setError(null);
  };

  const save = async (e: FormEvent) => {
    e.preventDefault();

    if (!name.trim()) {
      setNameMissing(true);
      setError('Analyte name is required.');
      return;
    }

    setNameMissing(false);
    setError(null);
    setBusy(true);
    try {
      const saved = await api.post<LabAnalyte>('/api/lab/analytes', {
        id: existing?.id ?? null,
        name: name.trim(),
        category: category.trim(),
        units: units.trim(),
        method: method.trim() || null,
        decimalPlaces: Number(decimalPlaces) || 0,
        sequenceOrder: Number(sequenceOrder) || 0,
        active,
      });
      onSaved(`${saved.name} saved.`);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not save the analyte.');
      setBusy(false);
    }
  };

  /** Asked for by ConfirmDialog, which shows anything thrown from here. */
  const remove = async () => {
    if (!existing) return;
    setError(null);
    setBusy(true);
    try {
      await api.post(`/api/lab/analytes/${existing.id}/remove`);
      onSaved(`${existing.name} deleted.`);
    } catch (err) {
      setBusy(false);
      throw err;
    }
  };

  const saveRange = async () => {
    if (!existing) return;
    setError(null);
    try {
      await api.post(`/api/lab/analytes/${existing.id}/ranges`, {
        id: editingRangeId,
        gender: draft.gender === '' ? null : draft.gender,
        minAgeYears: num(draft.minAgeYears),
        maxAgeYears: num(draft.maxAgeYears),
        lowValue: num(draft.lowValue),
        highValue: num(draft.highValue),
        textRange: draft.textRange.trim() || null,
        label: draft.label.trim(),
      });
      setDraft({ ...BLANK_RANGE });
      setEditingRangeId(null);
      await loadRanges();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not save the range.');
    }
  };

  const editRange = (r: LabAnalyteReferenceRange) => {
    setEditingRangeId(r.id);
    setDraft({
      gender: r.gender ?? '',
      minAgeYears: r.minAgeYears?.toString() ?? '',
      maxAgeYears: r.maxAgeYears?.toString() ?? '',
      lowValue: r.lowValue?.toString() ?? '',
      highValue: r.highValue?.toString() ?? '',
      textRange: r.textRange ?? '',
      label: r.label ?? '',
    });
  };

  const removeRange = async (r: LabAnalyteReferenceRange) => {
    setError(null);
    await api.post(`/api/lab/ranges/${r.id}/remove`);
    await loadRanges();
  };

  const cardRef = useModalBehaviour(onClose);

  return (
    <>
      <div className="overlay" role="dialog" aria-modal="true" aria-label="Analyte">
        <div className="overlay-card wide" ref={cardRef}>
          <div className="overlay-head">
            <h2>{existing ? existing.name : 'New analyte'}</h2>
          </div>

          <form className="overlay-body settings-form" onSubmit={save}>
            {error && <p className="auth-error">{error}</p>}

            <div className="settings-row">
              <label>Analyte name</label>
              <input
                value={name}
                onChange={(e) => { setName(e.target.value); if (e.target.value.trim()) setNameMissing(false); }}
                className={nameMissing ? 'field-missing' : undefined}
                placeholder="Haemoglobin"
                autoFocus
              />
            </div>

            <div className="settings-row">
              <label>Category</label>
              <input value={category} onChange={(e) => setCategory(e.target.value)} list="analyte-categories" />
              <datalist id="analyte-categories">
                {categories.map((c) => <option key={c} value={c} />)}
              </datalist>
            </div>

            <div className="settings-row">
              <label>Units</label>
              <input value={units} onChange={(e) => setUnits(e.target.value)} placeholder="g/dL" />
            </div>

            <div className="settings-row">
              <label>Method</label>
              <input value={method} onChange={(e) => setMethod(e.target.value)} placeholder="Diazonium" />
              <p className="hint">
                How this analyte is measured. Printed under its name on report formats that show it,
                and left out entirely when blank. Two labs measuring the same analyte by different
                methods can report different numbers for the same sample, which is why an accredited
                lab states it on the report.
              </p>
            </div>

            <div className="settings-row">
              <label>Decimal places</label>
              <input
                type="number"
                min={0}
                max={4}
                value={decimalPlaces}
                onChange={(e) => setDecimalPlaces(e.target.value)}
              />
              <p className="hint">
                How the value prints — haemoglobin to one place, a cell count to none. Wrong here makes a
                correct result look wrong.
              </p>
            </div>

            <div className="settings-row">
              <label>Sort order</label>
              <input type="number" value={sequenceOrder} onChange={(e) => setSequenceOrder(e.target.value)} />
              <p className="hint">Where it sits within a report.</p>
            </div>

            <label className="checkbox-label">
              <input type="checkbox" checked={active} onChange={() => setActive(!active)} />
              <span>Active</span>
            </label>

            <div className="overlay-actions">
              <button type="submit" disabled={busy}>Save</button>
              {existing && (
                <button type="button" className="ghost" disabled={busy} onClick={() => setConfirmDelete(true)}>
                  Delete
                </button>
              )}
              <ClearAndCancel onClear={clear} onCancel={onClose} busy={busy} />
            </div>
          </form>

          {/* Outside the form on purpose — these save on their own, and a
              nested form would submit the analyte instead. */}
          <div className="overlay-body settings-form">
            <h3 className="sub-heading">Reference ranges</h3>

            {!existing ? (
              <p className="hint">
                Save this analyte first — a range has to belong to something before it can be recorded
                against it.
              </p>
            ) : (
              <>
                <p className="hint">
                  Which range applies is matched by the patient's sex and age when a result is entered.
                  Leave a bound empty for “no limit”.
                </p>

                <table>
                  <thead><tr><th>Label</th><th>Applies to</th><th>Range</th><th></th></tr></thead>
                  <tbody>
                    {ranges.map((r) => (
                      <tr key={r.id}>
                        <td>{r.label || '—'}</td>
                        <td>{describeApplies(r)}</td>
                        <td>{describeRange(r)}</td>
                        <td className="row-actions">
                          <button type="button" className="ghost" onClick={() => editRange(r)}>Edit</button>
                          <button type="button" className="ghost" onClick={() => setRemovingRange(r)}>Delete</button>
                        </td>
                      </tr>
                    ))}
                    {ranges.length === 0 && (
                      <tr><td colSpan={4}>No ranges — results will print without a normal range.</td></tr>
                    )}
                  </tbody>
                </table>

                <h4 className="sub-heading">{editingRangeId ? 'Edit range' : 'Add a range'}</h4>

                <div className="settings-row">
                  <label>Label</label>
                  <input
                    value={draft.label}
                    onChange={(e) => setDraft({ ...draft, label: e.target.value })}
                    placeholder="Adult male"
                  />
                  <p className="hint">What prints on the report beside the range.</p>
                </div>

                <div className="settings-row">
                  <label>Applies to</label>
                  <div className="inline-form">
                    <select
                      value={draft.gender}
                      onChange={(e) => setDraft({ ...draft, gender: e.target.value as Gender | '' })}
                    >
                      <option value="">Any sex</option>
                      <option value="Male">Male</option>
                      <option value="Female">Female</option>
                      <option value="Other">Other</option>
                    </select>
                    <input
                      type="number" step="0.1" placeholder="from age"
                      value={draft.minAgeYears}
                      onChange={(e) => setDraft({ ...draft, minAgeYears: e.target.value })}
                    />
                    <input
                      type="number" step="0.1" placeholder="to age"
                      value={draft.maxAgeYears}
                      onChange={(e) => setDraft({ ...draft, maxAgeYears: e.target.value })}
                    />
                    <span className="hint">years</span>
                  </div>
                </div>

                <div className="settings-row">
                  <label>Normal range</label>
                  <div className="inline-form">
                    <input
                      type="number" step="0.01" placeholder="low"
                      value={draft.lowValue}
                      onChange={(e) => setDraft({ ...draft, lowValue: e.target.value })}
                    />
                    <input
                      type="number" step="0.01" placeholder="high"
                      value={draft.highValue}
                      onChange={(e) => setDraft({ ...draft, highValue: e.target.value })}
                    />
                  </div>
                </div>

                <div className="settings-row">
                  <label>Or a worded range</label>
                  <input
                    value={draft.textRange}
                    onChange={(e) => setDraft({ ...draft, textRange: e.target.value })}
                    placeholder="Non-reactive"
                  />
                  <p className="hint">
                    For an analyte whose result is not a number. Set, this replaces the numbers above on the
                    printed report.
                  </p>
                </div>

                <div className="overlay-actions">
                  <button type="button" onClick={() => void saveRange()}>
                    {editingRangeId ? 'Save range' : 'Add range'}
                  </button>
                  {editingRangeId && (
                    <button
                      type="button"
                      className="ghost"
                      onClick={() => { setEditingRangeId(null); setDraft({ ...BLANK_RANGE }); }}
                    >
                      Cancel edit
                    </button>
                  )}
                </div>
              </>
            )}
          </div>

          {/* Phrases, for an analyte reported in words rather than numbers. Like
              the ranges above, they save on their own, so they sit outside the
              form. */}
          <div className="overlay-body settings-form">
            <h3 className="sub-heading">Standard phrases</h3>

            {!existing ? (
              <p className="hint">Save this analyte first.</p>
            ) : (
              <>
                <p className="hint">
                  The set sentences this result is reported in — a peripheral smear's
                  "NORMOCYTIC NORMOCHROMIC RBCS.", a platelet count's "ADEQUATE." The counter picks
                  one instead of typing it, so the same finding reaches two reports in the same
                  words. Nothing is forced: the result box stays free text, and a picked phrase can
                  still be edited.
                </p>

                <table>
                  <thead><tr><th>Phrase</th><th>Suggested when</th><th></th></tr></thead>
                  <tbody>
                    {phrases.map((p) => (
                      <tr key={p.id}>
                        <td>{p.text}{!p.active && ' (inactive)'}</td>
                        <td>{describeGuide(p)}</td>
                        <td className="row-actions">
                          <button type="button" className="ghost" onClick={() => editPhrase(p)}>Edit</button>
                          {confirmRemovePhrase === p.id ? (
                            <>
                              <button type="button" className="ghost" onClick={() => void removePhrase(p)}>
                                Really delete
                              </button>
                              <button
                                type="button"
                                className="ghost"
                                onClick={() => setConfirmRemovePhrase(null)}
                              >
                                Keep
                              </button>
                            </>
                          ) : (
                            <button
                              type="button"
                              className="ghost"
                              onClick={() => setConfirmRemovePhrase(p.id)}
                            >
                              Delete
                            </button>
                          )}
                        </td>
                      </tr>
                    ))}
                    {phrases.length === 0 && (
                      <tr><td colSpan={3}>No phrases — this result is typed out each time.</td></tr>
                    )}
                  </tbody>
                </table>

                <h4 className="sub-heading">{editingPhraseId ? 'Edit phrase' : 'Add a phrase'}</h4>

                <div className="settings-row">
                  <label>Phrase</label>
                  <input
                    value={phraseDraft.text}
                    onChange={(e) => setPhraseDraft({ ...phraseDraft, text: e.target.value })}
                    placeholder="NORMOCYTIC NORMOCHROMIC RBCS."
                  />
                  <p className="hint">Exactly as it should read on the report.</p>
                </div>

                <div className="settings-row">
                  <label>Suggested when</label>
                  <div className="inline-form">
                    <select
                      value={phraseDraft.guideAnalyteId}
                      onChange={(e) => setPhraseDraft({ ...phraseDraft, guideAnalyteId: e.target.value })}
                    >
                      <option value="">Always offered</option>
                      {numericAnalytes.map((a) => (
                        <option key={a.id} value={a.id}>{a.name}</option>
                      ))}
                    </select>
                    <input
                      type="number" step="0.01" placeholder="from"
                      value={phraseDraft.guideLow}
                      onChange={(e) => setPhraseDraft({ ...phraseDraft, guideLow: e.target.value })}
                    />
                    <input
                      type="number" step="0.01" placeholder="to"
                      value={phraseDraft.guideHigh}
                      onChange={(e) => setPhraseDraft({ ...phraseDraft, guideHigh: e.target.value })}
                    />
                  </div>
                  <p className="hint">
                    Pick another analyte and a band of it, and this phrase is marked as the likely one
                    once that analyte has been entered on the same order — which is how a laboratory's
                    own sheet pairs each red-cell phrase with the haemoglobin it goes with. It stays a
                    suggestion; the slide decides. Leave it on "Always offered" for a phrase nothing
                    predicts.
                  </p>
                </div>

                <div className="settings-row">
                  <label>Sort order</label>
                  <input
                    type="number"
                    value={phraseDraft.sequenceOrder}
                    onChange={(e) => setPhraseDraft({ ...phraseDraft, sequenceOrder: e.target.value })}
                  />
                  <p className="hint">Where it sits in the list the counter picks from.</p>
                </div>

                <label className="checkbox-label">
                  <input
                    type="checkbox"
                    checked={phraseDraft.active}
                    onChange={() => setPhraseDraft({ ...phraseDraft, active: !phraseDraft.active })}
                  />
                  <span>Active</span>
                </label>

                <div className="overlay-actions">
                  <button type="button" onClick={() => void savePhrase()}>
                    {editingPhraseId ? 'Save phrase' : 'Add phrase'}
                  </button>
                  {editingPhraseId && (
                    <button
                      type="button"
                      className="ghost"
                      onClick={() => { setEditingPhraseId(null); setPhraseDraft({ ...BLANK_PHRASE }); }}
                    >
                      Cancel edit
                    </button>
                  )}
                </div>
              </>
            )}
          </div>
        </div>
      </div>

      {confirmDelete && existing && (
        <ConfirmDialog
          title="Delete analyte"
          question={`Delete ${existing.name}?`}
          confirmLabel="Delete it"
          onConfirm={remove}
          onClose={() => setConfirmDelete(false)}
        >
          <p className="hint">
            Its reference ranges and standard phrases go with it. An analyte already used in a report
            definition, or with results on file, cannot be deleted at all — untick Active instead, and
            it stops being offered without touching what has been reported.
          </p>
        </ConfirmDialog>
      )}

      {removingRange && (
        <ConfirmDialog
          title="Delete range"
          question={`Delete the range “${removingRange.label || describeApplies(removingRange)}”?`}
          confirmLabel="Delete it"
          onConfirm={() => removeRange(removingRange)}
          onClose={() => setRemovingRange(null)}
        >
          <p className="hint">
            Results already reported keep the range printed on them. This only changes what new
            results are checked against.
          </p>
        </ConfirmDialog>
      )}
    </>
  );
}
