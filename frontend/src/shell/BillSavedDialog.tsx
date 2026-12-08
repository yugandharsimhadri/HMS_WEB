import { useState } from 'react';
import { openPdf } from '../api/client';
import { useModalBehaviour } from './useModalBehaviour';
import { WhatsAppSendButton } from './WhatsAppSendButton';
import type { SavedBill } from './savedBill';

interface Props {
  bill: SavedBill;
  /** "Bill saved" unless the screen calls it something else ("Order saved"). */
  heading?: string;
  /** Start the next bill: the screen clears and puts the cursor where a bill begins. */
  onNewBill: () => void;
  /** Just close the popup and stay on the screen as it is. */
  onClose: () => void;
}

/**
 * The moment a bill is saved, on every billing screen: its number and amount where they
 * cannot be missed, and the three things done next - Print (focused, so Enter prints),
 * New bill, and Close. The first print is the original; any after it says DUPLICATE.
 */
export function BillSavedDialog({ bill, heading = 'Bill saved', onNewBill, onClose }: Props) {
  const cardRef = useModalBehaviour(onClose);
  const [printed, setPrinted] = useState(bill.printed ?? false);
  const [printError, setPrintError] = useState('');

  const print = async () => {
    setPrintError('');
    try {
      await openPdf(`${bill.printPath}${printed ? '?reprint=true' : ''}`);
      setPrinted(true);
    } catch {
      setPrintError('The print did not open - allow pop-ups for this site, then press Print again.');
    }
  };

  return (
    <div className="overlay" role="dialog" aria-modal="true" aria-label={`${heading}: ${bill.billNo}`}>
      <div className="overlay-card bill-saved" ref={cardRef}>
        <div className="overlay-head">
          <h2>{heading}</h2>
        </div>
        <div className="overlay-body">
          <div className="bill-saved-summary">
            <span className="bill-saved-tick" aria-hidden="true">✓</span>
            <div>
              <div className="bill-saved-no">{bill.billNo}</div>
              <div className="hint">{[bill.customer, `Paid by ${bill.paidBy}`].filter(Boolean).join(' · ')}</div>
            </div>
            <div className="bill-saved-amount">₹{bill.amount.toFixed(2)}</div>
          </div>
          {bill.note && <p className="hint">{bill.note}</p>}
          {printError && <p className="hint warn">{printError}</p>}
          {bill.whatsApp && (
            <div className="bill-saved-share"><WhatsAppSendButton kind={bill.whatsApp.kind} id={bill.whatsApp.id} /></div>
          )}
          <div className="overlay-actions">
            <button type="button" className="primary" onClick={() => void print()} autoFocus>
              {printed ? 'Print again' : 'Print'}
            </button>
            <button type="button" onClick={onNewBill}>New bill</button>
            <button type="button" className="ghost" onClick={onClose}>Close</button>
          </div>
        </div>
      </div>
    </div>
  );
}
