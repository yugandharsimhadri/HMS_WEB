import { useState } from 'react';
import { api } from '../api/client';
import type { DentalReplacementMaster } from '../api/types';
import { MasterEditorDialog } from '../shell/MasterEditorDialog';
import { useMasterEditor } from '../shell/useMasterEditor';

interface Props {
  existing: DentalReplacementMaster | null;
  onClose: () => void;
  onSaved: (message: string) => void;
}

/** A crown, a bridge, an implant — priced per unit, because one case may
 * need several of the same thing. */
export function DentalReplacementEditorDialog({ existing, onClose, onSaved }: Props) {
  const [name, setName] = useState(existing?.name ?? '');
  const [category, setCategory] = useState(existing?.category ?? '');
  const [unitCost, setUnitCost] = useState(existing ? String(existing.unitCost) : '');
  const [active, setActive] = useState(existing?.active ?? true);

  const [nameMissing, setNameMissing] = useState(false);
  const { error, setError, busy, run } = useMasterEditor();

  /**
   * Back to how this opened — empty for a new record, the saved values for
   * one being edited. Nothing is written, so Clear can lose only what has
   * been typed since.
   */
  const clear = () => {
    setName(existing?.name ?? '');
    setCategory(existing?.category ?? '');
    setUnitCost(existing ? String(existing.unitCost) : '');
    setActive(existing?.active ?? true);
    setNameMissing(false);
    setError(null);
  };

  const save = () => {
    if (!name.trim()) {
      setNameMissing(true);
      setError('Replacement name is required.');
      return;
    }

    setNameMissing(false);
    void run(async () => {
      const saved = await api.post<DentalReplacementMaster>('/api/dentist/replacements', {
        id: existing?.id ?? null,
        name: name.trim(),
        category: category.trim(),
        unitCost: Number(unitCost) || 0,
        active,
      });
      onSaved(`${saved.name} saved.`);
    }, 'Could not save the replacement.');
  };

  const remove = existing && {
    question: `Delete ${existing.name}?`,
    run: async () => {
      await api.post(`/api/dentist/replacements/${existing.id}/remove`);
      onSaved(`${existing.name} deleted.`);
    },
  };

  return (
    <MasterEditorDialog
      label="Replacement"
      title={existing ? existing.name : 'New replacement'}
      error={error}
      busy={busy}
      onSave={save}
      remove={remove}
      onClear={clear}
      onClose={onClose}
    >
      <div className="settings-row">
        <label>Name</label>
        <input
          value={name}
          onChange={(e) => { setName(e.target.value); if (e.target.value.trim()) setNameMissing(false); }}
          className={nameMissing ? 'field-missing' : undefined}
          autoFocus
        />
      </div>

      <div className="settings-row">
        <label>Category</label>
        <input value={category} onChange={(e) => setCategory(e.target.value)} placeholder="Crown, Bridge, Implant" />
        <p className="hint">Left blank, this becomes “Others”.</p>
      </div>

      <div className="settings-row">
        <label>Cost per unit</label>
        <input type="number" min={0} step="0.01" value={unitCost} onChange={(e) => setUnitCost(e.target.value)} />
        <p className="hint">A case adds these by quantity, so this is one unit, not the job.</p>
      </div>

      <label className="checkbox-label">
        <input type="checkbox" checked={active} onChange={() => setActive(!active)} />
        <span>Active — an inactive item stays on open cases but leaves the picker</span>
      </label>
    </MasterEditorDialog>
  );
}
