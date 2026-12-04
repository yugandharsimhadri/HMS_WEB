import { useMemo, useState } from 'react';
import type { DoctorSpeciality } from '../api/types';

/**
 * Choosing a doctor's specialities: what is chosen sits at the top as tags,
 * and every speciality is a chip below - blue with a tick when chosen, a
 * click to add or take off. A search box narrows the chips. One is always
 * left: the last chosen one cannot be taken off, since a doctor has at least one.
 *
 * A switched-off speciality is shown only if the doctor already has it.
 */
export function SpecialityPicker({ specialities, selected, onChange }: {
  specialities: DoctorSpeciality[];
  selected: string[];
  onChange: (ids: string[]) => void;
}) {
  const [search, setSearch] = useState('');

  const offered = useMemo(
    () => specialities.filter((s) => s.active || selected.includes(s.id)),
    [specialities, selected],
  );
  const term = search.trim().toLowerCase();
  const shown = term ? offered.filter((s) => s.name.toLowerCase().includes(term)) : offered;
  // In the list's order, whatever order they were clicked in - the order they print in.
  const chosen = offered.filter((s) => selected.includes(s.id));

  const toggle = (id: string) => {
    if (selected.includes(id)) {
      if (selected.length > 1) onChange(selected.filter((x) => x !== id));
    } else {
      onChange([...selected, id]);
    }
  };

  if (specialities.length === 0) return <p className="hint">Loading specialities…</p>;

  return (
    <div className="spec-picker">
      <div className="spec-selected" aria-live="polite">
        {chosen.length === 0 && <span className="hint">None chosen yet - pick at least one below.</span>}
        {chosen.map((s) => (
          <span key={s.id} className="spec-tag">
            {s.name}{s.active ? '' : ' (switched off)'}
            <button
              type="button"
              className="spec-tag-remove"
              onClick={() => toggle(s.id)}
              disabled={selected.length <= 1}
              aria-label={`Remove ${s.name}`}
              title={selected.length <= 1 ? 'A doctor needs at least one speciality' : `Remove ${s.name}`}
            >
              ×
            </button>
          </span>
        ))}
      </div>

      {offered.length > 8 && (
        <input
          type="search"
          className="spec-search"
          placeholder="Search specialities"
          value={search}
          onChange={(e) => setSearch(e.target.value)}
          aria-label="Search specialities"
        />
      )}

      <div className="spec-chips" role="group" aria-label="Specialities">
        {shown.map((s) => {
          const on = selected.includes(s.id);
          return (
            <button
              key={s.id}
              type="button"
              className={on ? 'spec-chip on' : 'spec-chip'}
              aria-pressed={on}
              onClick={() => toggle(s.id)}
              title={on && selected.length <= 1 ? 'A doctor needs at least one speciality' : undefined}
            >
              <span className="spec-chip-mark" aria-hidden="true">{on ? '✓' : '+'}</span>
              {s.name}
            </button>
          );
        })}
        {shown.length === 0 && <span className="hint">No speciality matches “{search.trim()}”.</span>}
      </div>
      <p className="hint">{chosen.length} chosen · add a missing one under Settings → Doctors → Specialities.</p>
    </div>
  );
}
