import type { Visit, VisitStatus } from '../api/types';

/*
 * The few queue rules the phone screens need, as the desktop queue has them
 * (pages/OpdQueuePage.tsx). Copied rather than moved, so the desktop file is not touched;
 * the server refuses anything these get wrong either way.
 */

/** Today as a naive clinic-local date - never toISOString(), which is UTC. */
export function localDate(d: Date = new Date()): string {
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}

export const timeOf = (iso: string) =>
  new Date(iso).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });

export const STATUS_TEXT: Record<VisitStatus, string> = {
  Booked: 'Booked',
  Waiting: 'Waiting',
  InConsultation: 'In consultation',
  Completed: 'Completed',
  Cancelled: 'Cancelled',
};

/** The desktop's status-chip colour classes (index.css). */
export const STATUS_CLASS: Record<VisitStatus, string> = {
  Booked: 's-booked',
  Waiting: 's-waiting',
  InConsultation: 's-consult',
  Completed: 's-done',
  Cancelled: 's-cancelled',
};

/** Still to be seen. Mirrors Visit.IsWaiting. */
export const isWaiting = (v: Visit) =>
  v.status === 'Booked' || v.status === 'Waiting' || v.status === 'InConsultation';

/** Cancellable while Booked or Waiting and nothing taken. Mirrors Visit.CanCancel. */
export const canCancel = (v: Visit) => !v.feePaid && (v.status === 'Booked' || v.status === 'Waiting');

/** What the fee badge says: as on the desktop tile. */
export function feeText(v: Visit): string {
  if (v.isReview || v.isPackageConsultation) return v.feeBadge;
  if (v.feePaid) return `₹${v.feeNet.toFixed(2)} paid`;
  return `₹${v.fee.toFixed(2)}`;
}

/** Why the fee cannot be taken, or null when it can. */
export function noFeeReason(v: Visit): string | null {
  if (v.isReview) return `Token ${v.tokenCode} is a review inside the doctor's OPD validity window — no fee is due.`;
  if (v.isPackageConsultation) return `Token ${v.tokenCode} is a health package's consultation, paid for on the package bill — no fee is due.`;
  if (v.feePaid) return `Token ${v.tokenCode} has already paid.`;
  return null;
}
