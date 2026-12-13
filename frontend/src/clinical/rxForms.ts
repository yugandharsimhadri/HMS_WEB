import type { CatalogueEntry, DispensingUnit, RxForm } from '../api/types';

/**
 * What the consultation's prescription row offers for each kind of medicine,
 * and the defaults that let a doctor add a line without touching most boxes.
 *
 * The doctor picks a medicine; its kind (tablet, syrup, tube...) comes from the
 * pharmacy record, or from the name, or - for a medicine typed in - from the
 * patient's age. The kind decides what Morning / Noon / Night offer (a tablet in
 * halves, a syrup in ml, a tube "Apply"), fills them for the patient's age, and
 * works out the quantity. Every one of those stays editable.
 *
 * How a line is written, so that it prints the way a prescription is read and
 * can be put back into the boxes for editing:
 *   - the same amount at every time of day: Dose "1 tab" / "5 ml" / "Apply",
 *     Frequency "1-0-1" (which times);
 *   - different amounts: Dose "tab" / "ml", Frequency "1/2-0-1" (the amounts).
 *   - a vaccine: Dose "1 dose", no frequency and no days. It prints without
 *     frequency, days or quantity.
 */

export interface FormSpec {
  label: string;
  /** Has Morning / Noon / Night and a number of days. Off only for a vaccine. */
  course: boolean;
  /** What each time of day offers, '0' (not at that time) first. */
  options: string[];
  /** How the quantity is worked out: tablets counted, syrup bottles from ml, one pack, one dose. */
  measure: 'count' | 'ml' | 'pack' | 'once';
}

export const RX_FORMS: Record<RxForm, FormSpec> = {
  Tablet: { label: 'Tablet', course: true, measure: 'count', options: ['0', '1/4', '1/2', '3/4', '1', '1 1/2', '2'] },
  Capsule: { label: 'Capsule', course: true, measure: 'count', options: ['0', '1', '2'] },
  Syrup: {
    label: 'Syrup / oral drops (ml)', course: true, measure: 'ml',
    options: ['0', '0.3', '0.5', '0.6', '0.8', '1', '1.5', '2', '2.5', '3', '3.5', '4', '5', '6', '7.5', '10', '15'],
  },
  Drops: { label: 'Drops (eye / ear / nose)', course: true, measure: 'pack', options: ['0', '1', '2', '3', '4', '5'] },
  Ointment: { label: 'Tube / cream', course: true, measure: 'pack', options: ['0', '1'] },
  Sachet: { label: 'Sachet', course: true, measure: 'count', options: ['0', '1/2', '1'] },
  Injection: { label: 'Injection', course: true, measure: 'count', options: ['0', '1'] },
  Vaccine: { label: 'Vaccine', course: false, measure: 'once', options: [] },
  Inhaler: { label: 'Inhaler', course: true, measure: 'pack', options: ['0', '1', '2'] },
  Other: { label: 'Other', course: true, measure: 'pack', options: ['0', '1/2', '1', '2'] },
};

export const RX_FORM_ORDER: RxForm[] = ['Tablet', 'Capsule', 'Syrup', 'Drops', 'Ointment', 'Sachet', 'Injection', 'Vaccine', 'Inhaler', 'Other'];

export type Slots = [string, string, string];

/** '1/2' -> 0.5, '1 1/2' -> 1.5, '2.5' -> 2.5, '2.5 ml' -> 2.5; anything unreadable -> 0. */
export function amount(text: string): number {
  const t = text.trim().replace(/[a-z]+$/i, '').trim();
  if (!t) return 0;
  let total = 0;
  for (const part of t.split(/\s+/)) {
    const slash = part.indexOf('/');
    const value = slash > 0 ? Number(part.slice(0, slash)) / Number(part.slice(slash + 1)) : Number(part);
    if (!Number.isFinite(value)) return 0;
    total += value;
  }
  return total;
}

/** The word after an amount: "1 tab", "5 ml", "2 drops". Empty for Other. */
function unitWord(form: RxForm, value: number): string {
  switch (form) {
    case 'Tablet': return 'tab';
    case 'Capsule': return 'cap';
    case 'Syrup': return 'ml';
    case 'Drops': return value === 1 ? 'drop' : 'drops';
    case 'Sachet': return 'sachet';
    case 'Injection': return 'inj';
    case 'Inhaler': return value === 1 ? 'puff' : 'puffs';
    default: return '';
  }
}

/** How a time-of-day option reads in its box: "5 ml", "Apply", "1/2". */
export function optionLabel(form: RxForm, option: string): string {
  if (amount(option) === 0) return '0';
  if (form === 'Ointment') return 'Apply';
  if (form === 'Syrup' || form === 'Drops' || form === 'Inhaler') return `${option} ${unitWord(form, amount(option))}`;
  return option;
}

/** Whole years, with months as a fraction; null when the register has no age at all. */
export function ageInYears(p: { age: number; ageMonths: number; dateOfBirth: string | null }): number | null {
  if (p.dateOfBirth) {
    const born = new Date(`${p.dateOfBirth.slice(0, 10)}T00:00:00`);
    return (Date.now() - born.getTime()) / (365.25 * 24 * 3600 * 1000);
  }
  if (p.age === 0 && p.ageMonths === 0) return null;
  return p.age + p.ageMonths / 12;
}

/** A syrup dose by age, in ml - a starting point the doctor changes, never a rule. */
function syrupMlForAge(years: number | null): string {
  if (years === null || years >= 12) return '10';
  if (years < 0.5) return '1';
  if (years < 1) return '2';
  if (years < 3) return '2.5';
  if (years < 6) return '5';
  return '7.5';
}

/** Morning / Noon / Night as the row opens for this kind of medicine and this patient. */
export function defaultSlots(form: RxForm, years: number | null): Slots {
  const child = years !== null && years < 12;
  switch (form) {
    case 'Tablet': return child ? ['1/2', '0', '1/2'] : ['1', '0', '1'];
    case 'Syrup': { const ml = syrupMlForAge(years); return [ml, '0', ml]; }
    case 'Drops': return ['2', '0', '2'];
    case 'Injection': return ['1', '0', '0'];
    case 'Inhaler': return ['2', '0', '2'];
    case 'Vaccine': return ['0', '0', '0'];
    default: return ['1', '0', '1'];
  }
}

export function defaultDays(form: RxForm, lastDays: number): number {
  if (!RX_FORMS[form].course) return 0;
  if (form === 'Injection') return 1;
  return lastDays > 0 ? lastDays : 3;
}

const VACCINE = /vaccin|\b(bcg|b?opv|ipv|dtap|dtwp|dpt|tdap|mmr|pcv\d*|rotavac|rotasiil|rotarix|rotavirus|hep[\s-]?[ab]|hib|typhoid|tcv|varicella|influenza|hpv|pentavalent|pentavac|hexavalent|measles|cholera|rabies|meningo\w*|tetanus toxoid|infanrix|pentaxim|hexaxim|easyfive|easysix|prevenar|synflorix|pneumosil|varilrix|havrix|typbar|priorix|fluarix|vaxigrip|influvac|gardasil|cervarix|menactra)\b/i;

const BY_NAME: [RegExp, RxForm][] = [
  [/^(tab|tabs|tablet)\b/i, 'Tablet'],
  [/^(cap|caps|capsule)\b/i, 'Capsule'],
  [/^(syp|syr|syrup|susp|suspension|liq|oral drops?)\b/i, 'Syrup'],
  [/\b(drops?|drp)\b/i, 'Drops'],
  [/\b(oint|ointment|cream|gel|lotion)\b/i, 'Ointment'],
  [/^inj\b|\binjection\b/i, 'Injection'],
  [/\b(sachet|ors)\b/i, 'Sachet'],
  [/\b(inhaler|rotacaps?|respules?|nebuli[sz]er)\b/i, 'Inhaler'],
];

const BY_UNIT: Partial<Record<DispensingUnit, RxForm>> = {
  Tablet: 'Tablet', Capsule: 'Capsule', Syrup: 'Syrup', Bottle: 'Syrup', Sachet: 'Sachet',
  Tube: 'Ointment', Moisturizer: 'Ointment', Vial: 'Injection',
};

/** The kind of a medicine from its name, if the name says so ("Syp ...", "... cream"). */
export function formFromName(name: string): RxForm | null {
  if (VACCINE.test(name)) return 'Vaccine';
  return BY_NAME.find(([re]) => re.test(name.trim()))?.[1] ?? null;
}

/** The kind of a medicine: from its name, then the pharmacy record, then the patient's age. */
export function guessForm(product: CatalogueEntry | null, name: string, years: number | null): RxForm {
  return formFromName(product?.name ?? name)
    ?? (product?.genericName ? formFromName(product.genericName) : null)
    ?? (product ? BY_UNIT[product.dispensingUnit] : undefined)
    ?? formForAge(years);
}

/** The kind the row opens on before any medicine is chosen: a syrup for a child, a tablet otherwise. */
export function formForAge(years: number | null): RxForm {
  return years !== null && years < 12 ? 'Syrup' : 'Tablet';
}

/** The Dose and Frequency a line is saved with - see the comment at the top. */
export function writeLine(form: RxForm, slots: Slots): { dosage: string; frequency: string } {
  if (form === 'Vaccine') return { dosage: '1 dose', frequency: '' };
  const given = slots.filter((s) => amount(s) > 0);
  if (given.length === 0) return { dosage: '', frequency: '' };
  const same = given.every((s) => amount(s) === amount(given[0]));
  if (same) {
    const a = amount(given[0]);
    const dosage = form === 'Ointment' ? 'Apply' : `${given[0]} ${unitWord(form, a)}`.trim();
    return { dosage, frequency: slots.map((s) => (amount(s) > 0 ? '1' : '0')).join('-') };
  }
  return {
    dosage: form === 'Ointment' ? 'Apply' : unitWord(form, 2),
    frequency: slots.map((s) => (amount(s) > 0 ? s : '0')).join('-'),
  };
}

/** The boxes back from a saved line, for Edit. Null when the frequency is not
 *  written as three times of day ("BD", "SOS" from an older line). */
export function readSlots(dosage: string, frequency: string): Slots | null {
  const parts = frequency.split('-').map((p) => p.trim());
  if (parts.length !== 3) return null;
  const times = parts.every((p) => p === '0' || p === '1');
  const dose = dosage.trim().match(/^(\d+\/\d+|\d+(?:\.\d+)?(?:\s+\d+\/\d+)?)\b/);
  if (times && dose) return parts.map((p) => (p === '1' ? dose[1] : '0')) as Slots;
  if (times && /^apply/i.test(dosage.trim())) return parts as Slots;
  return parts.map((p) => p.replace(/\s*[a-z]+$/i, '')) as Slots;
}

/** "60 ML" -> 60, from the pack the pharmacy sells. */
function bottleMl(product: CatalogueEntry | null): number | null {
  const m = `${product?.packSize ?? ''} ${product?.name ?? ''}`.match(/(\d+(?:\.\d+)?)\s*ml\b/i);
  return m ? Number(m[1]) : null;
}

/**
 * Units to dispense: tablets for the whole course (rounded up - half a tablet
 * cannot be handed over), syrup bottles enough for the course when the bottle
 * size is known, otherwise one pack. Null when there is nothing to work from.
 */
export function quantityFor(form: RxForm, slots: Slots, days: number, product: CatalogueEntry | null): number | null {
  const spec = RX_FORMS[form];
  if (spec.measure === 'once' || spec.measure === 'pack') return 1;
  const perDay = slots.reduce((sum, s) => sum + amount(s), 0);
  if (perDay <= 0 || days <= 0) return null;
  if (spec.measure === 'count') return Math.ceil(perDay * days - 1e-9);
  const bottle = bottleMl(product);
  return bottle ? Math.max(1, Math.ceil((perDay * days) / bottle - 1e-9)) : 1;
}

/** Everything the row fills in for a kind of medicine: its usual times of day
 *  for this patient, the days, the dose and the quantity. */
export function entryDefaults(form: RxForm, years: number | null, lastDays: number, product: CatalogueEntry | null) {
  const slots = defaultSlots(form, years);
  const days = defaultDays(form, lastDays);
  return { slots, days, dosage: writeLine(form, slots).dosage, quantity: quantityFor(form, slots, days, product) ?? 0 };
}

/** A box's choices, plus the value it holds when that is not one of them (an older line). */
export function optionsWith(options: string[], current: string): string[] {
  return options.includes(current) ? options : [...options, current];
}

/** Common instructions, offered as the doctor types. */
export const INSTRUCTION_CHOICES = [
  'After food', 'Before food', 'At bedtime', 'Empty stomach', 'If fever above 100°F',
  'When needed (SOS)', 'Shake well before use', 'Apply on the affected area', 'Each eye', 'Each nostril',
];

export const DAY_CHOICES = [1, 2, 3, 5, 7, 10, 14, 15, 30];
