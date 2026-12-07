/** Days back into something readable, for the hint under the box.
 *
 * Its own module because MastersPage prints it in the vaccine table, and a
 * module that exports a component alongside anything else cannot be
 * hot-replaced. */
export function describeAgeDays(days: number): string {
  if (days <= 0) return 'at birth';
  if (days < 70) return `${Math.round(days / 7)} weeks`;
  if (days < 730) return `${Math.round(days / 30.44)} months`;
  return `${(days / 365).toFixed(days % 365 === 0 ? 0 : 1)} years`;
}
