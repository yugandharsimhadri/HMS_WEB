import { useEffect, useState, type FormEvent } from 'react';
import { api, ApiError } from '../api/client';
import type { Doctor, FeeCover, Gender, PackageCover, Patient, Visit } from '../api/types';
import { useModalBehaviour } from '../shell/useModalBehaviour';
import { agePartsFromDob, parseMonths } from './age';

/** Digits and phone punctuation only, and enough of them to be a number —
 * the desktop's OpdService.LooksLikePhone, which decides whether a search
 * term goes into the name box or the phone box of the new-patient form. */
function looksLikePhone(term: string): boolean {
  const trimmed = term.trim();
  if (!trimmed) return false;
  if (!/^[\d\s\-+()]+$/.test(trimmed)) return false;
  return (trimmed.match(/\d/g) ?? []).length >= 6;
}

/** Siblings share a phone number, so say how many came back — the operator
 * has to pick, and auto-picking sends the wrong child in to the doctor. */
function describeFound(found: Patient[], term: string): string {
  return found.length === 0
    ? ''
    : found.length === 1
      ? `${found[0].name} found. Select and book.`
      : looksLikePhone(term)
        ? `${found.length} people are registered on this number. Select which one is here.`
        : `${found.length} matches. Select which one is here.`;
}

interface Props {
  doctors: Doctor[];
  preferredDoctorId: string | null;
  date: string; // yyyy-MM-dd
  onClose: () => void;
  onBooked: (message: string) => void;
}

export function BookVisitDialog({ doctors, preferredDoctorId, date, onClose, onBooked }: Props) {
  const [search, setSearch] = useState('');
  const [matches, setMatches] = useState<Patient[]>([]);
  const [searched, setSearched] = useState(false);
  const [selectedPatient, setSelectedPatient] = useState<Patient | null>(null);

  const [addingPatient, setAddingPatient] = useState(false);
  const [newName, setNewName] = useState('');
  const [newPhone, setNewPhone] = useState('');
  const [newAltPhone, setNewAltPhone] = useState('');
  const [typedNewAge, setTypedNewAge] = useState('');
  const [typedNewMonths, setTypedNewMonths] = useState('');
  const [newDob, setNewDob] = useState('');
  const [newGender, setNewGender] = useState<Gender>('Male');

  // A date of birth always wins over a typed age, same as the full patient
  // editor — walk-in booking is quick on purpose, but a bare "Age" box with
  // no unit on it is how an infant brought in for their first visit ends up
  // on the register as 6 years old instead of 6 months, because a clerk who
  // types what they were told has no way to say which unit it was in.
  // Worked out while rendering rather than copied into the boxes by an
  // effect: what is submitted is then always what is on screen.
  const newFromDob = newDob ? agePartsFromDob(newDob) : null;
  const newAge = newFromDob ? String(newFromDob.years) : typedNewAge;
  const newMonths = newFromDob ? (newFromDob.months > 0 ? String(newFromDob.months) : '') : typedNewMonths;
  const newAgeIsEditable = !newDob;

  const [doctorId, setDoctorId] = useState(preferredDoctorId ?? doctors[0]?.id ?? '');
  const [time, setTime] = useState(() => new Date().toTimeString().slice(0, 5));
  const [complaint, setComplaint] = useState('');
  /** A fee the desk typed, tagged with the patient, doctor and date it was
   *  typed for: an answer from the server arriving a moment later then cannot
   *  overwrite a figure somebody chose on purpose. */
  const [typedFee, setTypedFee] = useState<{ askedFor: string; value: string } | null>(null);
  const [status, setStatus] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  /**
   * What the server answered about this patient, doctor and date.
   *
   * `cover` is the earlier paid visit that still covers this patient with this
   * doctor, when the doctor runs an OPD validity window and the patient is
   * inside it. `package` is a health package bought on a diagnostic bill whose
   * consultation is still unused: this visit is that consultation. Both are
   * null for every booking until a doctor turns the scheme on in Settings.
   *
   * Tagged with what was asked, so an answer is never read against a
   * different patient while a new one is still being fetched.
   */
  const [answer, setAnswer] = useState<{
    askedFor: string;
    cover: FeeCover | null;
    package: PackageCover | null;
  } | null>(null);

  // Booking from a doctor's tab defaults to that doctor, and the fee follows
  // whichever doctor is chosen — and, when the patient is still inside that
  // doctor's validity window, drops to nothing.
  //
  // A default, not a lock. The fee box stays editable: a return inside the
  // window for a genuinely new complaint is usually still chargeable, and that
  // is a judgement no rule here can make. Whether the visit is recorded as a
  // free review is decided by the server from what the fee says when Book is
  // pressed, not by what this suggested.
  const patientId = selectedPatient?.id ?? null;
  const doctorFee = doctors.find((d) => d.id === doctorId)?.consultationFee;
  const askedFor = `${patientId ?? ''}|${doctorId}|${date}`;

  // Only the answer to the question now being asked. No patient picked means
  // no question, and therefore no cover - which used to be written back into
  // state by this effect, one render after the screen had already shown the
  // previous patient's.
  const forThis = answer?.askedFor === askedFor ? answer : null;
  const cover = forThis?.cover ?? null;
  const packageCover = forThis?.package ?? null;

  const fee = typedFee?.askedFor === askedFor
    ? typedFee.value
    : cover || packageCover ? '0' : doctorFee === undefined ? '' : String(doctorFee);

  // Asked for every doctor once a patient is picked: a package's consultation
  // applies whether or not the doctor runs a validity window.
  useEffect(() => {
    if (!patientId || !doctorId) return;

    let stale = false;
    api
      .get<{ cover: FeeCover | null; package: PackageCover | null }>(
        `/api/visits/fee-cover?patientId=${patientId}&doctorId=${doctorId}&date=${date}`,
      )
      .then((r) => {
        if (!stale) setAnswer({ askedFor, cover: r.cover, package: r.cover ? null : r.package });
      })
      .catch(() => {
        // Not being able to ask must never stop a booking: fall back to the
        // ordinary fee and let the server decide when the visit is booked.
        if (!stale) setAnswer({ askedFor, cover: null, package: null });
      });

    return () => {
      stale = true;
    };
  }, [askedFor, patientId, doctorId, date]);

  const short = (iso: string | null) =>
    iso ? new Date(iso).toLocaleDateString('en-GB', { day: '2-digit', month: 'short' }) : '';

  // Why this booking is free, in the terms the desk would use to explain it to
  // the person standing in front of them.
  const coverNote = cover
    ? `Review — ₹${cover.fee.toFixed(0)} paid on ${short(cover.paidOn)}` +
      (cover.receiptNo ? ` (receipt ${cover.receiptNo})` : '') +
      `, free with this doctor until ${cover.freeUntil
        ? new Date(cover.freeUntil).toLocaleDateString('en-GB', { day: '2-digit', month: 'short', year: 'numeric' })
        : ''}.`
    : packageCover
      ? `Package consultation (${packageCover.packageName}) — paid on ${packageCover.fromLabOrder ? 'lab order' : 'bill'} ${packageCover.billNo} (${short(packageCover.billDate)})` +
        (packageCover.validUntil
          ? `, use by ${new Date(packageCover.validUntil).toLocaleDateString('en-GB', { day: '2-digit', month: 'short', year: 'numeric' })}`
          : '') + '. No fee.'
      : '';

  // Matches appear as the name or number is typed - no Enter needed. Enter (or
  // Find) still searches at once, and is what offers to add somebody nobody
  // matches; typing alone never switches to the new-patient form.
  useEffect(() => {
    const term = search.trim();
    if (term.length < 2) return;
    const controller = new AbortController();
    const handle = setTimeout(() => {
      void (async () => {
        try {
          const found = await api.get<Patient[]>(`/api/patients?term=${encodeURIComponent(term)}&take=25`, controller.signal);
          setMatches(found);
          setSearched(true);
          setStatus(found.length === 0
            ? `No one matches '${term}' yet. Keep typing, or press Enter to add them as a new patient.`
            : describeFound(found, term));
        } catch {
          // Aborted because more was typed, or a failed lookup: the list stays as it was.
        }
      })();
    }, 250);
    return () => {
      clearTimeout(handle);
      controller.abort();
    };
  }, [search]);

  const onFind = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);
    const found = await api.get<Patient[]>(`/api/patients?term=${encodeURIComponent(search)}&take=25`);
    setMatches(found);
    setSearched(true);
    setSelectedPatient(null);

    if (found.length === 0 && search.trim()) {
      // Nobody matches, so offer to add them — pre-filling whichever box the
      // search term actually looks like, so it isn't retyped.
      setAddingPatient(true);
      if (looksLikePhone(search)) setNewPhone(search.trim());
      else setNewName(search.trim());
      setStatus(`No one matches '${search}'. Add them as a new patient.`);
      return;
    }

    setAddingPatient(false);
    setStatus(describeFound(found, search));
  };

  const onBook = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);

    // Matches exist but none was picked: creating a new record here would
    // quietly duplicate a child who is already on the register.
    if (!selectedPatient && !addingPatient && matches.length > 0) {
      setError(
        matches.length === 1
          ? `Select ${matches[0].name} from the list, or choose + New patient.`
          : `${matches.length} people match that. Select which one, or choose + New patient.`,
      );
      return;
    }

    if (!doctorId) {
      setError('Add a doctor under Settings → Doctors before booking a visit.');
      return;
    }

    setBusy(true);
    try {
      let patient = selectedPatient;

      if (addingPatient || !patient) {
        if (!newName.trim()) {
          setError("Enter the patient's name, or pick an existing patient from the list.");
          setBusy(false);
          return;
        }
        patient = await api.post<Patient>('/api/patients', {
          name: newName.trim(),
          phone: newPhone.trim(),
          alternatePhone: newAltPhone.trim() || null,
          age: newFromDob ? newFromDob.years : Number(newAge) || 0,
          ageMonths: newFromDob ? newFromDob.months : parseMonths(newMonths),
          dateOfBirth: newDob || null,
          gender: newGender,
        });
      }

      // Sent as a naive local date-time, deliberately NOT .toISOString():
      // that converts to UTC, and the server stores and returns clinic-local
      // times with no offset (the desktop's DateTime, ported as-is). Round-
      // tripping through UTC shifted every booking by the timezone offset —
      // a 08:58 visit came back reading 03:28. The real fix is a per-tenant
      // timezone (SAAS_MIGRATION.md finding 4); until that exists, client and
      // server have to agree on "local", and this is that agreement.
      const scheduledOn = `${date}T${time || '00:00'}:00`;

      const visit = await api.post<Visit>('/api/visits', {
        patientId: patient.id,
        doctorId,
        scheduledOn,
        complaint: complaint.trim() || null,
        fee: Number(fee) || 0,
      });

      onBooked(
        visit.isReview
          ? `Token ${visit.tokenCode} booked for ${patient.name} — review, no fee due.`
          : visit.isPackageConsultation
            ? `Token ${visit.tokenCode} booked for ${patient.name} — package consultation, no fee due.`
            : `Token ${visit.tokenCode} booked for ${patient.name}.`,
      );
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not book the visit.');
    } finally {
      setBusy(false);
    }
  };

  const clear = () => {
    setSearch('');
    setMatches([]);
    setSearched(false);
    setSelectedPatient(null);
    setAddingPatient(false);
    setNewName('');
    setNewPhone('');
    setNewAltPhone('');
    setTypedNewAge('');
    setTypedNewMonths('');
    setNewDob('');
    setComplaint('');
    setTime(new Date().toTimeString().slice(0, 5));
    setStatus('');
    setError(null);
  };

  const cardRef = useModalBehaviour(onClose);

  return (
    <div className="overlay" role="dialog" aria-modal="true" aria-label="Book a visit">
      <div className="overlay-card wide" ref={cardRef}>
        <div className="overlay-head">
          <h2>Book a visit — {new Date(`${date}T00:00:00`).toLocaleDateString(undefined, {
            weekday: 'short', day: '2-digit', month: 'short',
          })}</h2>
        </div>

        <form className="overlay-body" onSubmit={onBook}>
          <section>
            <h3>1 · Who is here</h3>
            <div className="entry-row">
              <label className="field grow">
              <span className="field-label">Patient <span className="field-note">name, phone or patient no. · matches show as you type</span></span>
              <input
                placeholder="Name or phone number"
                value={search}
                onChange={(e) => {
                  setSearch(e.target.value);
                  // A different name is a different search: what was picked for the last one no longer stands.
                  setSelectedPatient(null);
                  if (e.target.value.trim().length < 2) {
                    setMatches([]);
                    setSearched(false);
                    setStatus('');
                  }
                }}
                // Enter here means "find this person", not "book the visit".
                // The box sits inside the booking form, so without this the
                // browser's implicit submit runs onBook against a patient
                // nobody has chosen yet, and the operator gets told to enter
                // a name they just typed. A nested form would be invalid
                // HTML, so the key is claimed on the field itself.
                onKeyDown={(e) => {
                  if (e.key !== 'Enter') return;
                  e.preventDefault();
                  void onFind(e);
                }}
                autoFocus
              />
              </label>
              <button type="button" onClick={onFind}>Find</button>
              <button
                type="button"
                className="ghost"
                onClick={() => {
                  setAddingPatient(true);
                  setSelectedPatient(null);
                  // Whatever was typed to look for them is the start of their record.
                  if (search.trim() && !newName && !newPhone) {
                    if (looksLikePhone(search)) setNewPhone(search.trim());
                    else setNewName(search.trim());
                  }
                }}
              >
                + New patient
              </button>
            </div>

            {status && <p className="hint">{status}</p>}

            {matches.length > 0 && (
              <ul className="pick-list">
                {matches.map((p) => (
                  <li key={p.id}>
                    <button
                      type="button"
                      className={selectedPatient?.id === p.id ? 'pick selected' : 'pick'}
                      onClick={() => {
                        setSelectedPatient(p);
                        setAddingPatient(false);
                      }}
                    >
                      <strong>{p.name}</strong>
                      <span className="hint">
                        {' '}· {p.patientNo} · {`${p.ageText} `}
                        {p.gender.charAt(0)} · {p.phone || 'no phone'}
                      </span>
                    </button>
                  </li>
                ))}
              </ul>
            )}

            {searched && matches.length === 0 && !addingPatient && (
              <p className="hint">No matches.</p>
            )}

            {addingPatient && (
              <div className="sub-card">
                <div className="entry-row">
                  <label className="field grow">
                    <span className="field-label">Name</span>
                    <input value={newName} onChange={(e) => setNewName(e.target.value)} />
                  </label>
                  <label className="field grow">
                    <span className="field-label">Phone</span>
                    <input inputMode="tel" value={newPhone} onChange={(e) => setNewPhone(e.target.value)} />
                  </label>
                  <label className="field grow">
                    <span className="field-label">Alternate phone <span className="field-note">optional · for follow-ups</span></span>
                    <input inputMode="tel" value={newAltPhone} onChange={(e) => setNewAltPhone(e.target.value)} />
                  </label>
                  <label className="field mode">
                    <span className="field-label">Gender</span>
                    <select value={newGender} onChange={(e) => setNewGender(e.target.value as Gender)}>
                      <option value="Male">Male</option>
                      <option value="Female">Female</option>
                      <option value="Other">Other</option>
                    </select>
                  </label>
                </div>
                <div className="entry-row">
                  <label className="field date">
                    <span className="field-label">Date of birth</span>
                    <input type="date" value={newDob} onChange={(e) => setNewDob(e.target.value)} />
                  </label>
                  <label className="field qty">
                    <span className="field-label">Age (years)</span>
                    <input
                      type="number"
                      min="0"
                      value={newAge}
                      onChange={(e) => setTypedNewAge(e.target.value)}
                      disabled={!newAgeIsEditable}
                    />
                  </label>
                  {/* Optional - for infants and small children. */}
                  <label className="field qty">
                    <span className="field-label">Months</span>
                    <input
                      placeholder="optional"
                      type="number"
                      min="0"
                      max="11"
                      value={newMonths}
                      onChange={(e) => setTypedNewMonths(e.target.value)}
                      disabled={!newAgeIsEditable}
                    />
                  </label>
                  <button type="button" className="ghost push" onClick={() => setAddingPatient(false)}>
                    Cancel
                  </button>
                </div>
                {!newAgeIsEditable && (
                  <p className="hint">Age is worked out from the date of birth, so it never drifts.</p>
                )}
              </div>
            )}
          </section>

          <section>
            <h3>2 · Doctor and time</h3>
            <div className="entry-row">
              <label className="field grow">
                <span className="field-label">Doctor</span>
                <select value={doctorId} onChange={(e) => setDoctorId(e.target.value)}>
                  <option value="">Doctor…</option>
                  {doctors.map((d) => (
                    <option key={d.id} value={d.id}>{d.name}</option>
                  ))}
                </select>
              </label>
              <label className="field unit">
                <span className="field-label">Time</span>
                <input type="time" value={time} onChange={(e) => setTime(e.target.value)} />
              </label>
              <label className="field unit">
                <span className="field-label">Fee (₹)</span>
                <input
                  className="num"
                  type="number"
                  min="0"
                  step="0.01"
                  inputMode="decimal"
                  value={fee}
                  onChange={(e) => setTypedFee({ askedFor, value: e.target.value })}
                />
              </label>
            </div>

            {/* Only ever seen when the doctor runs an OPD validity window and
                this patient is inside it. Says which payment covers them and
                until when, so the desk can answer the parent without opening
                another screen — and the fee box above stays editable, because
                a return for a new complaint is usually still chargeable. */}
            {(cover || packageCover) && (
              <p className="hint cover-note" role="status" data-testid="opd-fee-cover-note">
                {coverNote}
              </p>
            )}
          </section>

          <section>
            <h3>3 · What is wrong</h3>
            <label className="field span-all">
              <span className="field-label">Complaint</span>
              <input
                placeholder="What the patient came with"
                value={complaint}
                onChange={(e) => setComplaint(e.target.value)}
              />
            </label>
          </section>

          {error && <p className="auth-error">{error}</p>}

          <div className="overlay-actions">
            <button type="submit" disabled={busy}>{busy ? 'Booking…' : 'Book visit'}</button>
            <button type="button" className="ghost" onClick={clear}>Clear</button>
            <button type="button" className="ghost" onClick={onClose}>Cancel</button>
          </div>
        </form>
      </div>
    </div>
  );
}
