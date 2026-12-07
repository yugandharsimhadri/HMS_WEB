/**
 * Age from a date of birth, the same way the server works it out.
 *
 * Its own module rather than part of PatientEditorDialog: BookVisitDialog's
 * quick "new patient" sub-form needs the same arithmetic, and a module that
 * exports a component alongside anything else cannot be hot-replaced, so Vite
 * full-reloads the application on every edit to it.
 */

/** Whole years and the months over them, between a date of birth and today —
 * Patient.AgePartsFromDob. */
export function agePartsFromDob(dob: string): { years: number; months: number } {
  const birth = new Date(dob);
  const now = new Date();
  let months = (now.getFullYear() - birth.getFullYear()) * 12 + now.getMonth() - birth.getMonth();
  if (now.getDate() < birth.getDate()) months -= 1;
  months = Math.max(0, months);
  return { years: Math.floor(months / 12), months: months % 12 };
}

/** Months typed into an optional box: blank is 0, anything else is held to 0-11. */
export function parseMonths(value: string): number {
  const n = Math.floor(Number(value) || 0);
  return Math.min(11, Math.max(0, n));
}
