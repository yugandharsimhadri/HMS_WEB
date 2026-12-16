import { useEffect, useLayoutEffect, useRef, useState } from 'react';
import type { PatientLookup } from '../api/types';
import { findPatients } from './findPatients';

/**
 * Find a patient by name, phone or number.
 *
 * This was written five times — Appointments, Dentist, Diagnostics, Pathology
 * Lab and Pediatrics each carried its own copy of the same debounce, the same
 * fetch and the same "if exactly one matched, take it" rule. The copies had
 * already drifted: Diagnostics cleared the page error on selecting a patient
 * and the others did not, which is the kind of difference nobody chooses, they
 * just end up with.
 *
 * `PatientPicker` had already been extracted for the markup. This is the other
 * half of the same job.
 *
 * Two things the copies did not do:
 *
 *   - **Cancel.** Nothing aborted the previous request, so typing "Ra" then
 *     "Ram" quickly could paint the results for "Ra" over the results for
 *     "Ram" if the first reply arrived second. Rare on a LAN; much less rare
 *     over a tunnel to a clinic's own server.
 *   - **Stop after unmount.** Navigating away mid-search set state on a gone
 *     component.
 */
interface Options {
  /** How many to ask for. The picker shows a short list. */
  take?: number;
  /** Milliseconds of quiet before asking. */
  delay?: number;
  /**
   * Called when exactly one patient matched.
   *
   * One match is the overwhelmingly common case at a front desk — somebody
   * types a phone number — and making them click the only row is a keystroke
   * that carries no information. Each screen does something slightly different
   * with the patient it gets, which is why this is a callback rather than
   * behaviour baked in here.
   */
  onSingleMatch?: (patient: PatientLookup) => void;
  /** Set false to stop searching — once a patient is chosen, say. */
  enabled?: boolean;
}

interface Result {
  search: string;
  setSearch: (value: string) => void;
  matches: PatientLookup[];
  /** Clears both the box and the list, for "start again" on a screen. */
  reset: () => void;
}

/** One empty array, so a caller may depend on `matches` without it
 *  changing identity on every render. */
const NO_MATCHES: PatientLookup[] = [];

/**
 * Whether one match is certainly the patient meant: the whole phone number, or the patient
 * number, was typed. A name never is - with a short register "R" is already one match, and
 * taking it then chose the patient (and cleared the box) after the first letter typed.
 */
function isWholeKey(term: string, patient: PatientLookup): boolean {
  const digits = term.replace(/\D/g, '');
  if (digits.length >= 10 && digits === term.replace(/[\s+-]/g, '')) {
    return (patient.phone ?? '').replace(/\D/g, '').endsWith(digits.slice(-10));
  }
  return term.toLowerCase() === (patient.patientNo ?? '').toLowerCase();
}

export function usePatientSearch({
  take = 20,
  delay = 250,
  onSingleMatch,
  enabled = true,
}: Options = {}): Result {
  const [search, setSearch] = useState('');
  const [found, setFound] = useState<PatientLookup[]>([]);

  const term = search.trim();
  /** An empty box has no matches by definition, so that is read off the box
   *  rather than written back into state by the effect below. */
  const matches = term ? found : NO_MATCHES;

  // In a ref so a caller passing an inline arrow — all of them do — does not
  // restart the debounce on every render.
  const onSingleMatchRef = useRef(onSingleMatch);
  useLayoutEffect(() => { onSingleMatchRef.current = onSingleMatch; });

  useEffect(() => {
    if (!enabled || !term) return;

    const controller = new AbortController();
    const handle = setTimeout(() => {
      void (async () => {
        try {
          const found = await findPatients(term, take, controller.signal);
          setFound(found);
          // Only where the screen takes it: clearing the box for a screen that does not
          // would leave an empty box and nobody chosen.
          const choose = onSingleMatchRef.current;
          if (choose && found.length === 1 && isWholeKey(term, found[0])) {
            choose(found[0]);
            // Clearing the box is what all five screens did for themselves,
            // so it belongs here. An empty box reads as no matches, which is
            // why the list is not cleared separately.
            setSearch('');
          }
        } catch {
          // Covers the abort as well as a real failure. An abort is this hook
          // deciding the answer is no longer wanted, which is not something to
          // report; a genuine failure leaves the list empty, and the screen
          // says "no matches" rather than inventing an error for a search box.
          if (!controller.signal.aborted) setFound([]);
        }
      })();
    }, delay);

    return () => {
      clearTimeout(handle);
      controller.abort();
    };
  }, [term, take, delay, enabled]);

  return {
    search,
    setSearch,
    matches,
    reset: () => {
      setSearch('');
      setFound([]);
    },
  };
}
