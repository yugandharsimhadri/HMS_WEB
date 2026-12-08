import { useEffect, useMemo, useRef, useState, type FormEvent } from 'react';
import { useNavigate } from 'react-router-dom';
import { api, ApiError, openPdf } from '../api/client';
import type { AdmissionRow, Batch, CounterVisit, DispensingUnit, PaymentMode, PharmacyProfile, Product, Sale, Visit } from '../api/types';
import { CounterPatientBox } from '../pharmacy/CounterPatientBox';
import { awaitingPharmacy, type CounterCustomer } from '../pharmacy/counterCustomer';
import { ChargeToIp } from '../inpatient/ChargeToIp';
import { useActiveAdmission } from '../inpatient/useActiveAdmission';
import { useGeneralSettings } from '../settings/SettingsContext';
import { batchUnitPrice, counterUnitPrice, sellableBatches, sellablePrices } from '../api/types';
import { billAmounts, gross, lineAmounts, lineAmountsWithDiscount, spreadConcession } from '../clinical/gst';
import { ConcessionFields } from '../shell/ConcessionFields';
import { describePacks } from '../clinical/doseMath';
import { describePrice, medicineDisplayName, packNounFor, unitWordFor } from '../pharmacy/packing';
import { QuickStockDialog } from '../pharmacy/QuickStockDialog';
import { ChooseBatchDialog } from '../pharmacy/ChooseBatchDialog';
import { BillLineDialog } from '../pharmacy/BillLineDialog';
import { describeCombo, useHotkey } from '../shell/hotkeys';
import { ShortcutHints } from '../shell/ShortcutHints';
import { ClearAndCancel } from '../shell/ClearAndCancel';
import { BillSavedDialog } from '../shell/BillSavedDialog';
import { paidByLabel, type SavedBill } from '../shell/savedBill';

interface Allocation {
  batch: Batch;
  units: number;
}

/** One line on the bill being built at the counter. */
export interface SaleRow {
  productId: string;
  batchId: string;
  productName: string;
  batchNo: string;
  expiryDate: string;
  hsnCode: string;
  gstRate: number;
  schedule: string;
  available: number;
  unitsPerPack: number;
  packLabel: string | null;
  unitName: string;
  quantity: number;
  mrp: number;
  discountPercent: number;
  /** What the doctor prescribed of this medicine, in the same units as quantity, when the
   * line came from a prescription - shown beside the quantity, which the patient may cut
   * down ("6 prescribed", 4 taken). */
  prescribed?: number;
  /** What one of it is, for "₹30.90 / strip of 15 · ₹2.06 per tablet". */
  dispensingUnit: DispensingUnit;
  /** Sealed packs that are never broken open: – and + then step a whole pack at a time. */
  wholePacksOnly: boolean;
}

/** One bill line's identity across re-allocations - a batch is on the bill at most once. */
const lineKey = (l: SaleRow) => l.batchId;

/** What one of a medicine is called, so "9 loose" reads "9 tablets". */
const unitWord = (product: Product, count: number) => unitWordFor(product.dispensingUnit, count);

/** "strips of 15" for tablets, "boxes" for sachets — the desktop's PackWord. */
const packWord = (product: Product): string => packNounFor(product.dispensingUnit, 2);

const daysToExpiry = (iso: string) =>
  Math.floor((new Date(iso).getTime() - Date.now()) / 86_400_000);

export function PharmacyCounterPage() {
  const navigate = useNavigate();
  const [search, setSearch] = useState('');
  const [matches, setMatches] = useState<Product[]>([]);
  const [selected, setSelected] = useState<Product | null>(null);

  const [quantity, setQuantity] = useState(1);
  const [quantityUnit, setQuantityUnit] = useState('');
  // What was last chosen for each medicine, so the second sale of the day
  // does not have to be told again.
  const rememberedUnit = useRef<Record<string, string>>({});

  const [lines, setLines] = useState<SaleRow[]>([]);
  const [customerName, setCustomerName] = useState('Guest');
  const [doctorName, setDoctorName] = useState('');
  const [paymentMode, setPaymentMode] = useState<PaymentMode>('Cash');
  const [transactionNo, setTransactionNo] = useState('');

  // Who the bill is for, from the patient box: one of today's OPD visits, anyone on the
  // register, an admitted patient, or a walk-in name. Null until chosen (a "Guest" bill).
  const [counterVisits, setCounterVisits] = useState<CounterVisit[]>([]);
  const [customer, setCustomer] = useState<CounterCustomer | null>(null);
  const patientRef = useRef<HTMLInputElement>(null);

  // An admitted patient's medicines can go on their IP bill. They appear in the patient box
  // only when the clinic has switched that on; picking one is itself the choice, so it ticks the box.
  const general = useGeneralSettings();
  const linkedBilling = Boolean(general?.inpatientEnabled && general?.ipLinkedBilling);
  const [admitted, setAdmitted] = useState<AdmissionRow[]>([]);
  const [chargeToIp, setChargeToIp] = useState(false);

  const linkedVisit = customer?.kind === 'visit' ? customer.visit : customer?.kind === 'patient' ? customer.visit : null;
  const selectedVisitId = linkedVisit?.visitId ?? '';
  const [concession, setConcession] = useState('0');
  const [concessionReason, setConcessionReason] = useState('');

  const [gstRegistered, setGstRegistered] = useState(false);
  const [status, setStatus] = useState('');
  /** "Dolo 650 mg added." - said once and gone after a few seconds, or as soon as the next
   * medicine is typed, so it never sits on screen describing an earlier line. */
  const [flash, setFlash] = useState('');
  useEffect(() => {
    if (!flash) return;
    const t = setTimeout(() => setFlash(''), 3500);
    return () => clearTimeout(t);
  }, [flash]);
  const [warning, setWarning] = useState('');
  const [loadWarning, setLoadWarning] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  /** The bill just saved, shown in the "Bill saved" popup until it is closed. */
  const [saved, setSaved] = useState<SavedBill | null>(null);

  const [quickStockFor, setQuickStockFor] = useState<Product | null>(null);

  /** A batch the counter chose by hand for the medicine in the box, instead of
   * the nearest expiry. Cleared whenever the medicine changes - it belongs to
   * this choice of medicine, not to the bill. */
  const [batchFor, setBatchFor] = useState<string | null>(null);
  const [choosingBatch, setChoosingBatch] = useState(false);
  /** True when the popup was opened by Add to bill rather than by F10, so
   * choosing a batch finishes the add instead of just remembering it. */
  const [addAfterChoosing, setAddAfterChoosing] = useState(false);

  // The counter's keyboard. The search box is where the hands live, so it
  // gets a ref: every shortcut that ends an action returns focus here rather
  // than leaving the operator to reach for the mouse to start the next line.
  const searchRef = useRef<HTMLInputElement>(null);
  /** Choosing a medicine moves here, so the next keys typed are the quantity and Enter adds. */
  const qtyRef = useRef<HTMLInputElement>(null);
  /** The list under the medicine box: open while typing in it, shut once a medicine is
   * chosen or the box is left. */
  const [listOpen, setListOpen] = useState(false);

  // Which match the arrow keys are sitting on. -1 is "none yet", which is
  // what a fresh search should be: pressing Enter then adds nothing by
  // accident.
  const [highlight, setHighlight] = useState(-1);

  // Only fetched when the clinic bills medicines to IP; the patient box is handed an empty
  // list otherwise (see below), so nothing needs emptying here.
  useEffect(() => {
    if (!linkedBilling) return;
    void api.get<AdmissionRow[]>('/api/inpatient/admissions?status=Admitted')
      .then(setAdmitted).catch(() => setAdmitted([]));
  }, [linkedBilling]);

  /** Today's OPD for the patient box - again whenever it is opened, as the doctor finishes more. */
  const reloadVisits = () => {
    void api.get<CounterVisit[]>('/api/pharmacy/counter-visits').then(setCounterVisits).catch(() => {
      // Optional enrichment: the register search and walk-in names still work without it.
    });
  };

  useEffect(() => {
    void api.get<PharmacyProfile>('/api/settings/pharmacy')
      .then((p) => setGstRegistered(p.gstRegistered))
      .catch(() => {
      // Optional enrichment: an empty list here costs a little typing, not
      // correctness, and no screen states anything about it being empty.
    });
    reloadVisits();
    // Once, on opening the counter.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  // Filters as the operator types — no button to press. Nothing is chosen for them, even
  // when one medicine matches: the operator picks from the list, the way the prescription
  // form works, so what goes on the bill is always the row they saw with its price and
  // stock - never a guess made from half a name.
  useEffect(() => {
    let cancelled = false;
    void (async () => {
      const found = await api.get<Product[]>(`/api/pharmacy/products?term=${encodeURIComponent(search)}&take=40`);
      if (!cancelled) setMatches(found);
    })();
    return () => { cancelled = true; };
  }, [search]);

  const pick = (product: Product) => {
    setSelected(product);
    setBatchFor(null);
    setListOpen(false);
    setHighlight(-1);
    // Chosen: on to the quantity, where Enter adds the line.
    setTimeout(() => { qtyRef.current?.focus(); qtyRef.current?.select(); }, 0);

    // Offer the units this medicine can actually be sold in: a syrup is
    // bottles and nothing else; a strip of ten is tablets, or strips of 10.
    const perPack = Math.max(1, product.unitsPerPack);
    const units = [unitWord(product, 2)];
    if (perPack > 1) units.push(`${packWord(product)} of ${perPack}`);

    const remembered = rememberedUnit.current[product.id];
    setQuantityUnit(remembered && units.includes(remembered) ? remembered : units[0]);
  };

  const quantityUnits = useMemo(() => {
    if (!selected) return [];
    const perPack = Math.max(1, selected.unitsPerPack);
    const units = [unitWord(selected, 2)];
    if (perPack > 1) units.push(`${packWord(selected)} of ${perPack}`);
    return units;
  }, [selected]);

  /** The quantity box in base units, whatever unit sits beside it. */
  const inBaseUnits = (product: Product, qty: number) => {
    const perPack = Math.max(1, product.unitsPerPack);
    const choseWholePacks = perPack > 1 && quantityUnit === `${packWord(product)} of ${perPack}`;
    return choseWholePacks ? qty * perPack : qty;
  };

  const selectedSummary = useMemo(() => {
    if (!selected) return '';
    const stock = selected.stockOnHand;
    if (stock <= 0) return `${selected.name} · out of stock`;

    const batches = sellableBatches(selected);
    // The batch chosen by hand, or the one the allocator would take anyway.
    const taking = (batchFor ? batches.find((b) => b.id === batchFor) : null) ?? batches[0];
    if (!taking) return `${selected.name} · nothing in stock that can be sold`;

    const price = batchUnitPrice(taking);
    const expires = new Date(taking.expiryDate)
      .toLocaleDateString(undefined, { month: 'short', year: 'numeric' });

    // Which batch, not just how much: with two prices on the shelf the figure
    // alone does not say what is being handed over, and the batch number is
    // what the customer's strip is printed with.
    const shown = describePrice(taking.mrp, taking.unitsPerPack, selected.dispensingUnit);
    let line = `${selected.name} · ${shown.each ?? shown.pack}${shown.each ? ` (${shown.pack})` : ''} from batch ${taking.batchNo || '—'}` +
      ` (exp ${expires}) · ${taking.qtyOnHand} of ${stock} ${unitWord(selected, stock)} at this price`;

    if (batchFor) line += ' · chosen by hand';

    // Say the other prices out loud. A quantity larger than this batch runs
    // straight into them, and the bill then carries two lines at two rates.
    const others = sellablePrices(selected).filter((p) => p !== price);
    if (others.length > 0)
      line += `, then ${others.map((p) => `₹${p.toFixed(2)}`).join(', ')}`;

    return line;
  }, [selected, batchFor]);

  /** Replaces every line for one medicine from a fresh allocation, so a
   * second Add of the same medicine does not double-count against the
   * same batch. */
  const relay = (product: Product, allocations: Allocation[]) => {
    setLines((prev) => {
      // What the doctor prescribed stays with the medicine however its lines are re-laid.
      const prescribed = prev.find((l) => l.productId === product.id)?.prescribed;
      // Back where the medicine already was, not at the bottom: a line being edited must not
      // jump away from under the cursor every time its quantity changes.
      const at = prev.findIndex((l) => l.productId === product.id);
      const rest = prev.filter((l) => l.productId !== product.id);
      const before = at < 0 ? rest.length : prev.slice(0, at).filter((l) => l.productId !== product.id).length;
      const relaid: SaleRow[] = allocations.map((a) => ({
        productId: product.id,
        batchId: a.batch.id,
        productName: medicineDisplayName(product),
        batchNo: a.batch.batchNo,
        expiryDate: a.batch.expiryDate,
        hsnCode: product.hsnCode,
        // Zero when the pharmacy is not registered, so no tax is extracted
        // from the MRP and the bill carries none.
        gstRate: gstRegistered ? product.gstRate : 0,
        schedule: product.schedule,
        available: a.batch.qtyOnHand,
        unitsPerPack: a.batch.unitsPerPack,
        packLabel: product.packSize,
        unitName: unitWord(product, 2),
        quantity: a.units,
        mrp: a.batch.mrp,
        discountPercent: 0,
        prescribed,
        dispensingUnit: product.dispensingUnit,
        wholePacksOnly: !product.allowLooseSale && a.batch.unitsPerPack > 1,
      }));
      return [...rest.slice(0, before), ...relaid, ...rest.slice(before)];
    });
  };

  const addLine = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);
    setWarning('');

    if (!selected) { setWarning('Choose a medicine from the list first.'); return; }
    if (quantity <= 0) { setWarning('Quantity must be at least 1.'); return; }

    const product = selected;

    // The shelf holds this medicine at two different prices, so which box is
    // handed over decides what the customer pays. Ask before it goes on the
    // bill rather than after: once the line is there the operator has already
    // quoted a figure. Only when the prices actually differ — several batches
    // at one price are the ordinary case for a fast mover and the counter
    // should not be stopped for them. A batch already forced with F10 is an
    // answer to this question, so it does not get asked again.
    if (batchFor === null && sellablePrices(product).length > 1) {
      setAddAfterChoosing(true);
      setChoosingBatch(true);
      return;
    }

    await commitAdd(product, batchFor);
  };

  /**
   * Puts the medicine on the bill. Split from addLine so the batch popup can
   * finish an add the operator already asked for, instead of making them
   * press Add to bill a second time after choosing.
   */
  const commitAdd = async (product: Product, preferBatchId: string | null) => {
    setError(null);
    setWarning('');

    const adding = inBaseUnits(product, quantity);

    // Some things cannot be broken open — a sealed bottle, a sachet strip
    // the manufacturer seals as one. The medicine says so and this is where
    // it has to mean something.
    if (!product.allowLooseSale && product.unitsPerPack > 1 && adding % product.unitsPerPack !== 0) {
      const packs = Math.floor(adding / product.unitsPerPack) + 1;
      setWarning(
        `${product.name} is not sold loose — it goes out in whole packs of ${product.unitsPerPack}. ` +
        `Enter ${packs * product.unitsPerPack} for ${packs} pack(s).`,
      );
      return;
    }

    // Whatever is already on this bill is committed as far as stock goes.
    const alreadyOnBill = lines.filter((l) => l.productId === product.id).reduce((s, l) => s + l.quantity, 0);

    try {
      const result = await api.post<{ allocations: Allocation[]; shortfall: number }>('/api/pharmacy/allocate', {
        productId: product.id,
        units: alreadyOnBill + adding,
        preferBatchId,
      });

      if (result.shortfall > 0) {
        const have = result.allocations.reduce((s, a) => s + a.units, 0) - alreadyOnBill;
        setWarning(
          have <= 0
            ? `${product.name} has none left that can be sold.`
            : `Only ${have} ${unitWord(product, Math.max(have, 2))} of ${product.name} left to sell.`,
        );
        return;
      }

      relay(product, result.allocations);

      // The load report named what was out of stock at the time. Once
      // something has actually gone onto the bill it is stale, and a stale
      // "nothing could be billed" sitting above a bill with lines on it is
      // worse than no message. So is the last bill's "saved" - this is a new one.
      setLoadWarning('');
      setStatus('');
      setSaved(null);

      // Nearest expiry goes first, which is right — but handing over
      // something with a fortnight left without saying so is how a customer
      // comes back.
      const soonest = Math.min(...result.allocations.map((a) => daysToExpiry(a.batch.expiryDate)));
      if (soonest <= 30) {
        const b = result.allocations.find((a) => daysToExpiry(a.batch.expiryDate) === soonest)!.batch;
        setWarning(
          `${product.name} batch ${b.batchNo} expires ${new Date(b.expiryDate).toLocaleDateString(undefined, { month: 'short', year: 'numeric' })} — ` +
          `${soonest} day(s) away. It is still on the bill; tell the customer.`,
        );
      }

      // Two prices for one medicine on a bill looks like a mistake unless
      // the operator knows before the customer asks.
      // The H1 reminder stays until the bill is saved - it is something still to do.
      // "Added" is only a confirmation, so it goes by itself.
      const prices = new Set(result.allocations.map((a) => a.batch.mrp)).size;
      if (product.schedule === 'H1') setStatus(`${product.name} is Schedule H1 — record the prescriber's name on this bill.`);
      setFlash(
        result.allocations.length > 1
          ? `${product.name}: ${adding} from ${result.allocations.length} batches — ` +
            result.allocations.map((a) => `${a.units} from ${a.batch.batchNo}`).join(', ') +
            (prices > 1 ? ' at different prices.' : '.')
          : `${medicineDisplayName(product)} added.`,
      );

      // The line is on the bill, so the search that found it goes: left
      // there, pressing Add again re-lays the line they already have
      // instead of adding the next medicine.
      setQuantity(1);
      setSelected(null);
      setBatchFor(null);
      setSearch('');
      focusSearch();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not allocate stock.');
    }
  };

  /**
   * Changing a quantity has to re-take stock: raising it past what its batch
   * holds needs another batch, and lowering it should give the rest back.
   * Without this the line stays pinned to one batch and only fails on save.
   */
  /** Resolves false when the change was refused, so the box can put the old number back. */
  const changeQuantity = async (key: string, newQuantity: number): Promise<boolean> => {
    const row = lines.find((l) => lineKey(l) === key);
    if (!row) return false;
    setWarning('');
    // The medicine's total with this one line changed - its other batches stay as they are.
    const wanted = lines
      .filter((l) => l.productId === row.productId)
      .reduce((s, l) => s + (lineKey(l) === key ? newQuantity : l.quantity), 0);

    // One product by id. This used to fetch the whole catalogue and search
    // it here, which at three hundred medicines meant downloading 1.7 MB to
    // answer a question about a single row — on every quantity edit.
    const product = matches.find((p) => p.id === row.productId)
      ?? await api.get<Product>(`/api/pharmacy/products/${row.productId}`).catch(() => null);
    if (!product) return false;

    // The same rule as adding: a sealed pack cannot be cut to 4 tablets here either.
    if (!product.allowLooseSale && product.unitsPerPack > 1 && wanted % product.unitsPerPack !== 0) {
      setWarning(
        `${product.name} is not sold loose — it goes out in whole packs of ${product.unitsPerPack}. ` +
        `The line stays at ${row.quantity}.`,
      );
      return false;
    }

    try {
      const result = await api.post<{ allocations: Allocation[]; shortfall: number }>('/api/pharmacy/allocate', {
        productId: row.productId,
        units: wanted,
      });

      if (result.shortfall > 0) {
        const have = result.allocations.reduce((s, a) => s + a.units, 0);
        setWarning(
          `Only ${have} ${unitWord(product, Math.max(have, 2))} of ${product.name} can be sold. ` +
          `The line has been set back to ${have}.`,
        );
      }
      relay(product, result.allocations);
      return true;
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not re-take stock.');
      return false;
    }
  };

  // The bill line open in its popup - clicked, or Enter on it - by batch, not position, so
  // it is still the same line after a re-allocation.
  const [editingLine, setEditingLine] = useState<string | null>(null);
  const editingRow = editingLine ? lines.find((l) => lineKey(l) === editingLine) ?? null : null;
  const billRef = useRef<HTMLTableSectionElement>(null);
  /** Puts the keyboard on a bill line, so ↑ ↓ Enter and Delete work from there. */
  const focusLine = (key: string) => {
    setTimeout(() => billRef.current?.querySelector<HTMLElement>(`tr[data-line="${CSS.escape(key)}"]`)?.focus(), 0);
  };
  const moveLine = (from: string, by: -1 | 1) => {
    const at = lines.findIndex((l) => lineKey(l) === from);
    const to = lines[at + by];
    if (to) focusLine(lineKey(to));
  };

  /** The line just removed, with where it stood - an Undo for a few seconds, since a
   * Delete key that takes a line off the bill should be easy to take back. */
  const [removed, setRemoved] = useState<{ line: SaleRow; at: number } | null>(null);
  useEffect(() => {
    if (!removed) return;
    const t = setTimeout(() => setRemoved(null), 6000);
    return () => clearTimeout(t);
  }, [removed]);
  const removeLine = (key: string) => {
    const at = lines.findIndex((l) => lineKey(l) === key);
    if (at < 0) return;
    setRemoved({ line: lines[at], at });
    setLines((prev) => prev.filter((l) => lineKey(l) !== key));
    setEditingLine(null);
    // On to the line that took its place, so a run of Deletes clears from here down.
    const next = lines[at + 1] ?? lines[at - 1];
    if (next) focusLine(lineKey(next)); else focusSearch();
  };
  const undoRemove = () => {
    if (!removed) return;
    const { line, at } = removed;
    // Unless that batch has gone back on the bill some other way meanwhile.
    setLines((prev) => prev.some((l) => lineKey(l) === lineKey(line))
      ? prev
      : [...prev.slice(0, at), line, ...prev.slice(at)]);
    setRemoved(null);
    focusLine(lineKey(line));
  };

  const loadPrescription = async (visitId = selectedVisitId) => {
    setError(null);
    setLoadWarning('');
    if (!visitId) { setWarning("Choose one of today's OPD patients in the Patient box first."); return; }

    try {
      const visit = await api.get<Visit>(`/api/visits/${visitId}`);

      // A prescription is a handful of lines, so it asks about a handful of
      // medicines. Fetching the entire catalogue with every batch to match
      // them cost 1.7 MB; a few small searches cost a few kilobytes, and the
      // name fallback below still works because the search matches on name.
      const wanted = new Map<string, Product>();
      for (const item of visit.prescription) {
        if (item.productId && !wanted.has(item.productId)) {
          const p = await api.get<Product>(`/api/pharmacy/products/${item.productId}`).catch(() => null);
          if (p) wanted.set(p.id, p);
        }
        if (!item.productId) {
          // Written by hand ("Dolo 650 mg"), not picked from the catalogue: search for it as
          // written, and by its first word too, since the strength is its own field here.
          const firstWord = item.medicineName.trim().split(/\s+/)[0] ?? '';
          for (const term of [item.medicineName, firstWord]) {
            if (!term) continue;
            const found = await api
              .get<Product[]>(`/api/pharmacy/products?term=${encodeURIComponent(term)}&take=10`)
              .catch(() => [] as Product[]);
            for (const p of found) if (!wanted.has(p.id)) wanted.set(p.id, p);
          }
        }
      }
      const catalogue = [...wanted.values()];

      // Name and strength together, the way the doctor writes it: "Dolo 650 mg" is the
      // medicine "Dolo" at strength "650 mg", never its 500 mg sibling.
      const norm = (s: string) => s.toLowerCase().replace(/\s+/g, ' ').trim();
      const byName = (written: string) => {
        const w = norm(written);
        const shown = (p: Product) => norm(medicineDisplayName(p));
        return catalogue.find((p) => shown(p) === w)
          ?? catalogue.find((p) => w.startsWith(`${shown(p)} `) || shown(p).startsWith(`${w} `))
          ?? catalogue.find((p) => p.name.toLowerCase().includes(w));
      };

      const missing: string[] = [];
      const partial: string[] = [];
      let next = lines;

      for (const item of visit.prescription) {
        let product = item.productId ? catalogue.find((p) => p.id === item.productId) : undefined;
        product ??= byName(item.medicineName);

        if (!product) { missing.push(item.medicineName); continue; }

        const wanted = Math.max(1, item.quantity);
        const result = await api.post<{ allocations: Allocation[]; shortfall: number }>('/api/pharmacy/allocate', {
          productId: product.id, units: wanted,
        });

        if (result.allocations.length === 0) { missing.push(`${item.medicineName} (no stock)`); continue; }
        // Say so rather than quietly billing less than the doctor wrote.
        if (result.shortfall > 0) partial.push(`${product.name} (${wanted - result.shortfall} of ${wanted})`);

        const p = product;
        next = [
          ...next.filter((l) => l.productId !== p.id),
          ...result.allocations.map((a) => ({
            productId: p.id, batchId: a.batch.id, productName: medicineDisplayName(p), batchNo: a.batch.batchNo,
            expiryDate: a.batch.expiryDate, hsnCode: p.hsnCode,
            gstRate: gstRegistered ? p.gstRate : 0, schedule: p.schedule,
            available: a.batch.qtyOnHand, unitsPerPack: a.batch.unitsPerPack,
            packLabel: p.packSize, unitName: unitWord(p, 2),
            quantity: a.units, mrp: a.batch.mrp, discountPercent: 0,
            prescribed: wanted,
            dispensingUnit: p.dispensingUnit,
            wholePacksOnly: !p.allowLooseSale && a.batch.unitsPerPack > 1,
          })),
        ];
      }

      setLines(next);
      setCustomerName(visit.patient.name);
      setDoctorName(visit.doctor.name);

      const notes: string[] = [];
      if (missing.length) notes.push(`Not added: ${missing.join(', ')}`);
      if (partial.length) notes.push(`Short: ${partial.join(', ')}`);

      setStatus(
        notes.length === 0
          ? `Loaded ${visit.prescription.length} item(s) from token ${visit.tokenCode}.`
          : `Loaded. ${notes.join('. ')}.`,
      );

      // Spelled out separately from status: an operator who sees an empty
      // bill needs to know it is the stock that is missing, not the
      // prescription.
      setLoadWarning(
        notes.length === 0 ? ''
          : next.length === 0 ? `Nothing could be billed. ${notes.join('. ')}.`
          : `${notes.join('. ')}.`,
      );
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not load the prescription.');
    }
  };

  const billPatientId = customer?.kind === 'visit' ? customer.visit.patientId
    : customer?.kind === 'patient' ? customer.patient.id
    : customer?.kind === 'admitted' ? customer.admission.patientId
    : null;

  /**
   * The patient box's choice. A visit waiting for its medicines loads the prescription
   * straight away; one already billed says so instead, so the same prescription is not
   * billed twice by accident (F6 still loads it on purpose).
   */
  const chooseCustomer = (c: CounterCustomer | null) => {
    setCustomer(c);
    setWarning('');
    setLoadWarning('');
    setChargeToIp(c?.kind === 'admitted');
    if (!c) { setCustomerName('Guest'); setDoctorName(''); return; }

    if (c.kind === 'visit') { setCustomerName(c.visit.patientName); setDoctorName(c.visit.doctorName); }
    else if (c.kind === 'patient') { setCustomerName(c.patient.name); if (c.visit) setDoctorName(c.visit.doctorName); }
    else if (c.kind === 'admitted') { setCustomerName(c.admission.patientName); setDoctorName(c.admission.doctorName); }
    else setCustomerName(c.name);

    const visit = c.kind === 'visit' ? c.visit : c.kind === 'patient' ? c.visit : null;
    if (visit && awaitingPharmacy(visit)) void loadPrescription(visit.visitId);
    else if (visit?.billedNo) setStatus(`Token ${visit.tokenCode} was already billed on ${visit.billedNo}. Load the prescription (F6) only to bill it again.`);
    else if (visit) setStatus(`Token ${visit.tokenCode} has no prescription yet. Add the medicines below.`);
    setTimeout(focusSearch, 0);
  };
  const admission = useActiveAdmission(billPatientId);
  const onIpBill = chargeToIp && admission !== null && !admission.hasFinalBill;

  // The concession is in rupees off the whole bill, spread over the lines by value the
  // way the server spreads it, so GST on each line is on what was charged.
  const concessionValue = Number(concession) || 0;
  const grossTotal = useMemo(() => lines.reduce((s, l) => s + gross(l.mrp, l.unitsPerPack, l.quantity), 0), [lines]);
  const totals = useMemo(() => {
    const shares = spreadConcession(concessionValue, lines.map((l) => gross(l.mrp, l.unitsPerPack, l.quantity)));
    return billAmounts(lines.map((l, i) => concessionValue > 0
      ? lineAmountsWithDiscount(l.mrp, l.unitsPerPack, l.quantity, shares[i], l.gstRate)
      : lineAmounts(l.mrp, l.unitsPerPack, l.quantity, l.discountPercent, l.gstRate)));
  }, [lines, concessionValue]);

  const newBill = () => {
    setLines([]);
    setEditingLine(null);
    setRemoved(null);
    setSearch('');
    setQuantity(1);
    setCustomerName('Guest');
    setDoctorName('');
    setTransactionNo('');
    setSelected(null);
    setBatchFor(null);
    setCustomer(null);
    setLoadWarning('');
    setChargeToIp(false);
    setConcession('0');
    setConcessionReason('');
    setWarning('');
  };

  const completeSale = async (print: boolean) => {
    setError(null);
    setWarning('');

    if (lines.length === 0) { setWarning('Add at least one medicine to the bill.'); return; }

    // The H1 register is a statutory record kept for three years, and the
    // prescriber is the whole point of it. Recording the sale without one
    // leaves a hole in a book an inspector can ask to see.
    const h1 = [...new Set(lines.filter((l) => l.schedule === 'H1').map((l) => l.productName))];
    if (h1.length > 0 && !doctorName.trim()) {
      setWarning(
        `${h1.join(', ')} is Schedule H1. Enter the prescribing doctor's name before saving — ` +
        `it goes in the H1 register, which has to be kept for three years.`,
      );
      return;
    }

    setSaving(true);
    try {
      const sale = await api.post<Sale>('/api/pharmacy/sales', {
        sale: {
          billDate: new Date().toISOString().slice(0, 19),
          patientId: billPatientId,
          visitId: selectedVisitId || null,
          customerName: customerName.trim() || 'Guest',
          doctorName: doctorName.trim() || null,
          paymentMode,
          transactionNo: transactionNo.trim() || null,
          isTaxInvoice: gstRegistered,
          chargeToIp: onIpBill,
        },
        lines: lines.map((l) => ({
          productId: l.productId, batchId: l.batchId, productName: l.productName,
          batchNo: l.batchNo, expiryDate: l.expiryDate, hsnCode: l.hsnCode,
          quantity: l.quantity, unitsPerPack: l.unitsPerPack, packLabel: l.packLabel,
          mrp: l.mrp, discountPercent: l.discountPercent, gstRate: l.gstRate, schedule: l.schedule,
        })),
        concession: concessionValue,
        concessionReason: concessionValue > 0 ? concessionReason.trim() : null,
      });

      // The bill is saved and the screen cleared for the next one; the popup says which bill
      // it was and offers the print. The cursor goes to the patient box when it is closed.
      setStatus('');
      setFlash('');
      setSaved({
        billNo: sale.billNo,
        amount: sale.netAmount,
        paidBy: paidByLabel(sale.paymentMode, !!sale.admissionId),
        customer: sale.customerName && sale.customerName !== 'Guest' ? sale.customerName : undefined,
        printPath: `/api/print/bill/${sale.id}`,
        printed: print,
        whatsApp: sale.patientId ? { kind: 'PharmacyBill', id: sale.id } : undefined,
      });
      newBill();
      reloadVisits();

      if (print) {
        try {
          await openPdf(`/api/print/bill/${sale.id}`);
        } catch {
          // The bill is saved and numbered; a blocked pop-up must not read
          // as a failed sale. Print again from the popup, or from the patient's record.
        }
      }
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not save the bill.');
    } finally {
      setSaving(false);
    }
  };

  const showTransactionNo = !onIpBill && (paymentMode === 'Upi' || paymentMode === 'Card');

  // One list, used by both the arrow keys and the markup. Deriving it twice
  // is how the highlighted row and the row Enter picks drift apart.
  const visibleMatches = useMemo(() => {
    if (selected || !search.trim() || !listOpen) return [];

    // Cheapest first, as the counter asked.
    //
    // The twelve are taken *before* the sort, not after: which rows are
    // candidates has to follow what was typed, the way it always has. Sorting
    // the whole result and then cutting would quietly drop a dear medicine off
    // the end of a long list, and "it is not in the list" is a worse failure
    // at a counter than "it is further down".
    //
    // Nothing sellable prices at zero, and zero would otherwise make every
    // empty shelf look like the best offer going, so those sort to the bottom.
    return matches.slice(0, 12).sort((a, b) => {
      const pa = counterUnitPrice(a);
      const pb = counterUnitPrice(b);
      if ((pa > 0) !== (pb > 0)) return pa > 0 ? -1 : 1;
      if (pa !== pb) return pa - pb;
      return a.name.localeCompare(b.name);
    });
  }, [selected, search, matches, listOpen]);

  const focusSearch = () => {
    searchRef.current?.focus();
    searchRef.current?.select();
  };

  /** To the patient box - once the chip, if one was showing, has given way to it (an effect,
   * so it runs after React has put the box back on the screen). */
  const [patientFocus, setPatientFocus] = useState(1);
  const focusPatient = () => setPatientFocus((n) => n + 1);
  useEffect(() => { patientRef.current?.focus(); }, [patientFocus]);

  // Same keys as the OPD queue wherever the meaning is the same: F2 starts a
  // new one, F4 takes the money, F8 finishes. A pharmacist who has learnt
  // the queue already knows three of these.
  const G = 'Pharmacy counter';
  useHotkey('f2', 'Start a new bill', G, () => { newBill(); focusPatient(); });
  useHotkey('f9', 'Find or change the patient', G, () => {
    if (customer) chooseCustomer(null);
    focusPatient();
  }, { whileTyping: true });
  useHotkey('f3', 'Find a medicine', G, focusSearch, { whileTyping: true });
  // Load, save and print work from inside the boxes too: choosing a patient leaves the
  // cursor in the medicine box with the prescription already on the bill, and these keys
  // type nothing there.
  useHotkey('f6', 'Load an OPD prescription', G, () => {
    if (selectedVisitId) void loadPrescription();
  }, { whileTyping: true });
  // whileTyping for the same reason as F10 below: choosing a medicine with
  // Enter leaves the cursor in the search box, so without it this key worked
  // only when the medicine had been picked with the mouse.
  useHotkey('f7', 'Quick stock for this medicine', G, () => {
    if (selected) setQuickStockFor(selected);
  }, { whileTyping: true });
  // Only when there is a choice to make. Bound with a `when` so that on the
  // ordinary single-batch medicine the key is never claimed at all.
  // whileTyping, like save and load: choosing a medicine with Enter leaves the
  // cursor in the search box, and a key that is ignored exactly where the
  // keyboard flow leaves you is a key nobody can reach. It types nothing there.
  useHotkey('f10', 'Choose which batch to sell from', G, () => {
    setChoosingBatch(true);
  }, { whileTyping: true, when: () => !!selected && sellableBatches(selected).length > 1 });
  useHotkey('f4', 'Save the bill', G, () => {
    if (!saving && lines.length > 0) void completeSale(false);
  }, { whileTyping: true });
  useHotkey('f8', 'Save and print', G, () => {
    if (!saving && lines.length > 0) void completeSale(true);
  }, { whileTyping: true });

  // Arrowing the result list. Live only while the search box has focus and
  // there is a list to walk, so the quantity box beside it keeps its own
  // up and down.
  const searchHasFocus = () => document.activeElement === searchRef.current;
  const walking = () => searchHasFocus() && visibleMatches.length > 0;

  useHotkey('arrowdown', 'Next match', G, () => {
    setHighlight((i) => (i + 1) % visibleMatches.length);
  }, { whileTyping: true, when: walking });

  useHotkey('arrowup', 'Previous match', G, () => {
    setHighlight((i) => (i <= 0 ? visibleMatches.length - 1 : i - 1));
  }, { whileTyping: true, when: walking });

  // Only claims Enter once a match is actually highlighted; otherwise the
  // form submits as it always did and the line is added.
  useHotkey('enter', 'Choose the highlighted match', G, () => {
    const product = visibleMatches[highlight];
    if (product) pick(product);
  }, { whileTyping: true, when: () => walking() && highlight >= 0 });

  return (
    <div className="page wide">
      <div className="page-head">
        <div>
          <h1>Pharmacy Counter</h1>
          <p className="hint">
            {lines.length === 0 ? 'No items on this bill' : `${lines.length} item(s) · ₹${totals.net.toFixed(2)}`}
            {!gstRegistered && ' · not GST registered, so this prints as a plain invoice'}
          </p>
        </div>
        <div className="inline-form">
          <button type="button" className="ghost" onClick={() => { newBill(); focusPatient(); }}>New bill</button>
        </div>
      </div>

      <section className="card counter-patient-card">
        <div className="entry-row">
          <CounterPatientBox
            visits={counterVisits}
            admitted={linkedBilling ? admitted : []}
            chosen={customer}
            onChoose={(c) => { chooseCustomer(c); if (!c) focusPatient(); }}
            onOpen={reloadVisits}
            inputRef={patientRef}
          />
          <button
            type="button"
            className="ghost"
            disabled={!selectedVisitId}
            title={selectedVisitId ? 'Add the medicines the doctor wrote on this visit' : "Choose one of today's OPD patients first"}
            onClick={() => void loadPrescription()}
          >
            Load prescription <span className="kbd">{describeCombo('f6')}</span>
          </button>
        </div>
      </section>

      {error && <p className="auth-error">{error}</p>}
      {warning && <p className="hint warn">{warning}</p>}
      {loadWarning && <p className="hint warn">{loadWarning}</p>}
      {status && <p className="hint status-line">{status}</p>}
      {flash && <p className="hint status-line" role="status">{flash}</p>}

      <section className="card counter-medicine-card">
        <h2>Add a medicine</h2>
        <form className="entry-row" onSubmit={addLine}>
          <div className="field grow">
            <label className="field-label" htmlFor="counter-medicine">
              Medicine <span className="field-note">F3 · type, then choose from the list (↑ ↓ Enter or click)</span>
            </label>
            <div className="patient-picker">
              {/* Once chosen, the box says exactly what was chosen - name, strength and pack -
                  rather than the few letters typed to find it. Typing again starts a new search. */}
              <input
                id="counter-medicine"
                ref={searchRef}
                placeholder="Type a medicine name"
                autoComplete="off"
                value={selected ? [medicineDisplayName(selected), selected.packSize ? `(${selected.packSize})` : ''].filter(Boolean).join(' ') : search}
                onChange={(e) => {
                  // A new search starts with nothing chosen and nothing highlighted.
                  setSearch(e.target.value); setSelected(null); setBatchFor(null); setFlash('');
                  setHighlight(-1); setListOpen(true);
                }}
                onFocus={() => { if (!selected) setListOpen(true); }}
                onBlur={() => setTimeout(() => setListOpen(false), 150)}
              />
              {visibleMatches.length > 0 && (
                <ul className="picker-results counter-medicine-list" role="listbox">
                  {visibleMatches.map((p, i) => {
                    const next = sellableBatches(p)[0];
                    const price = next && next.mrp > 0 ? describePrice(next.mrp, next.unitsPerPack, p.dispensingUnit) : null;
                    const prices = sellablePrices(p).length;
                    const detail = [
                      p.genericName, p.manufacturer,
                      p.stockOnHand > 0 ? `${p.stockOnHand} ${unitWord(p, p.stockOnHand)} left` : 'out of stock',
                      prices > 1 ? `${prices} prices` : null,
                      p.schedule !== 'None' ? `Schedule ${p.schedule}` : null,
                      p.rackLocation ? `rack ${p.rackLocation}` : null,
                    ].filter(Boolean).join(' · ');
                    return (
                      <li key={p.id}>
                        <button
                          type="button"
                          role="option"
                          aria-selected={i === highlight}
                          className={[i === highlight ? 'active-match' : '', p.stockOnHand > 0 ? '' : 'med-out'].filter(Boolean).join(' ') || undefined}
                          onMouseEnter={() => setHighlight(i)}
                          onMouseDown={(e) => e.preventDefault()}
                          onClick={() => pick(p)}
                        >
                          {/* Strength in bold: it is what tells five Cetirizine rows apart,
                              and the wrong one is a wrong dose rather than a wrong price. */}
                          <span className="med-option">
                            <span className="med-option-name">
                              {p.name}{p.strength && <strong> {p.strength}</strong>}
                              {p.packSize && <span className="hint"> ({p.packSize})</span>}
                            </span>
                            <span className="med-option-price">
                              {price ? price.pack : 'no price'}
                              {price?.each && <span className="med-option-each">{price.each}</span>}
                            </span>
                            <span className="med-option-detail">{detail}</span>
                          </span>
                        </button>
                      </li>
                    );
                  })}
                </ul>
              )}
            </div>
          </div>
          <label className="field qty">
            <span className="field-label">Qty</span>
            <input
              ref={qtyRef}
              type="number"
              min="1"
              inputMode="numeric"
              value={quantity}
              onChange={(e) => setQuantity(Number(e.target.value) || 0)}
            />
          </label>
          {/* The unit sits beside the number because "9" on its own is what
              turned nine tablets into nine strips. */}
          <label className="field unit">
            <span className="field-label">Unit</span>
            <select
              value={quantityUnit}
              onChange={(e) => {
                setQuantityUnit(e.target.value);
                if (selected) rememberedUnit.current[selected.id] = e.target.value;
              }}
              disabled={!selected}
            >
              {quantityUnits.map((u) => <option key={u} value={u}>{u}</option>)}
            </select>
          </label>
          <button type="submit" className="primary" disabled={!selected}>Add to bill</button>
          <button
            type="button"
            className="ghost"
            disabled={!selected}
            onClick={() => selected && setQuickStockFor(selected)}
          >
            Quick stock
          </button>
          {/* Only where there is more than one batch to choose between -
              otherwise it is a button that can only confirm what is already
              happening. */}
          {selected && sellableBatches(selected).length > 1 && (
            <button type="button" className="ghost" onClick={() => setChoosingBatch(true)}>
              Choose batch <span className="kbd">{describeCombo('f10')}</span>
            </button>
          )}
        </form>

        {selectedSummary && <p className="hint">{selectedSummary}</p>}
      </section>

      <section className="card">
        <h2>Bill</h2>
        <table>
          <thead>
            <tr>
              <th>Medicine</th><th>Batch</th><th>Expiry</th><th className="num">Qty</th><th className="num">MRP</th><th className="num">Amount</th>
            </tr>
          </thead>
          {/* The rows only show what is being sold. Click one - or ↑ ↓ to it and Enter - for a
              popup that changes the quantity or takes it off; Delete removes it straight away. */}
          <tbody ref={billRef}>
            {lines.map((l, i) => {
              const key = lineKey(l);
              const amount = lineAmounts(l.mrp, l.unitsPerPack, l.quantity, l.discountPercent, l.gstRate).net;
              const price = describePrice(l.mrp, l.unitsPerPack, l.dispensingUnit);
              // Said once per medicine, on its first line, even when it comes from two batches.
              const firstOfMedicine = lines.findIndex((x) => x.productId === l.productId) === i;
              const takenOfMedicine = lines.filter((x) => x.productId === l.productId).reduce((s, x) => s + x.quantity, 0);
              return (
                <tr
                  key={key}
                  data-line={key}
                  tabIndex={0}
                  className={editingLine === key ? 'bill-line selected-row' : 'bill-line'}
                  title="Click to change the quantity or remove"
                  onClick={() => setEditingLine(key)}
                  onKeyDown={(e) => {
                    if (e.target !== e.currentTarget) return;
                    switch (e.key) {
                      case 'Enter': case ' ': e.preventDefault(); setEditingLine(key); break;
                      case 'ArrowUp': e.preventDefault(); moveLine(key, -1); break;
                      case 'ArrowDown': e.preventDefault(); moveLine(key, 1); break;
                      case 'Delete': e.preventDefault(); removeLine(key); break;
                    }
                  }}
                >
                  <td>
                    {l.productName}
                    {l.schedule === 'H1' && <span className="hint"> · Schedule H1</span>}
                    {firstOfMedicine && l.prescribed !== undefined && (
                      <div className={takenOfMedicine < l.prescribed ? 'hint warn' : 'hint'}>
                        {l.prescribed} {l.unitName} prescribed
                        {takenOfMedicine < l.prescribed && ` · ${takenOfMedicine} taken`}
                      </div>
                    )}
                  </td>
                  <td>{l.batchNo}</td>
                  <td>{new Date(l.expiryDate).toLocaleDateString(undefined, { month: '2-digit', year: '2-digit' })}</td>
                  <td className="num">
                    <strong>{l.quantity}</strong>
                    {l.unitsPerPack > 1 && (
                      <div className="hint">{describePacks(l.quantity, l.unitsPerPack, l.packLabel, l.unitName)}</div>
                    )}
                  </td>
                  {/* The pack price is what is printed on the strip; the price of one is what
                      explains the amount beside it. */}
                  <td className="num bill-mrp">
                    <div>{price.pack}</div>
                    {price.each && <div className="hint">{price.each}</div>}
                  </td>
                  <td className="num"><strong>{amount.toFixed(2)}</strong></td>
                </tr>
              );
            })}
            {lines.length === 0 && <tr><td colSpan={6}>Nothing on the bill yet.</td></tr>}
          </tbody>
        </table>
        {lines.length > 0 && (
          <p className="hint">Click a line to change its quantity or remove it · ↑ ↓ Enter · Delete removes</p>
        )}

        {removed && (
          <p className="hint status-line bill-undo" role="status">
            Removed {removed.line.productName} ({removed.line.quantity}).{' '}
            <button type="button" className="ghost" onClick={undoRemove}>Undo</button>
          </p>
        )}

        {lines.length > 0 && (
          <div className="totals">
            <div><span>Gross</span><span>{totals.gross.toFixed(2)}</span></div>
            <ConcessionFields
              bill="Pharmacy"
              billAmount={grossTotal}
              amount={concession}
              reason={concessionReason}
              onAmount={setConcession}
              onReason={setConcessionReason}
            />
            {gstRegistered && (
              <>
                <div><span>Taxable</span><span>{totals.taxable.toFixed(2)}</span></div>
                <div><span>CGST</span><span>{totals.cgst.toFixed(2)}</span></div>
                <div><span>SGST</span><span>{totals.sgst.toFixed(2)}</span></div>
              </>
            )}
            {totals.roundOff !== 0 && (
              <div><span>Round off</span><span>{totals.roundOff > 0 ? '+' : ''}{totals.roundOff.toFixed(2)}</span></div>
            )}
            <div className="net"><span>Net payable</span><span>₹{totals.net.toFixed(2)}</span></div>
          </div>
        )}
      </section>

      <section className="card">
        <h2>Payment</h2>
        <ChargeToIp admission={admission} checked={chargeToIp} onChange={setChargeToIp} />
        <div className="entry-row">
          <label className="field grow">
            <span className="field-label">Customer</span>
            <input
              placeholder="Customer name"
              value={customerName}
              readOnly={Boolean(customer && customer.kind !== 'walkIn')}
              title={customer && customer.kind !== 'walkIn' ? 'From the patient chosen above - F9 to change' : undefined}
              onChange={(e) => {
                setCustomerName(e.target.value);
                if (customer?.kind === 'walkIn') setCustomer({ kind: 'walkIn', name: e.target.value });
              }}
            />
          </label>
          <label className="field grow">
            <span className="field-label">Prescribing doctor</span>
            <input value={doctorName} onChange={(e) => setDoctorName(e.target.value)} />
          </label>
          {!onIpBill && (
            <label className="field mode">
              <span className="field-label">Payment</span>
              <select value={paymentMode} onChange={(e) => setPaymentMode(e.target.value as PaymentMode)}>
                <option value="Cash">Cash</option>
                <option value="Upi">UPI</option>
                <option value="Card">Card</option>
              </select>
            </label>
          )}
          {showTransactionNo && (
            <label className="field">
              <span className="field-label">Transaction / ref no.</span>
              <input value={transactionNo} onChange={(e) => setTransactionNo(e.target.value)} />
            </label>
          )}
          <button type="button" className="primary" onClick={() => completeSale(false)} disabled={saving || lines.length === 0}>
            {saving ? 'Saving…' : <>Save bill <span className="kbd">{describeCombo('f4')}</span></>}
          </button>
          <button type="button" onClick={() => completeSale(true)} disabled={saving || lines.length === 0}>
            Save &amp; print <span className="kbd">{describeCombo('f8')}</span>
          </button>
          {/* Clear empties this bill and stays here; New bill at the top does
              the same and then puts the cursor in the patient box. */}
          <ClearAndCancel onClear={newBill} onCancel={() => navigate(-1)} busy={saving} />
        </div>
      </section>

      <ShortcutHints keys={[['f2', 'new bill'], ['f9', 'patient'], ['f3', 'find medicine'], ['arrowup arrowdown enter', 'choose'], ['f6', 'load prescription'], ['f7', 'quick stock'], ['f10', 'choose batch'], ['f4', 'save'], ['f8', 'save & print']]} />

      {saved && (
        <BillSavedDialog
          bill={saved}
          onNewBill={() => { setSaved(null); newBill(); setTimeout(focusPatient, 0); }}
          onClose={() => setSaved(null)}
        />
      )}

      {editingRow && (
        <BillLineDialog
          key={lineKey(editingRow)}
          row={editingRow}
          onOtherLines={lines
            .filter((l) => l.productId === editingRow.productId && lineKey(l) !== lineKey(editingRow))
            .reduce((s, l) => s + l.quantity, 0)}
          onApply={(q) => changeQuantity(lineKey(editingRow), q)}
          onRemove={() => removeLine(lineKey(editingRow))}
          onClose={() => { setEditingLine(null); focusLine(lineKey(editingRow)); }}
        />
      )}

      {choosingBatch && selected && (
        <ChooseBatchDialog
          product={selected}
          chosen={batchFor}
          forAdding={addAfterChoosing}
          onClose={() => { setChoosingBatch(false); setAddAfterChoosing(false); }}
          onChoose={(batchId) => {
            setBatchFor(batchId);
            // Opened by Add to bill: the operator has answered the only
            // question that was holding the line up, so put it on the bill.
            if (addAfterChoosing) { setAddAfterChoosing(false); void commitAdd(selected, batchId); }
          }}
        />
      )}

      {quickStockFor && (
        <QuickStockDialog
          product={quickStockFor}
          onClose={() => setQuickStockFor(null)}
          onAdded={async (message) => {
            setQuickStockFor(null);
            // The medicine itself, fresh, by id - the box now shows its full name, which
            // is not a search term that finds it again.
            const again = await api.get<Product>(`/api/pharmacy/products/${quickStockFor.id}`).catch(() => null);
            if (again) pick(again);
            setFlash(message);
          }}
        />
      )}
    </div>
  );
}
