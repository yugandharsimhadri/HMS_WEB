import { useGeneralSettings } from '../settings/SettingsContext';
import { useEffect, useMemo, useRef, useState, type CSSProperties } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { api, ApiError, openPdf } from '../api/client';
import type { CatalogueEntry, ClinicalHistory, HistoryVisit, RxForm, Visit } from '../api/types';
import { useAuth } from '../auth/AuthContext';
import { HistoryBanner, PatientHistoryPanel } from '../clinical/PatientHistoryPanel';
import { describePacks } from '../clinical/doseMath';
import {
  DAY_CHOICES, INSTRUCTION_CHOICES, RX_FORMS, RX_FORM_ORDER, ageInYears, amount, entryDefaults, formForAge,
  formFromName, guessForm, optionLabel, optionsWith, quantityFor, readSlots, writeLine, type Slots,
} from '../clinical/rxForms';
import { medicineDisplayName } from '../pharmacy/packing';
import { ShortcutHints } from '../shell/ShortcutHints';
import { WhatsAppSendButton } from '../shell/WhatsAppSendButton';
import { useHotkey } from '../shell/hotkeys';
import { ClearAndCancel } from '../shell/ClearAndCancel';

interface RxLine {
  /**
   * Identity for React's list reconciliation, not something the server sees.
   *
   * The rows were keyed by array index. Every cell is read-only today, so
   * removing one still rendered correctly — but the moment a cell becomes
   * editable, deleting a line hands its state to the line that moves up into
   * its place, and a dose lands against the wrong medicine. On a prescription
   * that is not a bug worth waiting for.
   */
  key: string;
  productId: string | null;
  medicine: string;
  dosage: string;
  frequency: string;
  days: number;
  quantity: number;
  instructions: string | null;
  unitsPerPack: number;
  packLabel: string | null;
  /** Tablet, syrup, vaccine... null on a line saved before it was recorded. */
  form: RxForm | null;
}

interface TestLine {
  testId: string | null;
  testName: string;
}

interface DiagnosticTest {
  id: string;
  name: string;
  category: string;
}

export function ConsultationPage() {
  const { visitId = '' } = useParams();
  const navigate = useNavigate();

  const [visit, setVisit] = useState<Visit | null>(null);
  // The patient's past, beside the consultation - Doctor and Admin only, as the API decides.
  const { session } = useAuth();
  const seesHistory = session?.role === 'Doctor' || session?.role === 'Admin';
  const [history, setHistory] = useState<ClinicalHistory | null>(null);
  const [products, setProducts] = useState<CatalogueEntry[]>([]);
  const [tests, setTests] = useState<DiagnosticTest[]>([]);
  // From the shared settings rather than a fetch of its own. It decides only
  // whether the test box offers the catalogue or takes free text, and the
  // provider already knows.
  const diagnosticsEnabled = useGeneralSettings()?.diagnosticsEnabled ?? false;
  const inpatientEnabled = useGeneralSettings()?.inpatientEnabled ?? false;

  const [complaint, setComplaint] = useState('');
  const [diagnosis, setDiagnosis] = useState('');
  const [notes, setNotes] = useState('');
  const [caseNotes, setCaseNotes] = useState('');
  const [weight, setWeight] = useState('');
  const [bloodPressure, setBloodPressure] = useState('');
  const [temperature, setTemperature] = useState('');
  const [height, setHeight] = useState('');
  const [heartRate, setHeartRate] = useState('');
  const [spo2, setSpo2] = useState('');
  const [fee, setFee] = useState('');
  const [followUpOn, setFollowUpOn] = useState('');

  const [lines, setLines] = useState<RxLine[]>([]);
  /** The prescription and tests the visit opened with, for Clear. */
  const pristine = useRef<{ lines: RxLine[]; tests: TestLine[] }>({ lines: [], tests: [] });
  const [requestedTests, setRequestedTests] = useState<TestLine[]>([]);

  // ── The medicine entry row ────────────────────────────────────────────
  const [medicineSearch, setMedicineSearch] = useState('');
  const [pickedMedicine, setPickedMedicine] = useState<CatalogueEntry | null>(null);
  /** The medicine box was typed in since the last pick - only then does the list of matches open. */
  const [searchTyped, setSearchTyped] = useState(false);
  // What kind of medicine, and how much at each time of day. The kind decides
  // what the three boxes offer; the dose, days and quantity follow from them,
  // filled in for the patient's age so that most lines need only a medicine.
  const [form, setForm] = useState<RxForm>('Tablet');
  const [slots, setSlots] = useState<Slots>(['0', '0', '0']);
  const [dosage, setDosage] = useState('');
  const [days, setDays] = useState(0);
  const [quantity, setQuantity] = useState(0);
  const [instructions, setInstructions] = useState('');
  /** The line being changed through the row above the table, or null when adding. */
  const [editingKey, setEditingKey] = useState<string | null>(null);
  /** The days given on the last line added: the next medicine usually runs as long. */
  const lastDays = useRef(0);

  const [testSearch, setTestSearch] = useState('');
  const [pickedTest, setPickedTest] = useState<DiagnosticTest | null>(null);

  const [status, setStatus] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  /** The visit and its saved prescription are both in the form - the moment the "unsaved" baseline is taken. */
  const [loaded, setLoaded] = useState(false);
  /** The form as last read from or written to the server. A ref rather than
   *  state: nothing on screen shows it, it is only compared when leaving, and
   *  as state it re-rendered the whole screen each time it was set. */
  const savedSnapshot = useRef<string | null>(null);


  useEffect(() => {
    void (async () => {
      try {
        const v = await api.get<Visit>(`/api/visits/${visitId}`);
        setVisit(v);
        if (seesHistory) {
          // Optional: the consultation works without it.
          void api.get<ClinicalHistory>(`/api/visits/${visitId}/history`).then(setHistory).catch(() => setHistory(null));
        }
        setComplaint(v.complaint ?? '');
        setDiagnosis(v.diagnosis ?? '');
        setNotes(v.notes ?? '');
        setCaseNotes(v.caseNotes ?? '');
        setWeight(v.weightKg?.toString() ?? '');
        setBloodPressure(v.bloodPressure ?? '');
        setTemperature(v.temperatureF?.toString() ?? '');
        setHeight(v.heightCm?.toString() ?? '');
        setHeartRate(v.heartRateBpm?.toString() ?? '');
        setSpo2(v.spo2Percent?.toString() ?? '');
        setFee(String(v.fee));
        setFollowUpOn(v.followUpOn ? v.followUpOn.slice(0, 10) : '');

        // The lean catalogue: names and prices, no batch history. This
        // screen only picks medicines by name, and the full product list
        // shipped every batch of every product — 1.7 MB to fill a dropdown.
        const catalogue = await api.get<CatalogueEntry[]>('/api/pharmacy/catalogue');
        setProducts(catalogue);

        const loadedLines = v.prescription.map((p) => {
            const product = p.productId ? catalogue.find((c) => c.id === p.productId) : undefined;
            return {
              key: crypto.randomUUID(),
              productId: p.productId,
              medicine: p.medicineName,
              dosage: p.dosage ?? '',
              frequency: p.frequency ?? '',
              days: p.days,
              quantity: p.quantity,
              instructions: p.instructions,
              unitsPerPack: product?.unitsPerPack ?? 1,
              packLabel: product?.packSize ?? null,
              form: p.form ?? null,
            };
        });
        const loadedTests = v.diagnosticRequests.map((r) => ({ testId: r.testId, testName: r.testName }));
        setLines(loadedLines);
        setRequestedTests(loadedTests);
        setLoaded(true);

        // What was on the visit when it opened, for Clear to put back. The
        // rows carry generated keys, so they cannot simply be rebuilt.
        pristine.current = { lines: loadedLines, tests: loadedTests };

        // The row opens ready for this patient: a syrup by age for a child, a tablet otherwise.
        const years = ageInYears(v.patient);
        const start = formForAge(years);
        const d = entryDefaults(start, years, 0, null);
        setForm(start);
        setSlots(d.slots);
        setDays(d.days);
        setDosage(d.dosage);
        setQuantity(d.quantity);

      } catch (err) {
        setError(err instanceof ApiError ? err.message : 'Could not load the consultation.');
      }
    })();
  }, [visitId, seesHistory]);

  /**
   * Everything typed since the consultation opened, undone: the notes and
   * vitals go back to what was saved on the visit, and the prescription to
   * the medicines it already had. Nothing is written, so a Clear by mistake
   * costs only what had not been saved anyway.
   */
  const clearConsultation = () => {
    const v = visit;
    if (!v) return;
    setComplaint(v.complaint ?? '');
    setDiagnosis(v.diagnosis ?? '');
    setNotes(v.notes ?? '');
    setCaseNotes(v.caseNotes ?? '');
    setWeight(v.weightKg?.toString() ?? '');
    setBloodPressure(v.bloodPressure ?? '');
    setTemperature(v.temperatureF?.toString() ?? '');
    setHeight(v.heightCm?.toString() ?? '');
    setHeartRate(v.heartRateBpm?.toString() ?? '');
    setSpo2(v.spo2Percent?.toString() ?? '');
    setFee(String(v.fee));
    setFollowUpOn(v.followUpOn ? v.followUpOn.slice(0, 10) : '');
    setLines(pristine.current.lines.map((l) => ({ ...l, key: crypto.randomUUID() })));
    setRequestedTests([...pristine.current.tests]);
    clearEntryRow();
    setError(null);
  };

  /** Copies an earlier visit's medicines into today's prescription, skipping any already on it. */
  const repeatPrescription = (from: HistoryVisit) => {
    const has = (productId: string | null, name: string) => lines.some((l) =>
      (productId && l.productId === productId) || l.medicine.toLowerCase() === name.toLowerCase());
    const added: RxLine[] = from.prescription
      .filter((p) => !has(p.productId, p.medicineName))
      .map((p) => {
        const product = p.productId ? products.find((c) => c.id === p.productId) : undefined;
        return {
          key: crypto.randomUUID(),
          productId: p.productId,
          medicine: p.medicineName,
          dosage: p.dosage ?? '',
          frequency: p.frequency ?? '',
          days: p.days,
          quantity: p.quantity,
          instructions: p.instructions,
          unitsPerPack: product?.unitsPerPack ?? 1,
          packLabel: product?.packSize ?? null,
          form: p.form ?? null,
        };
      });
    setLines((current) => [...current, ...added]);
    const when = new Date(from.scheduledOn).toLocaleDateString('en-GB', { day: '2-digit', month: 'short' });
    setStatus(added.length === 0
      ? `Everything from the ${when} prescription is already on today's.`
      : `${added.length} medicine(s) copied from the ${when} prescription. Check the doses, then save.`);
  };

  // The test catalogue, in its own effect keyed on the module flag.
  //
  // It used to sit inside the visit load, which read the flag from a fetch of
  // its own. Now the flag arrives from the shared settings provider — a tick
  // or two later than the first render — so loading the catalogue in the
  // visit effect would have run once, while the flag was still false, and
  // never again. Keyed on the flag, it runs when the answer is actually
  // known.
  useEffect(() => {
    if (!diagnosticsEnabled) return;
    void api
      .get<DiagnosticTest[]>('/api/diagnostics/tests?activeOnly=true')
      .then(setTests)
      .catch(() => {
        // The module is on but the catalogue would not load. Free text still
        // works, which is what the desktop falls back to as well, so this is
        // a degraded box rather than a broken screen.
      });
  }, [diagnosticsEnabled]);

  // The form as it was last read from or written to the server — cheaper and
  // harder to get wrong than a dirty flag on every field.
  const snapshot = useMemo(
    () =>
      JSON.stringify([
        complaint, diagnosis, notes, caseNotes, weight, bloodPressure, temperature,
        height, heartRate, spo2, fee, followUpOn,
        lines.map((l) => [l.medicine, l.dosage, l.frequency, l.days, l.quantity, l.instructions, l.form]),
        requestedTests.map((t) => t.testName),
      ]),
    [complaint, diagnosis, notes, caseNotes, weight, bloodPressure, temperature, height,
     heartRate, spo2, fee, followUpOn, lines, requestedTests],
  );

  useEffect(() => {
    // Only seeds the baseline once, after the whole load. Seeded on the visit alone it was
    // taken before the saved prescription arrived (that waits for the catalogue), so a visit
    // with medicines read as edited the moment it opened and Close always asked.
    if (loaded && savedSnapshot.current === null) savedSnapshot.current = snapshot;
  }, [loaded, snapshot]);

  const years = visit ? ageInYears(visit.patient) : null;
  const spec = RX_FORMS[form];

  // What the course comes to, in the units the pharmacy hands over: tablets in
  // strips, syrup in ml over the days.
  const courseHint = useMemo(() => {
    if (form === 'Vaccine') return 'Given once - prints without frequency, days or quantity.';
    const perDay = slots.reduce((sum, s) => sum + amount(s), 0);
    if (form === 'Syrup' && perDay > 0 && days > 0) return `${+(perDay * days).toFixed(1)} ml over ${days} day(s) · ${quantity} bottle(s)`;
    const perPack = pickedMedicine?.unitsPerPack ?? 1;
    if (RX_FORMS[form].measure === 'count' && quantity > 0) {
      return perPack > 1 ? `${quantity} units · ${describePacks(quantity, perPack, pickedMedicine?.packSize)}` : `${quantity} units`;
    }
    return '';
  }, [form, slots, days, quantity, pickedMedicine]);

  /**
   * Fills the row for a kind of medicine: its usual times of day for this
   * patient, the days, the dose and the quantity - all still editable.
   */
  const startForm = (next: RxForm, product: CatalogueEntry | null) => {
    const d = entryDefaults(next, years, lastDays.current, product);
    setForm(next);
    setSlots(d.slots);
    setDays(d.days);
    setDosage(d.dosage);
    setQuantity(d.quantity);
  };

  /**
   * The dose and quantity follow the times of day and the days. Called from the
   * boxes that change them rather than from an effect watching them, so Qty is
   * never a render behind - and Add cannot take a quantity for the last course.
   */
  const followCourse = (nextSlots: Slots, forDays: number) => {
    setDosage(writeLine(form, nextSlots).dosage);
    const q = quantityFor(form, nextSlots, forDays, pickedMedicine);
    if (q !== null) setQuantity(q);
  };

  const setSlot = (i: number, value: string) => {
    const next = [...slots] as Slots;
    next[i] = value;
    setSlots(next);
    followCourse(next, days);
  };

  const matches = useMemo(() => {
    const term = medicineSearch.trim().toLowerCase();
    if (term.length < 2 || pickedMedicine || !searchTyped) return [];
    return products
      .filter(
        (p) =>
          p.name.toLowerCase().includes(term) ||
          // So typing "cetzine 5" narrows to the 5 mg rather than listing all
          // five strengths and leaving the choice to a glance.
          medicineDisplayName(p).toLowerCase().includes(term) ||
          (p.manufacturer ?? '').toLowerCase().includes(term),
      )
      .slice(0, 8);
  }, [medicineSearch, products, pickedMedicine, searchTyped]);

  const medicineHint = useMemo(() => {
    if (pickedMedicine) {
      return pickedMedicine.stockOnHand > 0
        ? `In our pharmacy · ${pickedMedicine.stockOnHand} in stock`
        : 'In our pharmacy · out of stock';
    }
    if (!medicineSearch.trim()) return '';
    return matches.length > 0
      ? 'Pick one from the list, or keep typing for a medicine we do not stock.'
      : 'Not in our pharmacy — it will be written on the prescription only.';
  }, [pickedMedicine, medicineSearch, matches.length]);

  const testMatches = useMemo(() => {
    const term = testSearch.trim().toLowerCase();
    if (term.length < 2 || pickedTest) return [];
    return tests.filter((t) => t.name.toLowerCase().includes(term)).slice(0, 8);
  }, [testSearch, tests, pickedTest]);

  const clearEntryRow = () => {
    // Back to the defaults for this patient rather than to whatever the last
    // medicine had: picking the next medicine sets its own kind and times of
    // day, so nothing is carried from one line to the next except the days.
    setPickedMedicine(null);
    setMedicineSearch('');
    setSearchTyped(false);
    setInstructions('');
    setEditingKey(null);
    startForm(formForAge(years), null);
  };

  /** Puts a line back into the row above the table to be changed; Update writes it back in place. */
  const editLine = (l: RxLine) => {
    const product = l.productId ? products.find((c) => c.id === l.productId) ?? null : null;
    const kind = l.form ?? guessForm(product, l.medicine, years);
    const read = kind === 'Vaccine' ? null : readSlots(l.dosage, l.frequency);
    setEditingKey(l.key);
    setPickedMedicine(product);
    setMedicineSearch(product ? product.name : l.medicine);
    setSearchTyped(false);
    setForm(kind);
    setSlots(read ?? entryDefaults(kind, years, l.days, product).slots);
    setDosage(l.dosage);
    setDays(l.days);
    setQuantity(l.quantity);
    setInstructions(l.instructions ?? '');
    setStatus(read || kind === 'Vaccine' || !l.frequency
      ? `Editing ${l.medicine} - change it above, then Update.`
      : `Editing ${l.medicine} - it was written '${l.frequency}', which is not morning / noon / night: check the times above, then Update.`);
    medicineRef.current?.scrollIntoView({ block: 'center' });
  };

  const addLine = () => {
    // Either a catalogue medicine, or whatever was typed. A typed name is
    // written on the prescription and nowhere else — it never becomes a
    // medicine in our pharmacy.
    //
    // The strength is appended, because it is no longer part of the name:
    // five Cetirizine records all called "Cetzine" would otherwise every one
    // print as "Cetzine", and a prescription that does not say the dose is
    // not a prescription.
    const name = pickedMedicine
      ? medicineDisplayName(pickedMedicine)
      : medicineSearch;

    if (!name.trim()) {
      setStatus('Choose a medicine, or type its name.');
      return;
    }
    if (quantity <= 0) {
      setStatus('Enter how many units to dispense.');
      return;
    }

    const line: RxLine = {
      key: editingKey ?? crypto.randomUUID(),
      productId: pickedMedicine?.id ?? null,
      medicine: name.trim(),
      dosage: dosage.trim(),
      frequency: spec.course ? writeLine(form, slots).frequency : '',
      days: spec.course ? days : 0,
      quantity,
      instructions: instructions.trim() || null,
      unitsPerPack: pickedMedicine?.unitsPerPack ?? 1,
      packLabel: pickedMedicine?.packSize ?? null,
      form,
    };
    setLines((prev) => (editingKey ? prev.map((l) => (l.key === editingKey ? line : l)) : [...prev, line]));
    if (spec.course && days > 0) lastDays.current = days;

    setStatus(
      editingKey
        ? `${name} updated.`
        : pickedMedicine
          ? `${name} added.`
          : `${name} added — not stocked here, so the patient buys it outside.`,
    );
    clearEntryRow();
  };

  const addTest = () => {
    const name = pickedTest?.name ?? testSearch;
    if (!name.trim()) {
      setStatus('Choose a test, or type its name.');
      return;
    }
    if (requestedTests.some((r) => r.testName.toLowerCase() === name.trim().toLowerCase())) {
      setStatus(`${name} is already on the list.`);
      return;
    }
    setRequestedTests((prev) => [...prev, { testId: pickedTest?.id ?? null, testName: name.trim() }]);
    setPickedTest(null);
    setTestSearch('');
    setStatus(`${name} added to the investigations.`);
  };

  const num = (v: string) => (v.trim() === '' ? null : Number(v));

  const persist = async (complete: boolean) => {
    setError(null);
    setSaving(true);
    try {
      await api.post(`/api/visits/${visitId}/consultation`, {
        complaint: complaint.trim() || null,
        diagnosis: diagnosis.trim() || null,
        notes: notes.trim() || null,
        caseNotes: caseNotes.trim() || null,
        weightKg: num(weight),
        bloodPressure: bloodPressure.trim() || null,
        temperatureF: num(temperature),
        heightCm: num(height),
        heartRateBpm: num(heartRate),
        spo2Percent: num(spo2),
        fee: Number(fee) || 0,
        followUpOn: followUpOn || null,
        prescription: lines.map((l) => ({
          productId: l.productId,
          medicineName: l.medicine,
          dosage: l.dosage || null,
          frequency: l.frequency || null,
          days: l.days,
          quantity: l.quantity,
          instructions: l.instructions,
          form: l.form,
        })),
        diagnosticRequests: requestedTests,
        complete,
      });
      savedSnapshot.current = snapshot;
      return true;
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not save the consultation.');
      return false;
    } finally {
      setSaving(false);
    }
  };

  // F3 is the medicine box here: during a consultation that is the field
  // being typed into over and over.
  const G = 'Consultation';
  const medicineRef = useRef<HTMLInputElement>(null);
  useHotkey('f3', 'Search medicines', G, () => {
    medicineRef.current?.focus();
    medicineRef.current?.select();
  }, { whileTyping: true });

  const save = async () => {
    if (await persist(false)) setStatus('Consultation saved.');
  };

  const complete = async () => {
    if (await persist(true)) navigate('/');
  };

  const print = async () => {
    if (!(await persist(false))) return;
    try {
      await openPdf(`/api/print/prescription/${visitId}`);
    } catch (err) {
      setStatus(err instanceof ApiError ? err.message : 'Could not open the prescription.');
    }
  };
  // Registered after the actions they call, so no binding refers to a
  // function declared further down the file.
  useHotkey('f4', 'Save the consultation', G, () => { if (!saving) void save(); });
  useHotkey('f8', 'Save and print', G, () => { if (!saving) void print(); });
  useHotkey('f9', 'Mark the visit completed', G, () => { if (!saving) void complete(); });

  const close = () => {
    // Anything typed but not saved is worth one question — a half-entered
    // prescription is not recoverable.
    if (snapshot !== savedSnapshot.current) {
      if (!window.confirm('This consultation has changes that have not been saved.\n\nLeave and lose them?')) return;
    }
    navigate('/');
  };

  // For a consultation opened on the wrong token: the patient goes back to Waiting and
  // the doctor is free for the next one. Unsaved typing is not thrown away silently.
  const backToWaiting = async () => {
    if (!visit) return;
    if (snapshot !== savedSnapshot.current) {
      setStatus('This consultation has unsaved changes. Save them, or Clear them, before sending the patient back to waiting.');
      return;
    }
    setSaving(true);
    try {
      await api.post(`/api/visits/${visit.id}/status`, { status: 'Waiting' });
      navigate('/');
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Could not send the patient back to waiting.');
    } finally {
      setSaving(false);
    }
  };

  if (!visit) {
    return (
      <div className="page">
        {error ? <p className="auth-error">{error}</p> : <p className="hint">Loading…</p>}
      </div>
    );
  }

  // One labelled vital: the name above, the unit inside the box, so the number is
  // the only thing typed and the reading is never mistaken for another unit.
  const vital = (label: string, value: string, set: (v: string) => void, unit?: string, opts: { step?: string; placeholder?: string; text?: boolean } = {}) => (
    <label className="field">
      <span className="field-label">{label}</span>
      <span className={unit ? 'unit-input' : undefined} style={unit ? ({ '--unit-ch': unit.length } as CSSProperties) : undefined}>
        <input
          type={opts.text ? 'text' : 'number'}
          inputMode={opts.text ? 'text' : 'decimal'}
          step={opts.step}
          placeholder={opts.placeholder}
          value={value}
          onChange={(e) => set(e.target.value)}
        />
        {unit && <em>{unit}</em>}
      </span>
    </label>
  );

  return (
    <div className="page wide consult-page">
      {/* Who is in front of the doctor, and the three things done most. */}
      <header className="card consult-banner">
        <div className="consult-patient">
          <span className="consult-avatar" aria-hidden="true">{visit.patient.name.trim().charAt(0).toUpperCase()}</span>
          <div>
            <h1>{visit.patient.name}</h1>
            <p className="consult-meta">
              <span>{visit.patient.ageText} · {visit.patient.gender}</span>
              <span>{visit.patient.patientNo}</span>
              <span>Token {visit.tokenCode}</span>
              <span>{visit.doctor.name}</span>
              {visit.complaint && !complaint && <span>Booked for: {visit.complaint}</span>}
            </p>
          </div>
        </div>
        <div className="consult-actions">
          <div className="consult-actions-main">
            <button type="button" className="primary" onClick={save} disabled={saving}>Save <kbd>F4</kbd></button>
            <button type="button" onClick={print} disabled={saving}>Save &amp; print <kbd>F8</kbd></button>
            <button type="button" onClick={complete} disabled={saving}>Complete <kbd>F9</kbd></button>
          </div>
          <div className="consult-actions-more">
            <WhatsAppSendButton kind="Prescription" id={visitId} label="Send on WhatsApp" prepare={() => persist(false)} />
            {inpatientEnabled && (
              <button type="button" className="ghost" onClick={() => navigate(`/ip?${new URLSearchParams({
                admit: '1', patientNo: visit.patient.patientNo, doctor: visit.doctorId, visit: visit.id, reason: diagnosis.trim(),
              })}`)}>Admit</button>
            )}
            {/* The ways out, together on one row: Clear empties the whole consultation being
                written (the Clear beside the prescription row empties only that row), and Close
                leaves - asking first when something is unsaved. A separate Cancel did the same
                as Close without asking, so it is gone. */}
            {visit.status === 'InConsultation' && (
              <button type="button" className="ghost" disabled={saving} onClick={() => void backToWaiting()}
                title="Opened on the wrong token? Send the patient back to Waiting and leave">
                Back to waiting
              </button>
            )}
            <ClearAndCancel onClear={clearConsultation} onCancel={close} busy={saving} cancelLabel="Close" />
          </div>
        </div>
      </header>

      {error && <p className="auth-error">{error}</p>}
      {status && <p className="hint status-line">{status}</p>}
      {history && <HistoryBanner history={history} />}

      <div className={history ? 'consult-layout' : undefined}>
      <div className="consult-main">
      <section className="card">
        <h2>Vitals</h2>
        <div className="vitals-grid">
          {vital('Weight', weight, setWeight, 'kg', { step: '0.1' })}
          {vital('Height', height, setHeight, 'cm', { step: '0.1' })}
          {vital('BP', bloodPressure, setBloodPressure, 'mmHg', { text: true, placeholder: '120/80' })}
          {vital('Temperature', temperature, setTemperature, '°F', { step: '0.1' })}
          {vital('Pulse', heartRate, setHeartRate, 'bpm')}
          {vital('SpO₂', spo2, setSpo2, '%')}
        </div>
      </section>

      <section className="card">
        <h2>Clinical notes</h2>
        <div className="form-grid">
          <label className="field">
            <span className="field-label">Complaint</span>
            <textarea rows={2} placeholder="What the patient came with" value={complaint} onChange={(e) => setComplaint(e.target.value)} />
          </label>
          <label className="field">
            <span className="field-label">Diagnosis</span>
            <textarea rows={2} placeholder="Provisional or final diagnosis" value={diagnosis} onChange={(e) => setDiagnosis(e.target.value)} />
          </label>
          <label className="field span-all">
            <span className="field-label">Case notes <span className="field-note">examination and findings · printed under the diagnosis</span></span>
            <textarea rows={3} value={caseNotes} onChange={(e) => setCaseNotes(e.target.value)} />
          </label>
        </div>
      </section>

      <section className="card">
        <h2>Prescription</h2>

        <div className="rx-grid">
          <div className="field rx-medicine">
            <span className="field-label">Medicine <span className="field-note">F3 · search, or write one we don&apos;t stock</span></span>
            <div className="patient-picker">
              <input
                ref={medicineRef}
                placeholder="Type to search"
                value={medicineSearch}
                onChange={(e) => {
                  const text = e.target.value;
                  setMedicineSearch(text);
                  setSearchTyped(true);
                  if (pickedMedicine && text !== pickedMedicine.name) setPickedMedicine(null);
                  // A medicine we do not stock still says what it is: "Syp ...", "... cream".
                  const named = formFromName(text);
                  if (named && named !== form) startForm(named, null);
                }}
              />
              {matches.length > 0 && (
                <ul className="picker-results">
                  {matches.map((p) => (
                    <li key={p.id}>
                      <button
                        type="button"
                        onClick={() => {
                          setPickedMedicine(p);
                          setMedicineSearch(p.name);
                          setSearchTyped(false);
                          startForm(guessForm(p, p.name, years), p);
                        }}
                      >
                        {/* Strength in bold, ahead of the pack. This is the
                            list a dose is chosen from, so telling 5 mg from
                            10 mg matters more here than anywhere. */}
                        {p.name}
                        {p.strength && <strong> {p.strength}</strong>}
                        {p.packSize ? ` (${p.packSize})` : ''} — stock {p.stockOnHand}
                      </button>
                    </li>
                  ))}
                </ul>
              )}
            </div>
          </div>

          {/* The kind of medicine - set from the medicine picked, and what the
              three boxes beside it offer follows from it. */}
          <label className="field">
            <span className="field-label">Type</span>
            <select value={form} onChange={(e) => startForm(e.target.value as RxForm, pickedMedicine)}>
              {RX_FORM_ORDER.map((f) => <option key={f} value={f}>{RX_FORMS[f].label}</option>)}
            </select>
          </label>

          {/* Morning, afternoon and night, chosen rather than typed - in halves
              for a tablet, ml for a syrup, "Apply" for a tube - and already
              filled for the patient's age. */}
          {spec.course ? (
            <>
              {(['Morning', 'Noon', 'Night'] as const).map((label, i) => (
                <label key={label} className="field">
                  <span className="field-label">{label}</span>
                  <select value={slots[i]} onChange={(e) => setSlot(i, e.target.value)}>
                    {optionsWith(spec.options, slots[i]).map((o) => <option key={o} value={o}>{optionLabel(form, o)}</option>)}
                  </select>
                </label>
              ))}
              <label className="field">
                <span className="field-label">Days</span>
                <input type="number" min="0" inputMode="numeric" list="rx-days" value={days || ''}
                  onChange={(e) => { const d = Number(e.target.value) || 0; setDays(d); followCourse(slots, d); }} />
              </label>
            </>
          ) : (
            <p className="hint rx-once">Given once, here - no times of day or days.</p>
          )}
          <label className="field">
            <span className="field-label">Qty</span>
            <input type="number" min="0" inputMode="numeric" value={quantity || ''} onChange={(e) => setQuantity(Number(e.target.value) || 0)} />
          </label>
          <div className="rx-add">
            <button type="button" className="primary" onClick={addLine}>{editingKey ? 'Update' : 'Add'}</button>
          </div>

          <label className="field">
            <span className="field-label">Dose <span className="field-note">filled in</span></span>
            <input value={dosage} onChange={(e) => setDosage(e.target.value)} />
          </label>
          <label className="field rx-instructions">
            <span className="field-label">Instructions <span className="field-note">optional</span></span>
            <input placeholder="e.g. after food" list="rx-instructions" value={instructions} onChange={(e) => setInstructions(e.target.value)} />
          </label>
          <div className="rx-add">
            <button type="button" className="ghost" onClick={clearEntryRow}>{editingKey ? 'Cancel edit' : 'Clear'}</button>
          </div>
        </div>
        <datalist id="rx-days">{DAY_CHOICES.map((d) => <option key={d} value={d} />)}</datalist>
        <datalist id="rx-instructions">{INSTRUCTION_CHOICES.map((t) => <option key={t} value={t} />)}</datalist>

        {(medicineHint || courseHint) && (
          <div className="rx-hints">
            {medicineHint && <p className="hint">{medicineHint}</p>}
            {courseHint && <p className="hint">{courseHint}</p>}
          </div>
        )}

        <table className="rc-4 rc-5 rx-table">
          <thead>
            <tr><th>Medicine</th><th>Dose</th><th>Frequency</th><th>Days</th><th>Qty</th><th></th></tr>
          </thead>
          <tbody>
            {lines.map((l) => (
              <tr key={l.key} className={l.key === editingKey ? 'selected-row' : undefined}>
                <td>
                  <strong>{l.medicine}</strong>
                  {l.instructions && <div className="hint">{l.instructions}</div>}
                </td>
                <td>{l.dosage}</td>
                <td><span className="freq">{l.form === 'Vaccine' ? 'once' : l.frequency}</span></td>
                <td>{l.days || ''}</td>
                <td>
                  {l.quantity}
                  {l.unitsPerPack > 1 && (
                    <div className="hint">{describePacks(l.quantity, l.unitsPerPack, l.packLabel)}</div>
                  )}
                </td>
                <td className="row-actions">
                  <button type="button" className="ghost" aria-label={`Edit ${l.medicine}`} onClick={() => editLine(l)}>
                    Edit
                  </button>
                  <button
                    type="button"
                    className="ghost"
                    aria-label={`Remove ${l.medicine}`}
                    onClick={() => {
                      if (l.key === editingKey) clearEntryRow();
                      setLines((prev) => prev.filter((x) => x.key !== l.key));
                    }}
                  >
                    Remove
                  </button>
                </td>
              </tr>
            ))}
            {lines.length === 0 && <tr><td colSpan={6} className="empty-row">Nothing prescribed yet.</td></tr>}
          </tbody>
        </table>
      </section>

      <section className="card">
        <h2>Investigations advised</h2>
        <div className="patient-picker inline-pick">
          <input
            placeholder={diagnosticsEnabled ? 'Test — search the catalogue, or type any name' : 'Test name'}
            value={testSearch}
            onChange={(e) => {
              setTestSearch(e.target.value);
              if (pickedTest && e.target.value !== pickedTest.name) setPickedTest(null);
            }}
          />
          <button type="button" onClick={addTest}>Add</button>
          {testMatches.length > 0 && (
            <ul className="picker-results">
              {testMatches.map((t) => (
                <li key={t.id}>
                  <button type="button" onClick={() => { setPickedTest(t); setTestSearch(t.name); }}>
                    {t.name} <span className="hint">· {t.category}</span>
                  </button>
                </li>
              ))}
            </ul>
          )}
        </div>

        <ul className="chips">
          {requestedTests.map((t, i) => (
            <li key={i}>
              {t.testName}
              <button
                type="button"
                aria-label={`Remove ${t.testName}`}
                onClick={() => setRequestedTests((prev) => prev.filter((_, j) => j !== i))}
              >
                ×
              </button>
            </li>
          ))}
          {requestedTests.length === 0 && <li className="hint plain">None requested.</li>}
        </ul>
      </section>

      <section className="card">
        <h2>Advice &amp; follow-up</h2>
        <div className="form-grid advice-grid">
          <label className="field">
            <span className="field-label">Advice <span className="field-note">printed on the prescription</span></span>
            <textarea rows={2} placeholder="Diet, rest, when to come back sooner" value={notes} onChange={(e) => setNotes(e.target.value)} />
          </label>
          {/* Consultation fee is set once, at booking or fee collection —
              editing it again here duplicated that field without a reason
              to change it mid-consultation. `fee` still loads with the
              visit and round-trips on save unchanged; only the input is
              gone. */}
          <label className="field">
            <span className="field-label">Review on</span>
            <input type="date" value={followUpOn} onChange={(e) => setFollowUpOn(e.target.value)} />
          </label>
        </div>
      </section>
      </div>
      {history && <PatientHistoryPanel history={history} onRepeat={repeatPrescription} />}
      </div>

      <ShortcutHints keys={[['f3', 'search medicines'], ['f4', 'save'], ['f9', 'complete'], ['f8', 'save & print']]} />
    </div>
  );
}
