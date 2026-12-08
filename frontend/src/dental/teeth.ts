import type { DentalToothCondition } from '../api/types';

/**
 * FDI tooth numbering, as the chart lays it out: the patient's right on the screen's left,
 * upper jaw on top. Permanent teeth are 11-48, milk teeth 51-85.
 */
export const ADULT_UPPER = ['18', '17', '16', '15', '14', '13', '12', '11', '21', '22', '23', '24', '25', '26', '27', '28'];
export const ADULT_LOWER = ['48', '47', '46', '45', '44', '43', '42', '41', '31', '32', '33', '34', '35', '36', '37', '38'];
export const MILK_UPPER = ['55', '54', '53', '52', '51', '61', '62', '63', '64', '65'];
export const MILK_LOWER = ['85', '84', '83', '82', '81', '71', '72', '73', '74', '75'];

const ORDER = [...ADULT_UPPER, ...ADULT_LOWER, ...MILK_UPPER, ...MILK_LOWER];

export const CONDITIONS: { value: DentalToothCondition; label: string; short: string }[] = [
  { value: 'Decayed', label: 'Decayed', short: 'D' },
  { value: 'Missing', label: 'Missing', short: 'M' },
  { value: 'Filled', label: 'Filled', short: 'F' },
  { value: 'RootCanalTreated', label: 'Root canal treated', short: 'RCT' },
  { value: 'Crowned', label: 'Crowned', short: 'C' },
  { value: 'Implant', label: 'Implant', short: 'I' },
  { value: 'Fractured', label: 'Fractured', short: 'Fr' },
  { value: 'ToBeExtracted', label: 'To be extracted', short: 'X' },
  { value: 'Watch', label: 'Watch', short: 'W' },
];

export const conditionLabel = (c: DentalToothCondition) => CONDITIONS.find((x) => x.value === c)?.label ?? c;
export const conditionShort = (c: DentalToothCondition) => CONDITIONS.find((x) => x.value === c)?.short ?? '';

export const isTooth = (t: string) => ORDER.includes(t);

/** "36,37 46" → ["36", "37", "46"], valid teeth only, in chart order. */
export function parseTeeth(text: string | null | undefined): string[] {
  const found = (text ?? '').split(/[\s,;]+/).map((t) => t.trim()).filter(isTooth);
  return [...new Set(found)].sort((a, b) => ORDER.indexOf(a) - ORDER.indexOf(b));
}

/** The teeth as stored and printed: "36, 37". */
export const formatTeeth = (teeth: string[]) =>
  [...new Set(teeth)].sort((a, b) => ORDER.indexOf(a) - ORDER.indexOf(b)).join(', ');

/** Whatever was typed that is not a tooth - "38, 99" says 99 is wrong. */
export function badTeeth(text: string | null | undefined): string[] {
  return (text ?? '').split(/[\s,;]+/).map((t) => t.trim()).filter((t) => t && !isTooth(t));
}

/** The medical-alert conditions, in words. The server keeps the fixed list's keys. */
export const MEDICAL_LABELS: Record<string, string> = {
  Diabetes: 'Diabetes',
  Hypertension: 'High BP',
  HeartDisease: 'Heart disease',
  BloodThinners: 'On blood thinners',
  BleedingDisorder: 'Bleeding disorder',
  Asthma: 'Asthma',
  Epilepsy: 'Epilepsy',
  Pregnancy: 'Pregnant',
  Thyroid: 'Thyroid',
  KidneyDisease: 'Kidney disease',
  Hepatitis: 'Hepatitis',
  HivPositive: 'HIV positive',
  Bisphosphonates: 'On bisphosphonates',
  Smoker: 'Smoker',
};

/** The procedure pickers' "Others" choice: something not in the list, typed with its amount. */
export const OTHER = '__other';

export const money = (n: number) => `₹${n.toFixed(2)}`;
export const day = (iso: string | null | undefined) => (iso ? new Date(iso).toLocaleDateString() : '—');
/** yyyy-mm-dd for a date input, from a server date. */
export const forDateInput = (iso: string | null | undefined) => (iso ? iso.slice(0, 10) : '');
