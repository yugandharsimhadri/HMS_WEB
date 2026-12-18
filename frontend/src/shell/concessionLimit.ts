import { useState } from 'react';
import { useAuth } from '../auth/AuthContext';
import type { ConcessionBill, GeneralSettings } from '../api/types';
import { useSettings } from '../settings/SettingsContext';

/** The Settings field holding each bill type's limit. */
const LIMIT_KEY: Record<ConcessionBill, keyof GeneralSettings> = {
  Opd: 'concessionMaxOpdPercent',
  Pharmacy: 'concessionMaxPharmacyPercent',
  Diagnostics: 'concessionMaxDiagnosticsPercent',
  Lab: 'concessionMaxLabPercent',
  Procedures: 'concessionMaxProceduresPercent',
  Dental: 'concessionMaxDentalPercent',
  Inpatient: 'concessionMaxInpatientPercent',
};

/** The Settings field holding the concession each bill type starts with. */
const DEFAULT_KEY: Record<ConcessionBill, keyof GeneralSettings> = {
  Opd: 'concessionDefaultOpdPercent',
  Pharmacy: 'concessionDefaultPharmacyPercent',
  Diagnostics: 'concessionDefaultDiagnosticsPercent',
  Lab: 'concessionDefaultLabPercent',
  Procedures: 'concessionDefaultProceduresPercent',
  Dental: 'concessionDefaultDentalPercent',
  Inpatient: 'concessionDefaultInpatientPercent',
};

/** The most a bill may carry without an Admin, the same way the server works it out. */
export function concessionMax(billAmount: number, percent: number): number {
  return Math.floor(Math.max(0, billAmount) * Math.min(100, Math.max(0, percent))) / 100;
}

/** The reason a default concession is filled in with. */
export function defaultConcessionReason(percent: number): string {
  return `Standard concession ${percent}%`;
}

/** The limit, who is asking, and whether an amount is allowed - for a page that needs it. */
export function useConcessionLimit(bill: ConcessionBill, billAmount: number) {
  const { general } = useSettings();
  const { session } = useAuth();
  const percent = Number(general?.[LIMIT_KEY[bill]] ?? 0) || 0;
  const isAdmin = session?.role === 'Admin';
  const max = concessionMax(billAmount, percent);
  return { percent, max, isAdmin };
}

/**
 * A bill's concession as the counter fills it in: amount and reason.
 *
 * With a default set for this kind of bill (Settings > Concession limits), a new bill starts
 * with that percentage of `billAmount` already in the box, and a reason to go with it, and the
 * amount follows the bill as lines are added or taken off. Once the desk types an amount or a
 * reason, that is what stands: the default stops following. `reset` is a new bill (the default
 * again); `load` is a saved bill opened for editing (its own concession, never the default).
 *
 * The default is worked out like the limit, and Settings keeps it at or under the limit, so a
 * bill as it opens is always one the desk may save.
 *
 * `saved` is what a record already carries when the screen opens on it (a dental case): a
 * concession above nothing stands as it is; none follows the default.
 */
export function useConcession(
  bill: ConcessionBill,
  billAmount: number,
  saved: { amount: number; reason: string | null } | null = null,
) {
  const { general } = useSettings();
  const percent = Math.min(100, Math.max(0, Number(general?.[DEFAULT_KEY[bill]] ?? 0) || 0));
  /** What the desk typed; null while the bill follows the default. */
  const [typed, setTyped] = useState<string | null>(() => (saved && saved.amount > 0 ? String(saved.amount) : null));
  const [typedReason, setTypedReason] = useState<string | null>(() => (saved && saved.amount > 0 ? saved.reason ?? '' : null));

  const following = typed === null;
  const fromDefault = following && percent > 0 ? concessionMax(billAmount, percent) : 0;
  const amount = typed ?? String(fromDefault);
  const value = Number(amount) || 0;
  const reason = typedReason ?? (following && fromDefault > 0 ? defaultConcessionReason(percent) : '');

  return {
    /** As the box shows it. */
    amount,
    /** In rupees, for totals and saving. */
    value,
    reason,
    /** Filled in from the clinic's default, not typed or saved. */
    fromDefault: following && fromDefault > 0,
    setAmount: (next: string) => setTyped(next),
    setReason: (next: string) => setTypedReason(next),
    reset: () => { setTyped(null); setTypedReason(null); },
    load: (saved: number, savedReason: string | null) => { setTyped(String(saved)); setTypedReason(savedReason ?? ''); },
  };
}
