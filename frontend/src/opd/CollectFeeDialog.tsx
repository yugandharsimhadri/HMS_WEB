import { useState, type FormEvent } from 'react';
import { api, ApiError, openPdf } from '../api/client';
import type { PaymentMode, Visit } from '../api/types';
import { useModalBehaviour } from '../shell/useModalBehaviour';
import { ConcessionFields } from '../shell/ConcessionFields';
import { ClearAndCancel } from '../shell/ClearAndCancel';

interface Props {
  visit: Visit;
  onClose: () => void;
  onCollected: (message: string) => void;
}

/**
 * Taking the consultation fee.
 *
 * Pressing "Fee" on a tile used to take the money there and then, at whatever
 * payment mode happened to be left selected, and go straight to a print
 * preview. A receipt is numbered and dated the moment it is written, so a fee
 * taken wrongly is a fee reversed on paper. So this asks: the amount and the
 * mode are both on screen and both editable, and the last press names the
 * figure and the patient.
 */
export function CollectFeeDialog({ visit, onClose, onCollected }: Props) {
  const booked = visit.fee;
  const [concession, setConcession] = useState('0');
  const [reason, setReason] = useState('');
  const [mode, setMode] = useState<PaymentMode>('Cash');
  const [transactionNo, setTransactionNo] = useState('');
  const [printReceipt, setPrintReceipt] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  // The fee is as booked; anything off it is a concession, with a reason, within the
  // limit in Settings. Changing the fee itself is done on the visit, not here.
  const off = Number(concession) || 0;
  const amount = Math.max(0, booked - off);

  // A reference number only means anything once money moved electronically —
  // cash has nothing to reconcile against.
  const showTransactionNo = mode === 'Upi' || mode === 'Card';

  /**
   * Back to how this opened — empty for a new record, the saved values for
   * one being edited. Nothing is written, so Clear can lose only what has
   * been typed since.
   */
  const clear = () => {
    setConcession('0');
    setReason('');
    setMode('Cash');
    setTransactionNo('');
    setPrintReceipt(true);
    setError(null);
  };

  const onSubmit = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);

    if (off < 0 || off > booked) {
      setError('The concession must be between nothing and the fee.');
      return;
    }
    if (off > 0 && !reason.trim()) {
      setError('Give a reason for the concession.');
      return;
    }

    // The last gate before a receipt number is burnt. It names the figure,
    // the mode and the patient, because those are the three things that get
    // mixed up when two people are at the desk at once.
    const confirmed = window.confirm(
      `Take ₹${amount.toFixed(2)} from ${visit.patient.name} by ${mode}?`,
    );
    if (!confirmed) return;

    setBusy(true);
    try {
      const paid = await api.post<Visit>(`/api/visits/${visit.id}/collect-fee`, {
        mode,
        transactionNo: transactionNo.trim() || null,
        concession: off,
        concessionReason: off > 0 ? reason.trim() : null,
      });

      onCollected(
        `Receipt ${paid.feeReceiptNo} — ₹${paid.feeNet.toFixed(2)} received from ${paid.patient.name} by ${mode}.`,
      );

      if (printReceipt) {
        try {
          await openPdf(`/api/print/receipt/${visit.id}`);
        } catch {
          // The money is taken and the receipt is numbered; a blocked pop-up
          // must not read as a failed collection. It reprints from the queue.
        }
      }
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not take the fee.');
      setBusy(false);
    }
  };

  const scheduled = new Date(visit.scheduledOn);

  const cardRef = useModalBehaviour(onClose);

  return (
    <div className="overlay" role="dialog" aria-modal="true" aria-label="Consultation fee">
      <div className="overlay-card" ref={cardRef}>
        <div className="overlay-head">
          <h2>Token {visit.tokenNo} — {visit.patient.name}</h2>
          <button type="button" className="ghost" onClick={onClose}>Close</button>
        </div>

        <form className="overlay-body" onSubmit={onSubmit}>
          {/* Who is being seen and by whom: the check before money changes hands. */}
          <p className="hint">
            {`${visit.patient.ageText} `}
            {visit.patient.gender.charAt(0)} · booked {scheduled.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })}
            {' '}· {visit.doctor.name}
          </p>

          <div className="totals">
            <div><span>Consultation fee</span><span>₹{booked.toFixed(2)}</span></div>
            <ConcessionFields
              bill="Opd"
              billAmount={booked}
              amount={concession}
              reason={reason}
              onAmount={setConcession}
              onReason={setReason}
            />
            <div className="net"><span>To collect</span><span>₹{amount.toFixed(2)}</span></div>
          </div>

          <label>
            Payment mode
            <select value={mode} onChange={(e) => setMode(e.target.value as PaymentMode)}>
              <option value="Cash">Cash</option>
              <option value="Upi">UPI</option>
              <option value="Card">Card</option>
            </select>
          </label>

          {showTransactionNo && (
            <label>
              Transaction / reference no.
              <input value={transactionNo} onChange={(e) => setTransactionNo(e.target.value)} />
            </label>
          )}

          <label className="checkbox-label">
            <input
              type="checkbox"
              checked={printReceipt}
              onChange={(e) => setPrintReceipt(e.target.checked)}
            />
            Print the receipt
          </label>

          {error && <p className="auth-error">{error}</p>}

          <div className="overlay-actions">
            <button type="submit" disabled={busy}>{busy ? 'Taking…' : 'Take fee'}</button>
            <ClearAndCancel onClear={clear} onCancel={onClose} busy={busy} />
          </div>
        </form>
      </div>
    </div>
  );
}
