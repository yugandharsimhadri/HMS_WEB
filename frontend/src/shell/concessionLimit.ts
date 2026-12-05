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

/** The most a bill may carry without an Admin, the same way the server works it out. */
export function concessionMax(billAmount: number, percent: number): number {
  return Math.floor(Math.max(0, billAmount) * Math.min(100, Math.max(0, percent))) / 100;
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
