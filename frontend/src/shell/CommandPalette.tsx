import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { useNavigate, useSearchParams } from 'react-router-dom';
import type { PatientLookup } from '../api/types';
import { withCarriedPatient } from './carriedPatient';
import { findPatients } from './findPatients';
import { describeCombo } from './hotkeys';

/**
 * Ctrl K.
 *
 * The point of this screen is that the front desk never has to navigate to
 * find something. A receptionist with a patient in front of her types the
 * name and presses Enter — she does not first go to Patients, then search,
 * then click. Modules, actions and the patient register are all one list.
 *
 * Patients are fetched live because a clinic has thousands of them and there
 * is nothing to pre-load; modules and actions are matched locally.
 */

export interface Destination {
  label: string;
  to: string;
  group: string;
  /** Extra words that should match this row without being displayed. */
  keywords?: string;
}

export interface PaletteAction {
  label: string;
  group: string;
  run: () => void;
  combo?: string;
}

interface Row {
  key: string;
  label: string;
  sub?: string;
  group: string;
  combo?: string;
  run: () => void;
}

const MIN_PATIENT_QUERY = 2;

/** One empty array, not a new one per render: `rows` below memoizes on it. */
const NO_PATIENTS: PatientLookup[] = [];

/**
 * Mounted only while open - AppShell renders it conditionally - so the query,
 * the highlight and the last search's results start clean every time. A stale
 * query from twenty minutes ago is never what the next person wants.
 */
export function CommandPalette({
  onClose,
  destinations,
  actions,
}: {
  onClose: () => void;
  destinations: Destination[];
  actions: PaletteAction[];
}) {
  const navigate = useNavigate();
  const [params] = useSearchParams();
  const [query, setQuery] = useState('');
  const [chosenIndex, setChosenIndex] = useState(0);
  const [found, setFound] = useState<PatientLookup[]>([]);
  const inputRef = useRef<HTMLInputElement>(null);
  const listRef = useRef<HTMLDivElement>(null);

  const term = query.trim();
  /** Only once there is enough to search on, so a single keystroke neither
   *  asks the server for a fifth of the register nor lists the last answer. */
  const patients = term.length >= MIN_PATIENT_QUERY ? found : NO_PATIENTS;

  // Focus after paint, or the browser hands it back to whatever had it.
  useEffect(() => {
    requestAnimationFrame(() => inputRef.current?.focus());
  }, []);

  // Live patient search, debounced.
  useEffect(() => {
    if (term.length < MIN_PATIENT_QUERY) return;

    const controller = new AbortController();
    const timer = window.setTimeout(() => {
      void findPatients(term, 6, controller.signal)
        .then((rows) => {
          if (!controller.signal.aborted) setFound(rows);
        })
        .catch(() => {
          // A failed lookup must not empty the modules underneath it.
          if (!controller.signal.aborted) setFound([]);
        });
    }, 180);

    return () => {
      controller.abort();
      window.clearTimeout(timer);
    };
  }, [term]);

  const rows = useMemo<Row[]>(() => {
    const q = query.trim().toLowerCase();
    const match = (text: string) => text.toLowerCase().includes(q);

    const out: Row[] = [];

    for (const d of destinations) {
      if (q && !match(d.label) && !match(d.keywords ?? '')) continue;
      out.push({
        key: `nav:${d.to}`,
        label: d.label,
        group: d.group,
        run: () => navigate(withCarriedPatient(d.to, params)),
      });
    }

    for (const a of actions) {
      if (q && !match(a.label)) continue;
      out.push({
        key: `act:${a.label}`,
        label: a.label,
        group: a.group,
        combo: a.combo,
        run: a.run,
      });
    }

    for (const p of patients) {
      out.push({
        key: `pat:${p.id}`,
        label: p.name,
        sub: `${p.patientNo} · ${p.ageText} ${p.gender.charAt(0)}${p.phone ? ` · ${p.phone}` : ''}`,
        group: 'Patients',
        run: () => navigate(`/patients?patient=${p.id}`),
      });
    }

    return out;
  }, [query, destinations, actions, patients, navigate, params]);

  // Clamp rather than reset: results change on every keystroke, and sending
  // the highlight back to the top each time makes Enter unpredictable.
  // Clamped while rendering rather than in an effect afterwards, so Enter can
  // never act on a row that has already gone.
  const index = rows.length === 0 ? 0 : Math.min(chosenIndex, rows.length - 1);

  const choose = useCallback(
    (row: Row | undefined) => {
      if (!row) return;
      onClose();
      row.run();
    },
    [onClose],
  );

  const onKeyDown = (e: React.KeyboardEvent) => {
    if (e.key === 'ArrowDown') {
      e.preventDefault();
      setChosenIndex(rows.length ? (index + 1) % rows.length : 0);
    } else if (e.key === 'ArrowUp') {
      e.preventDefault();
      setChosenIndex(rows.length ? (index - 1 + rows.length) % rows.length : 0);
    } else if (e.key === 'Enter') {
      e.preventDefault();
      choose(rows[index]);
    } else if (e.key === 'Escape') {
      e.preventDefault();
      onClose();
    }
  };

  // Keep the highlighted row in view when arrowing past the fold.
  useEffect(() => {
    const el = listRef.current?.querySelector<HTMLElement>('[aria-selected="true"]');
    el?.scrollIntoView({ block: 'nearest' });
  }, [index]);

  let lastGroup = '';

  return (
    <div className="cmdk-backdrop" onMouseDown={onClose} role="presentation">
      <div
        className="cmdk"
        role="dialog"
        aria-modal="true"
        aria-label="Command palette"
        onMouseDown={(e) => e.stopPropagation()}
      >
        <input
          ref={inputRef}
          className="cmdk-input"
          placeholder="Search patients, or jump to a screen…"
          value={query}
          onChange={(e) => setQuery(e.target.value)}
          onKeyDown={onKeyDown}
          aria-label="Search"
        />

        <div className="cmdk-list" ref={listRef} role="listbox">
          {rows.length === 0 && (
            <p className="cmdk-empty">
              {query.trim().length >= MIN_PATIENT_QUERY
                ? `Nothing matches "${query.trim()}".`
                : 'Type to search.'}
            </p>
          )}

          {rows.map((row, i) => {
            const header = row.group !== lastGroup ? row.group : null;
            lastGroup = row.group;
            return (
              <div key={row.key}>
                {header && <div className="cmdk-group">{header}</div>}
                <div
                  className="cmdk-item"
                  role="option"
                  aria-selected={i === index}
                  onMouseEnter={() => setChosenIndex(i)}
                  onClick={() => choose(row)}
                >
                  <span>{row.label}</span>
                  {row.sub && <span className="cmdk-sub">{row.sub}</span>}
                  {row.combo && <span className="kbd">{describeCombo(row.combo)}</span>}
                </div>
              </div>
            );
          })}
        </div>

        <div className="cmdk-foot">
          <span><span className="kbd">Up</span><span className="kbd">Down</span> move</span>
          <span><span className="kbd">Enter</span> open</span>
          <span><span className="kbd">Esc</span> close</span>
        </div>
      </div>
    </div>
  );
}
