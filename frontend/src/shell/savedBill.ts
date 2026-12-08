import type { ClinicDocumentKind } from '../api/types';

/** What a billing screen hands the "Bill saved" popup the moment a bill is saved. */
export interface SavedBill {
  /** "INV00002", "DB00031", "LAB00012" - the number the customer is given. */
  billNo: string;
  amount: number;
  /** "Cash", "UPI", "Card", or "the IP bill" when it went on an admission. */
  paidBy: string;
  /** Who it was for; a walk-in "Guest" bill leaves it out. */
  customer?: string;
  /** The print route for this bill, e.g. /api/print/bill/{id}. */
  printPath: string;
  /** True when Save & print already printed it, so Print offers a duplicate. */
  printed?: boolean;
  /** The WhatsApp document to offer beside Print, on a patient's bill. */
  whatsApp?: { kind: ClinicDocumentKind; id: string };
  /** One more thing the save did, said under the amount: "2 doses recorded". */
  note?: string;
}

/** "Cash" / "Upi" / "Card" as a person writes it - or the IP bill it went on instead. */
export const paidByLabel = (mode: string, onIpBill: boolean) =>
  onIpBill ? 'the IP bill' : mode === 'Upi' ? 'UPI' : mode;
