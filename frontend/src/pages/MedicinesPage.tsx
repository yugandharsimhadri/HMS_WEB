import { useCallback, useRef, useState, type FormEvent } from 'react';
import { api, ApiError } from '../api/client';
import type { MergeResult, Product, SimilarMedicine } from '../api/types';
import { MedicineEditorDialog } from '../pharmacy/MedicineEditorDialog';
import { useHotkey } from '../shell/hotkeys';
import { ShortcutHints } from '../shell/ShortcutHints';
import { useLoad } from '../shell/useLoad';

/**
 * The medicine catalogue — what a medicine is, not how much of it there is.
 *
 * Stock lives on Inventory. Setting a medicine up happens once; receiving and
 * correcting stock happens every delivery, often by someone else.
 */
export function MedicinesPage() {
  const [search, setSearch] = useState('');
  const [products, setProducts] = useState<Product[]>([]);
  const [editing, setEditing] = useState<Product | null | undefined>(undefined); // undefined = closed
  /** The medicine whose shared details a new strength is being copied from. */
  const [basedOn, setBasedOn] = useState<Product | null>(null);
  const [status, setStatus] = useState('');
  const [error, setError] = useState<string | null>(null);

  /** Medicines already in the catalogue that resemble one another, grouped. */
  const [duplicates, setDuplicates] = useState<SimilarMedicine[][]>([]);
  const [merging, setMerging] = useState(false);

  const searchRef = useRef<HTMLInputElement>(null);

  const G = 'Medicines';
  useHotkey('f2', 'Add a medicine', G, () => setEditing(null));
  useHotkey('f3', 'Find a medicine', G, () => {
    searchRef.current?.focus();
    searchRef.current?.select();
  }, { whileTyping: true });

  const find = useCallback(async (term: string) => {
    try {
      setProducts(await api.get<Product[]>(`/api/pharmacy/products?term=${encodeURIComponent(term)}&take=200`));
      // Cleared on the way out, not only set on the way in: a search that
      // failed once - a dropped connection, a token being refreshed - would
      // otherwise leave "Could not load the catalogue." above a catalogue
      // that is plainly there, for as long as the page stays open.
      setError(null);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not load the catalogue.');
    }
  }, []);

  const findDuplicates = useCallback(async () => {
    try {
      setDuplicates(await api.get<SimilarMedicine[][]>('/api/pharmacy/products/similar'));
    } catch {
      // Optional: the catalogue below is the screen's job, and this panel
      // failing to load is not a reason to show nothing.
    }
  }, []);

  /** Everything, which is what the screen opens on: its own function so the
   *  hook below has something stable to depend on. */
  const findAll = useCallback(() => find(''), [find]);
  useLoad(findAll);
  useLoad(findDuplicates);

  /**
   * Folds a group of duplicates into the one chosen to survive.
   *
   * One call per medicine being folded in, in sequence rather than at once:
   * each is its own transaction on the server, and a half-finished group is
   * recoverable - the ones that moved stay moved and the rest are still
   * listed here - whereas a race between them would not be.
   */
  const mergeInto = async (group: SimilarMedicine[], keep: SimilarMedicine) => {
    const others = group.filter((m) => m.id !== keep.id);
    const moving = others.reduce((sum, m) => sum + m.stockOnHand, 0);

    const agreed = window.confirm(
      `Fold ${others.map((m) => `"${m.name}"`).join(', ')} into "${keep.name}"?

` +
      `${moving} unit(s) of stock, their batches, receiving lines and past bill lines ` +
      `move across. Bills already issued still print exactly as they did - each line ` +
      `carries its own name, batch and price.

` +
      `"${keep.name}" keeps its own pack size, GST rate and schedule. ` +
      `The others are removed from the catalogue.`,
    );
    if (!agreed) return;

    setMerging(true);
    setError(null);
    try {
      let units = 0;
      for (const m of others) {
        const result = await api.post<MergeResult>(`/api/pharmacy/products/${m.id}/merge-into/${keep.id}`, {});
        units += result.units;
      }
      setStatus(`${others.length} medicine(s) folded into ${keep.name} — ${units} unit(s) of stock moved.`);
      await find(search);
      await findDuplicates();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not merge the medicines.');
    } finally {
      setMerging(false);
    }
  };

  const onSearch = (e: FormEvent) => {
    e.preventDefault();
    void find(search);
  };

  return (
    <div className="page wide">
      <div className="page-head">
        <div>
          <h1>Medicines</h1>
          <p className="hint">{products.length} medicine(s) in the catalogue</p>
        </div>
        <div className="inline-form">
          <form className="inline-form" onSubmit={onSearch}>
            <input ref={searchRef} placeholder="Name, maker or rack" value={search} onChange={(e) => setSearch(e.target.value)} />
            <button type="submit" className="ghost">Search</button>
          </form>
          <button type="button" className="primary" onClick={() => setEditing(null)}>+ New medicine</button>
        </div>
      </div>

      {error && <p className="auth-error">{error}</p>}
      {status && <p className="hint status-line">{status}</p>}

      {duplicates.length > 0 && (
        <section className="card">
          <h2>Possible duplicates <span className="hint">· {duplicates.length} group(s)</span></h2>
          <p className="hint">
            These differ only in spacing or capitals, so the catalogue is holding one medicine twice.
            It usually happens when a price rise is entered as a new medicine instead of a new batch —
            which splits the stock, the reorder level and every report in two, and puts two prices at
            the counter under one name. Choose the spelling to keep.
          </p>
          {duplicates.map((group) => (
            <table key={group.map((m) => m.id).join('-')}>
              <thead>
                <tr>
                  <th>Name</th><th>Strength</th><th>Maker</th><th>Pack</th>
                  <th className="num">In stock</th><th></th>
                </tr>
              </thead>
              <tbody>
                {group.map((m) => (
                  <tr key={m.id}>
                    <td>{m.name}</td>
                    <td>{m.strength ?? '—'}</td>
                    <td>{m.manufacturer ?? '—'}</td>
                    <td>{m.packSize ?? '—'}</td>
                    <td className="num">{m.stockOnHand}</td>
                    <td className="row-actions">
                      <button type="button" className="ghost" disabled={merging}
                              onClick={() => void mergeInto(group, m)}>
                        Keep this one
                      </button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          ))}
        </section>
      )}

      <section className="card">
        <table>
          <thead>
            <tr>
              <th>Name</th><th>Strength</th><th>Maker</th><th>Pack</th><th>Rack</th><th className="num">Per pack</th>
              <th className="num">GST</th><th>Schedule</th><th className="num">Stock</th><th></th>
            </tr>
          </thead>
          <tbody>
            {products.map((p) => (
              <tr key={p.id}>
                <td>
                  {p.name}
                  {!p.isActive && <span className="hint"> · inactive</span>}
                  {p.genericName && <div className="hint">{p.genericName}</div>}
                </td>
                <td>{p.strength ?? ''}</td>
                <td>{p.manufacturer ?? ''}</td>
                <td>{p.packSize ?? ''}</td>
                {/* Where it physically is. The desktop carries it here
                    because finding the box is half of dispensing. */}
                <td>{p.rackLocation ?? ''}</td>
                <td className="num">
                  {p.unitsPerPack}
                  {!p.allowLooseSale && p.unitsPerPack > 1 && <div className="hint">whole packs only</div>}
                </td>
                <td className="num">{p.gstRate}%</td>
                <td>{p.schedule === 'None' ? '' : p.schedule}</td>
                <td className="num">{p.stockOnHand}</td>
                <td className="row-actions">
                  <button type="button" className="ghost" onClick={() => setEditing(p)}>Edit</button>
                  {/* The common case after adding one strength is adding the
                      next. This carries over everything the variants share so
                      only the strength and pack have to be typed. */}
                  <button type="button" className="ghost" onClick={() => setBasedOn(p)}>
                    + Another strength
                  </button>
                </td>
              </tr>
            ))}
            {products.length === 0 && <tr><td colSpan={10}>No medicines match.</td></tr>}
          </tbody>
        </table>
      </section>

      <ShortcutHints keys={[['f2', 'new medicine'], ['f3', 'find']]} />

      {editing !== undefined && (
        <MedicineEditorDialog
          existing={editing}
          onClose={() => setEditing(undefined)}
          onSaved={async (message) => {
            setEditing(undefined);
            await find(search);
            // The panel below is stale the moment a medicine is saved - most
            // of all when the save was the one that answered "this is a
            // different medicine", which is how a duplicate gets in.
            await findDuplicates();
            setStatus(message);
          }}
        />
      )}

      {basedOn && (
        <MedicineEditorDialog
          existing={null}
          basedOn={basedOn}
          onClose={() => setBasedOn(null)}
          onSaved={async (message) => {
            setBasedOn(null);
            // Searched by the drug rather than left on the old filter, so the
            // new strength appears next to its siblings — which is the whole
            // point of having added it.
            const term = basedOn.genericName || basedOn.name;
            setSearch(term);
            await find(term);
            await findDuplicates();
            setStatus(message);
          }}
        />
      )}
    </div>
  );
}
