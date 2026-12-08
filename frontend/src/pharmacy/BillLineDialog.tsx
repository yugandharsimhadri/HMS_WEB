import { useEffect, useRef, useState, type FormEvent } from 'react';
import type { SaleRow } from '../pages/PharmacyCounterPage';
import { describePacks } from '../clinical/doseMath';
import { lineAmounts } from '../clinical/gst';
import { useModalBehaviour } from '../shell/useModalBehaviour';
import { describePrice } from './packing';

interface Props {
  row: SaleRow;
  /** Of the same medicine on other lines (another batch), so "Give full" tops up only
   * what is still missing. */
  onOtherLines: number;
  /** Resolves false when the counter refused the number (a sealed pack, no stock). */
  onApply: (quantity: number) => Promise<boolean>;
  onRemove: () => void;
  onClose: () => void;
}

/**
 * One bill line, opened by clicking it: change how many, or take it off the bill.
 *
 * The bill row itself carries no buttons - just what is being sold - so the table stays
 * readable at a glance. Everything that changes a line is here, and nothing changes until
 * Update: the new amount is shown first, worked out exactly as the bill works it out.
 */
export function BillLineDialog({ row, onOtherLines, onApply, onRemove, onClose }: Props) {
  const [text, setText] = useState(String(row.quantity));
  const [busy, setBusy] = useState(false);
  const cardRef = useModalBehaviour(onClose);
  // Straight into the number, selected, so typing 4 replaces it. After the modal has settled
  // its own focus, which would otherwise land on the first button (−).
  const boxRef = useRef<HTMLInputElement>(null);
  useEffect(() => {
    const t = setTimeout(() => { boxRef.current?.focus(); boxRef.current?.select(); }, 0);
    return () => clearTimeout(t);
  }, []);

  const quantity = Math.floor(Number(text)) || 0;
  // A sealed pack moves a whole pack at a time.
  const step = row.wholePacksOnly ? row.unitsPerPack : 1;
  const price = describePrice(row.mrp, row.unitsPerPack, row.dispensingUnit);
  const amount = quantity > 0 ? lineAmounts(row.mrp, row.unitsPerPack, quantity, row.discountPercent, row.gstRate).net : 0;
  const packs = quantity > 0 && row.unitsPerPack > 1 ? describePacks(quantity, row.unitsPerPack, row.packLabel, row.unitName) : '';

  // What this line needs to hold for the patient to get everything the doctor wrote.
  const full = row.prescribed !== undefined ? row.prescribed - onOtherLines : 0;
  const taken = quantity + onOtherLines;

  const nudge = (by: number) => setText(String(Math.max(step, quantity + by)));

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    if (quantity <= 0 || busy) return;
    if (quantity === row.quantity) { onClose(); return; }
    setBusy(true);
    const ok = await onApply(quantity);
    setBusy(false);
    if (ok) onClose();
  };

  return (
    <div className="overlay" role="dialog" aria-modal="true" aria-label={`Change ${row.productName}`}>
      <div className="overlay-card bill-line-dialog" ref={cardRef}>
        <div className="overlay-head">
          <h2>{row.productName}</h2>
        </div>

        <form className="overlay-body" onSubmit={submit}>
          <p className="hint">
            Batch {row.batchNo || '—'} · exp {new Date(row.expiryDate).toLocaleDateString(undefined, { month: '2-digit', year: '2-digit' })}
            {' '}· {row.available} {row.unitName} in this batch
          </p>
          <p className="bill-line-price">
            <strong>{price.pack}</strong>
            {price.each && <span className="hint"> · {price.each}</span>}
          </p>
          {row.prescribed !== undefined && (
            <p className={taken < row.prescribed ? 'hint warn' : 'hint'}>
              {row.prescribed} {row.unitName} prescribed
              {taken !== row.prescribed && ` · giving ${taken}`}
            </p>
          )}

          <div className="bill-line-qty">
            <span className="field-label">Quantity</span>
            <button type="button" aria-label="Fewer" disabled={quantity - step < 1} onClick={() => nudge(-step)}>−</button>
            <input
              className="bill-qty"
              type="text"
              inputMode="numeric"
              autoComplete="off"
              aria-label={`Quantity of ${row.productName}`}
              ref={boxRef}
              value={text}
              onChange={(e) => setText(e.target.value.replace(/\D/g, ''))}
              onFocus={(e) => e.target.select()}
              onKeyDown={(e) => {
                // + and - nudge, the way the buttons beside the box do.
                if (e.key === '+' || e.key === '=') { e.preventDefault(); nudge(step); }
                if (e.key === '-') { e.preventDefault(); if (quantity - step >= 1) nudge(-step); }
              }}
            />
            <button type="button" aria-label="More" onClick={() => nudge(step)}>+</button>
            <span className="hint">{row.unitName}</span>
            {full > 0 && quantity !== full && (
              <button type="button" className="ghost" onClick={() => setText(String(full))}>
                Give full {row.prescribed}
              </button>
            )}
          </div>

          <p className="hint">
            {quantity > 0
              ? <>{packs && `${packs} · `}Amount <strong>₹{amount.toFixed(2)}</strong></>
              : 'Enter how many.'}
          </p>
          <p className="hint">More than this batch holds is made up from the next batch, nearest expiry first.</p>

          <div className="overlay-actions">
            <button type="submit" className="primary" disabled={quantity <= 0 || busy}>Update</button>
            <button type="button" className="danger" onClick={onRemove} disabled={busy}>Remove</button>
            <button type="button" className="ghost" onClick={onClose}>Close</button>
          </div>
        </form>
      </div>
    </div>
  );
}
