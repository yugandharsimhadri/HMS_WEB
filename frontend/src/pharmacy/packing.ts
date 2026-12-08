import type { DispensingUnit } from '../api/types';

/**
 * Reads a countable pack size out of a vendor's free-text packing, or null
 * when it does not describe a count. Port of PackMath.UnitsFromPacking.
 *
 * "10 TAB" and "30s" are counts. "60ML" and "1GR" are a volume and a weight —
 * a syrup bottle is not sixty sellable units, so those deliberately return
 * null rather than a guess. Guessing here would wreck both stock and price.
 */
export function unitsFromPacking(packing: string | null | undefined): number | null {
  if (!packing?.trim()) return null;

  const text = packing.trim().toUpperCase();

  // A measured pack is one sellable thing however large the number is.
  if (/\d\s*(ML|L|GM|GR|G|MG|KG|MCG)$/.test(text)) return null;

  // "1X10", "2 X 15" — the second number is what is in the pack.
  const multiplied = /^(\d+)\s*X\s*(\d+)/.exec(text);
  if (multiplied) return sane(Number(multiplied[2]));

  // "30S", "10'S", "10 TAB", "15 CAPSULES", "6 PCS"
  const counted = /^(\d+)\s*'?\s*(S|TAB|TABS|TABLET|TABLETS|CAP|CAPS|CAPSULE|CAPSULES|PC|PCS|NO|NOS)\.?$/.exec(text);
  if (counted) return sane(Number(counted[1]));

  return null;
}

function sane(units: number): number | null {
  return units > 1 && units <= 1000 ? units : null;
}

/**
 * Singular or plural name for a dispensing unit — port of
 * DispensingUnits.Name.
 *
 * "Others" is already plural and is not the name of a thing you can hand
 * over, so it reads as a plain unit rather than "3 otherss".
 */
export function unitWordFor(unit: DispensingUnit, count = 2): string {
  if (unit === 'Others') return count === 1 ? 'unit' : 'units';
  const base = unit.toLowerCase();
  return count === 1 ? base : `${base}s`;
}

/** What a whole pack of this unit is called: "strip" for tablets, "box" for sachets. */
export function packNounFor(unit: DispensingUnit, count = 1): string {
  switch (unit) {
    case 'Tablet': case 'Capsule': return count === 1 ? 'strip' : 'strips';
    case 'Sachet': return count === 1 ? 'box' : 'boxes';
    default: return count === 1 ? 'pack' : 'packs';
  }
}

/**
 * A price the counter can read without doing sums: "₹30.90 / strip of 15", with
 * "₹2.06 per tablet" under it. The MRP is printed per pack but a bill line is counted in
 * tablets, so a pack price on its own beside "4" never explains the amount. A bottle or a
 * tube is one thing, so it is just "₹85.00 / bottle" and has no second line.
 */
export function describePrice(
  packMrp: number,
  unitsPerPack: number,
  unit: DispensingUnit,
): { pack: string; each: string | null } {
  const per = Math.max(1, unitsPerPack);
  if (per <= 1) return { pack: `₹${packMrp.toFixed(2)} / ${unitWordFor(unit, 1)}`, each: null };
  const each = Math.round((packMrp / per) * 100) / 100;
  return {
    pack: `₹${packMrp.toFixed(2)} / ${packNounFor(unit)} of ${per}`,
    each: `₹${each.toFixed(2)} per ${unitWordFor(unit, 1)}`,
  };
}

/** Every dispensing unit, in the order the enum declares them — what the
 * medicine editor offers. */
export const DISPENSING_UNITS: DispensingUnit[] = [
  'Tablet', 'Capsule', 'Bottle', 'Sachet', 'Tube', 'Vial',
  'Piece', 'Syrup', 'Moisturizer', 'Soap', 'Others',
];

/**
 * What a medicine is called on a document — its name with the strength.
 *
 * Strength is its own field now, so five records of one drug can all be
 * called "Cetzine". That is right for the catalogue and wrong for anything
 * printed: a prescription or an invoice line reading "Cetzine", with no
 * indication of whether it is the 5 mg or the 10 mg, is not usable by the
 * person holding it.
 *
 * Anything written onto a bill, a script or a dispensing label goes through
 * here.
 */
export function medicineDisplayName(
  medicine: { name: string; strength?: string | null },
): string {
  return [medicine.name, medicine.strength].filter(Boolean).join(' ');
}
