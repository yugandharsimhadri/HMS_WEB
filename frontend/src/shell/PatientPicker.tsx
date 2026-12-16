import { useMemo, useRef, useState, type ReactNode } from 'react';
import type { PatientLookup } from '../api/types';
import { useHotkey } from './hotkeys';

/**
 * The patient picker, once.
 *
 * Appointments, Diagnostics, Pediatrics, Dentist and Pathology Lab each had
 * their own copy of this markup, identical apart from the line of text on
 * each row. Keeping five copies meant giving the keyboard to five files and
 * getting it subtly different in at least one of them.
 *
 * F3 puts the cursor here, the arrows walk the results and Enter chooses.
 * Those three are live only while this box has focus, so a page can hold
 * other fields — a quantity, a tooth number — without losing their own keys.
 */

const defaultLabel = (p: PatientLookup): ReactNode => (
  <>
    {p.name} · {p.patientNo} · {`${p.ageText} `}
    {p.gender.charAt(0)}
    {p.phone && ` · ${p.phone}`}
  </>
);

export function PatientPicker({
  search,
  onSearchChange,
  matches,
  onPick,
  onNewPatient,
  group,
  label = defaultLabel,
  placeholder = 'Name or phone number',
  newPatientLabel = '+ New patient',
  enterTakesFirst = false,
}: {
  search: string;
  onSearchChange: (value: string) => void;
  matches: PatientLookup[];
  onPick: (patient: PatientLookup) => void;
  onNewPatient?: () => void;
  /** The shortcut sheet's heading for this screen. */
  group: string;
  label?: (patient: PatientLookup) => ReactNode;
  placeholder?: string;
  newPatientLabel?: string;
  /** Enter with nothing highlighted chooses the first match. For a picker that is not
   *  inside a form, where Enter has nothing else to do. */
  enterTakesFirst?: boolean;
}) {
  const inputRef = useRef<HTMLInputElement>(null);
  // Kept with the search it was made on. A new search starts on nothing, so
  // a stray Enter chooses nobody - and because that is worked out while
  // rendering rather than reset by an effect afterwards, there is no render
  // in between where Enter would still pick the old search's row.
  const [picked, setPicked] = useState({ search, at: -1 });
  const highlight = picked.search === search ? picked.at : -1;
  const setHighlight = (at: number) => setPicked({ search, at });

  const hasFocus = () => document.activeElement === inputRef.current;
  const walking = useMemo(
    () => () => hasFocus() && matches.length > 0,
    [matches.length],
  );

  useHotkey('f3', 'Find a patient', group, () => {
    inputRef.current?.focus();
    inputRef.current?.select();
  }, { whileTyping: true });

  useHotkey('arrowdown', 'Next match', group, () => {
    setHighlight((highlight + 1) % matches.length);
  }, { whileTyping: true, when: walking });

  useHotkey('arrowup', 'Previous match', group, () => {
    setHighlight(highlight <= 0 ? matches.length - 1 : highlight - 1);
  }, { whileTyping: true, when: walking });

  // Only claims Enter once a row is actually highlighted; otherwise the key
  // belongs to whatever form the picker is sitting in.
  useHotkey('enter', 'Choose the highlighted patient', group, () => {
    const patient = matches[highlight >= 0 ? highlight : 0];
    if (patient) onPick(patient);
  }, { whileTyping: true, when: () => walking() && (highlight >= 0 || enterTakesFirst) });

  return (
    <div className="patient-picker">
      <div className="inline-form">
        <input
          ref={inputRef}
          placeholder={placeholder}
          value={search}
          onChange={(e) => onSearchChange(e.target.value)}
        />
        {onNewPatient && (
          <button type="button" onClick={onNewPatient}>{newPatientLabel}</button>
        )}
      </div>

      {matches.length > 0 && (
        <ul className="pick-list" role="listbox">
          {matches.map((p, i) => (
            <li key={p.id}>
              <button
                type="button"
                role="option"
                aria-selected={i === highlight}
                className={i === highlight || (enterTakesFirst && highlight < 0 && i === 0) ? 'active-match' : undefined}
                onMouseEnter={() => setHighlight(i)}
                onClick={() => onPick(p)}
              >
                {label(p)}
              </button>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
