import { useEffect, useState, type FormEvent } from 'react';
import { api, ApiError } from '../api/client';
import type { Doctor, DoctorSpeciality } from '../api/types';
import { useModalBehaviour } from '../shell/useModalBehaviour';
import { SpecialityPicker } from './SpecialityPicker';
import { ClearAndCancel } from '../shell/ClearAndCancel';

interface Props {
  existing: Doctor | null;
  onClose: () => void;
  onSaved: (message: string) => void;
}

export function DoctorEditorDialog({ existing, onClose, onSaved }: Props) {
  const [name, setName] = useState(existing?.name ?? '');
  // From the speciality master, never typed - one or more. A new doctor
  // starts with General Physician ticked once the list arrives.
  const [specialityIds, setSpecialityIds] = useState<string[]>(
    existing?.specialityIds?.length ? existing.specialityIds : existing?.specialityId ? [existing.specialityId] : []);
  const [specialities, setSpecialities] = useState<DoctorSpeciality[]>([]);
  useEffect(() => {
    void api.remembered<DoctorSpeciality[]>('/api/doctors/specialities?includeInactive=true').then((list) => {
      setSpecialities(list);
      setSpecialityIds((current) => current.length > 0 ? current
        : list.filter((s) => s.code === 'general-physician').map((s) => s.id));
    }).catch(() => setSpecialities([]));
  }, []);
  const [registrationNo, setRegistrationNo] = useState(existing?.registrationNo ?? '');
  const [consultationFee, setConsultationFee] = useState(existing ? String(existing.consultationFee) : '');
  const [qualification, setQualification] = useState(existing?.qualification ?? '');
  const [opdValidDays, setOpdValidDays] = useState(existing ? String(existing.opdValidDays ?? 0) : '0');
  const [isActive, setIsActive] = useState(existing?.isActive ?? true);
  const [tokenPrefix, setTokenPrefix] = useState(existing?.tokenPrefix ?? '');
  // What an empty box becomes - the same rule as the server: DR and the name's initials.
  const derivedPrefix = 'DR' + name.split(/[s.,-]+/).filter((w) => /^[a-z]/i.test(w))
    .filter((w, i) => !(i === 0 && w.toLowerCase() === 'dr')).map((w) => w[0].toUpperCase()).join('');
  const prefixShown = (tokenPrefix.replace(/[^a-z0-9]/gi, '').toUpperCase() || derivedPrefix).slice(0, 8);

  // Says back what the number means, because "7" on its own does not tell the
  // person typing it whether they have just made reviews free for a week or
  // charged them for seven days.
  const validDays = Math.max(0, Math.floor(Number(opdValidDays) || 0));
  const validDaysNote = validDays <= 0
    ? '0 — every visit is charged.'
    : `One fee covers this doctor for ${validDays} day${validDays === 1 ? '' : 's'}; a return inside that is a free review.`;

  const [nameMissing, setNameMissing] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  /**
   * Back to how this opened — empty for a new record, the saved values for
   * one being edited. Nothing is written, so Clear can lose only what has
   * been typed since.
   */
  const clear = () => {
    setName(existing?.name ?? '');
    setRegistrationNo(existing?.registrationNo ?? '');
    setConsultationFee(existing ? String(existing.consultationFee) : '');
    setQualification(existing?.qualification ?? '');
    setOpdValidDays(existing ? String(existing.opdValidDays ?? 0) : '0');
    setIsActive(existing?.isActive ?? true);
    setTokenPrefix(existing?.tokenPrefix ?? '');
    setNameMissing(false);
    setError(null);
  };

  const save = async (e: FormEvent) => {
    e.preventDefault();

    if (!name.trim()) {
      setNameMissing(true);
      setError("The doctor's name is required.");
      return;
    }

    if (specialityIds.length === 0) {
      setError('Choose at least one speciality.');
      return;
    }

    setNameMissing(false);
    setError(null);
    setBusy(true);
    try {
      const saved = await api.post<Doctor>('/api/doctors', {
        id: existing?.id ?? null,
        name: name.trim(),
        specialityIds,
        registrationNo: registrationNo.trim() || null,
        consultationFee: Number(consultationFee) || 0,
        // Always sent, even when blank: an empty string clears the degrees and
        // a 0 turns the window off, which the server treats differently from
        // the fields being absent (absent leaves them alone).
        qualification: qualification.trim(),
        opdValidDays: validDays,
        isActive,
        // Empty asks the server to make one from the name.
        tokenPrefix: tokenPrefix.trim(),
      });
      onSaved(`${saved.name} saved.`);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not save the doctor.');
      setBusy(false);
    }
  };

  const cardRef = useModalBehaviour(onClose);

  return (
    <div className="overlay" role="dialog" aria-modal="true" aria-label="Doctor">
      <div className="overlay-card" ref={cardRef}>
        <div className="overlay-head">
          <h2>{existing ? existing.name : 'New doctor'}</h2>
        </div>

        <form className="overlay-body settings-form" onSubmit={save}>
          {error && <p className="auth-error">{error}</p>}

          <div className="settings-row">
            <label>Name</label>
            <input
              value={name}
              onChange={(e) => { setName(e.target.value); if (e.target.value.trim()) setNameMissing(false); }}
              className={nameMissing ? 'field-missing' : undefined}
              placeholder="Dr. First Last"
              autoFocus
            />
          </div>

          <div className="spec-field">
            <span className="spec-field-label">Specialities <span className="hint">· one or more</span></span>
            <SpecialityPicker specialities={specialities} selected={specialityIds} onChange={setSpecialityIds} />
          </div>

          <div className="settings-row">
            <label>Registration no.</label>
            <input
              value={registrationNo}
              onChange={(e) => setRegistrationNo(e.target.value)}
              placeholder="State medical council registration number"
            />
          </div>

          <div className="settings-row">
            <label>Qualification (optional)</label>
            <input
              value={qualification}
              onChange={(e) => setQualification(e.target.value)}
              placeholder="MBBS, MD (Paediatrics)"
              aria-describedby="qualification-hint"
            />
            <p className="hint" id="qualification-hint">
              Degrees as they should print beside the name on receipts, e.g. MBBS, MD (Paediatrics).
            </p>
          </div>

          <div className="settings-row">
            <label>Consultation fee</label>
            <input
              type="number"
              min={0}
              step="0.01"
              value={consultationFee}
              onChange={(e) => setConsultationFee(e.target.value)}
            />
          </div>

          <div className="settings-row">
            <label>OPD valid for (days)</label>
            <input
              type="number"
              min={0}
              step="1"
              value={opdValidDays}
              onChange={(e) => setOpdValidDays(e.target.value)}
              aria-describedby="opd-valid-hint"
              title="0 charges every visit. 7 means one fee covers this doctor for seven days."
            />
            <p className="hint" id="opd-valid-hint">{validDaysNote}</p>
          </div>

          <div className="settings-row">
            <label>Token prefix</label>
            <input
              value={tokenPrefix}
              onChange={(e) => setTokenPrefix(e.target.value.toUpperCase())}
              placeholder={derivedPrefix}
              maxLength={8}
              aria-describedby="token-prefix-hint"
            />
            <p className="hint" id="token-prefix-hint">
              Tokens read {prefixShown}-1, {prefixShown}-2 … counting from 1 for this doctor each day. Leave empty to use the initials.
            </p>
          </div>

          <label className="checkbox-label">
            <input type="checkbox" checked={isActive} onChange={() => setIsActive(!isActive)} />
            <span>Active — an inactive doctor stays on past visits but leaves every booking picker</span>
          </label>

          <div className="overlay-actions">
            <button type="submit" disabled={busy}>Save</button>
            <ClearAndCancel onClear={clear} onCancel={onClose} busy={busy} />
          </div>
        </form>
      </div>
    </div>
  );
}
