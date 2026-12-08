import type { Batch, Product } from '../api/types';
import { sellableBatches } from '../api/types';
import { useModalBehaviour } from '../shell/useModalBehaviour';
import { describePrice, medicineDisplayName } from './packing';

interface Props {
  product: Product;
  /** The batch currently forced, or null while the counter is taking the default. */
  chosen: string | null;
  /** Opened by Add to bill because the prices differ, rather than by F10.
   * Choosing finishes the add, so the buttons say so. */
  forAdding?: boolean;
  onClose: () => void;
  onChoose: (batchId: string | null) => void;
}

const expiry = (b: Batch) =>
  new Date(b.expiryDate).toLocaleDateString(undefined, { month: 'short', year: 'numeric' });

/**
 * Choosing which batch a medicine comes off, instead of the nearest expiry.
 *
 * The default is not a guess that could be improved on — taking the oldest
 * stock first is what stops a shelf quietly expiring, and the counter should
 * leave it alone nearly every time. So this is reached by a key and never
 * opens by itself: a dialog in front of every multi-batch medicine would
 * interrupt most sales in a busy pharmacy, where holding two or three
 * batches of a fast mover is normal rather than exceptional.
 *
 * It exists because the prices differ. MRP is printed on the pack, so a
 * price rise between consignments means the customer pays a different amount
 * depending on which box is handed over, and sometimes the person at the
 * counter has a reason to decide that themselves.
 *
 * Add to bill opens it by itself in exactly that case — when the sellable
 * batches carry more than one price — and then the choice is not advisory:
 * it decides what the customer is about to be charged, so the dialog says
 * "Use this & add" and the line goes on the bill as soon as it is answered.
 * Several batches at one price still do not open it; there is nothing to
 * decide and a busy counter should not be stopped to confirm it.
 */
export function ChooseBatchDialog({ product, chosen, forAdding = false, onClose, onChoose }: Props) {
  const cardRef = useModalBehaviour(onClose);
  const batches = sellableBatches(product);
  const defaultBatch = batches[0];

  return (
    <div className="overlay" role="dialog" aria-modal="true" aria-label="Choose a batch">
      <div className="overlay-card batch-dialog" ref={cardRef}>
        <div className="overlay-head">
          <h2>{medicineDisplayName(product)}{product.packSize && <span className="hint"> · {product.packSize}</span>}</h2>
          <button type="button" className="ghost" onClick={onClose}>Close</button>
        </div>

        <div className="overlay-body">
          {batches.length === 0 ? (
            <p className="hint">Nothing in stock that can be sold.</p>
          ) : (
            <>
              <p className="hint">
                {forAdding
                  ? 'On the shelf at more than one price — choose the batch being handed over. '
                  : 'Nearest expiry is taken first unless you choose otherwise. '}
                A quantity larger than that batch is made up from the rest, nearest expiry first.
              </p>

              {/* Compact on purpose: a handful of batches should fit without a scroll bar, at the
                  same small size as every other list of figures. Short buttons; the nearest
                  expiry is marked with a tag rather than spelled out on its button. */}
              <table className="batch-table">
                <thead>
                  <tr>
                    <th>Batch</th><th>Expiry</th>
                    <th className="num">MRP</th><th className="num">Left</th><th></th>
                  </tr>
                </thead>
                <tbody>
                  {batches.map((b) => {
                    const isDefault = b.id === defaultBatch?.id;
                    const isChosen = chosen ? b.id === chosen : isDefault;
                    const price = describePrice(b.mrp, b.unitsPerPack, product.dispensingUnit);
                    return (
                      <tr key={b.id} className={isChosen ? 'selected-row' : undefined}>
                        <td>{b.batchNo || '—'}</td>
                        <td>
                          {expiry(b)}
                          {isDefault && <span className="badge batch-tag">nearest expiry</span>}
                        </td>
                        <td className="num">
                          <strong>{price.pack}</strong>
                          {price.each && <div className="hint">{price.each}</div>}
                        </td>
                        <td className="num">{b.qtyOnHand}</td>
                        <td className="row-actions">
                          {/* While adding, every row needs its own button — including the
                              default one, which is the batch picked most often. */}
                          {isChosen && !forAdding
                            ? <span className="badge">{isDefault ? 'Default' : 'Chosen'}</span>
                            : (
                              <button
                                type="button"
                                className={forAdding && isDefault ? 'primary' : undefined}
                                onClick={() => { onChoose(isDefault ? null : b.id); onClose(); }}
                              >
                                {forAdding ? 'Add' : 'Use'}
                              </button>
                            )}
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>

              {chosen && chosen !== defaultBatch?.id && defaultBatch && (
                <p className="hint">
                  Batch {defaultBatch.batchNo || '—'} expires {expiry(defaultBatch)} and is being left on the
                  shelf. <button type="button" className="ghost" onClick={() => { onChoose(null); onClose(); }}>
                    Take nearest expiry instead
                  </button>
                </p>
              )}
            </>
          )}
        </div>
      </div>
    </div>
  );
}
