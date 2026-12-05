import type { ConcessionBill } from '../api/types';
import { useConcessionLimit } from './concessionLimit';

interface Props {
  bill: ConcessionBill;
  /** What the concession is taken off: the bill before it (after any package price). */
  billAmount: number;
  amount: string;
  reason: string;
  onAmount: (value: string) => void;
  onReason: (value: string) => void;
  disabled?: boolean;
}

/**
 * The concession on a bill: rupees off, and why. Sits in a bill's totals box, as
 * rows of it. Says the limit before anybody types, and says plainly when an amount
 * is over it - the server refuses it anyway, but the desk should not find out by
 * pressing Save. An Admin may go past the limit, and is told so.
 */
export function ConcessionFields({ bill, billAmount, amount, reason, onAmount, onReason, disabled }: Props) {
  const { percent, max, isAdmin } = useConcessionLimit(bill, billAmount);
  const value = Number(amount) || 0;
  const over = value > max + 0.0001;
  const tooMuch = value > billAmount + 0.0001;

  let hint: string;
  if (percent <= 0) hint = isAdmin ? 'No limit is set; as Admin you may give one.' : 'Only an Admin can give a concession here.';
  else hint = `Up to ${percent}% (₹${max.toFixed(2)})${isAdmin ? ' - as Admin you may give more' : ''}.`;

  return (
    <>
      <div className="concession-row">
        <span>Concession</span>
        <input
          type="number"
          min={0}
          step="0.01"
          inputMode="decimal"
          aria-label="Concession amount"
          value={amount}
          disabled={disabled}
          onChange={(e) => onAmount(e.target.value)}
        />
      </div>
      {value > 0 && (
        <div className="concession-row">
          <span>Reason</span>
          <input
            aria-label="Concession reason"
            placeholder="Required"
            value={reason}
            maxLength={200}
            disabled={disabled}
            onChange={(e) => onReason(e.target.value)}
          />
        </div>
      )}
      <div className={`concession-hint${(over && !isAdmin) || tooMuch ? ' warn' : ''}`}>
        {tooMuch ? 'More than the bill.' : over && !isAdmin ? `Over the limit - only an Admin can give more than ₹${max.toFixed(2)}.` : hint}
      </div>
    </>
  );
}
