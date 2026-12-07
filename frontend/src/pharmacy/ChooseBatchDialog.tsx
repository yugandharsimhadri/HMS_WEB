import type { Batch, Product } from '../api/types';
import { batchUnitPrice, sellableBatches } from '../api/types';
import { useModalBehaviour } from '../shell/useModalBehaviour';

interface Props {
  product: Product;
  /** The batch currently forced, or null while the counter is taking the default. */
  chosen: string | null;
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
 */
export function ChooseBatchDialog({ product, chosen, onClose, onChoose }: Props) {
  const cardRef = useModalBehaviour(onClose);
  const batches = sellableBatches(product);
  const defaultBatch = batches[0];

  return (
    <div className="overlay" role="dialog" aria-modal="true" aria-label="Choose a batch">
      <div className="overlay-card" ref={cardRef}>
        <div className="overlay-head">
          <h2>{product.name}</h2>
          <button type="button" className="ghost" onClick={onClose}>Close</button>
        </div>

        <div className="overlay-body">
          {batches.length === 0 ? (
            <p className="hint">Nothing in stock that can be sold.</p>
          ) : (
            <>
              <p className="hint">
                Nearest expiry is taken first unless you choose otherwise. A quantity larger than the
                batch you pick still falls to the rest in expiry order.
              </p>

              <table>
                <thead>
                  <tr>
                    <th>Batch</th><th>Expiry</th>
                    <th className="num">Price each</th><th className="num">Left</th><th></th>
                  </tr>
                </thead>
                <tbody>
                  {batches.map((b) => {
                    const isDefault = b.id === defaultBatch?.id;
                    const isChosen = chosen ? b.id === chosen : isDefault;
                    return (
                      <tr key={b.id} className={isChosen ? 'active-match' : undefined}>
                        <td>{b.batchNo || '—'}</td>
                        <td>{expiry(b)}</td>
                        <td className="num">₹{batchUnitPrice(b).toFixed(2)}</td>
                        <td className="num">{b.qtyOnHand}</td>
                        <td className="row-actions">
                          {isChosen
                            ? <span className="badge">{isDefault ? 'Default' : 'Chosen'}</span>
                            : (
                              <button
                                type="button"
                                className="ghost"
                                onClick={() => { onChoose(isDefault ? null : b.id); onClose(); }}
                              >
                                Use this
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
