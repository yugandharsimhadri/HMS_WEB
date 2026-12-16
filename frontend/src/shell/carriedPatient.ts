import { useEffect, useLayoutEffect, useRef } from 'react';
import { useSearchParams } from 'react-router-dom';
import { api } from '../api/client';
import type { Patient } from '../api/types';

/**
 * The patient chosen on one department's screen, still chosen on the next: the same person
 * goes from the doctor to the lab, and was searched for again at each.
 *
 * The address carries it, as `?patient=<id>` - an id and nothing else, never a name or a
 * phone number. Each of these screens shows who is chosen with "Change patient" beside it,
 * which lets go of them everywhere. The OPD queue and the pharmacy counter are not here:
 * theirs is the next person in the line, not the last one looked at.
 */
const CARRIES = ['/patients', '/diagnostics', '/pediatrics', '/gynecology', '/dentist', '/lab'];

/** Where a menu entry goes, with the patient on screen if that screen can open them. */
export function withCarriedPatient(to: string, params: URLSearchParams): string {
  const id = params.get('patient');
  return id && CARRIES.includes(to) ? `${to}?patient=${encodeURIComponent(id)}` : to;
}

/**
 * Keeps a screen's chosen patient and the address in step: opens the patient it arrives with,
 * and follows whoever is chosen, or let go, after that.
 */
export function useCarriedPatient(currentId: string | null, open: (patient: Patient) => void): void {
  const [params, setParams] = useSearchParams();
  const wanted = params.get('patient');

  // Read when an answer arrives, not when it was asked for.
  const latest = useRef({ currentId, open, setParams });
  useLayoutEffect(() => { latest.current = { currentId, open, setParams }; });

  useEffect(() => {
    const before = latest.current.currentId;
    if (!wanted || wanted === before) return;
    const controller = new AbortController();
    api.get<Patient>(`/api/patients/${encodeURIComponent(wanted)}`, controller.signal)
      .then((patient) => {
        // Somebody else chosen by hand while this was on its way: they stay.
        if (!controller.signal.aborted && latest.current.currentId === before) latest.current.open(patient);
      })
      .catch(() => {
        // Deleted since, or an old address: the screen simply opens with nobody chosen.
        if (!controller.signal.aborted) latest.current.setParams(withPatient(before), { replace: true });
      });
    return () => controller.abort();
  }, [wanted]);

  const followed = useRef(currentId);
  useEffect(() => {
    if (followed.current === currentId) return;
    followed.current = currentId;
    latest.current.setParams(withPatient(currentId), { replace: true });
  }, [currentId]);
}

const withPatient = (id: string | null) => (params: URLSearchParams) => {
  const next = new URLSearchParams(params);
  if (id) next.set('patient', id);
  else next.delete('patient');
  return next;
};
