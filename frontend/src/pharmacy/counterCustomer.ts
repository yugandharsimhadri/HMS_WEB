import type { AdmissionRow, CounterVisit, PatientLookup } from '../api/types';

/**
 * Who the bill is for, as the counter's patient box chose it.
 *
 *   - `visit`    one of today's OPD visits: patient, doctor and prescription come with it.
 *   - `patient`  anyone on the register, found by name, phone or number; linked to their
 *                visit today when they have one.
 *   - `admitted` an admitted patient, when medicines may go on the IP bill.
 *   - `walkIn`   a name and nothing else - no patient record.
 */
export type CounterCustomer =
  | { kind: 'visit'; visit: CounterVisit }
  | { kind: 'patient'; patient: PatientLookup; visit: CounterVisit | null }
  | { kind: 'admitted'; admission: AdmissionRow }
  | { kind: 'walkIn'; name: string };

/** Waiting for medicines: the doctor wrote some and nothing has been billed against the visit. */
export const awaitingPharmacy = (v: CounterVisit) => v.prescriptionItems > 0 && !v.billedNo;
