import { api } from '../api/client';
import type { PatientLookup } from '../api/types';

/** The register, searched by name, phone or patient number: the one question behind every
 *  patient box. Answers with what a row shows; the rest is asked for once somebody is chosen. */
export const findPatients = (term: string, take: number, signal?: AbortSignal) =>
  api.get<PatientLookup[]>(`/api/patients/lookup?term=${encodeURIComponent(term)}&take=${take}`, signal);
