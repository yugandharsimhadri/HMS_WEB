import { useEffect, useMemo, useState, type KeyboardEvent, type RefObject } from 'react';
import { api } from '../api/client';
import type { AdmissionRow, CounterVisit, Patient } from '../api/types';
import { awaitingPharmacy, type CounterCustomer } from './counterCustomer';

type Option =
  | { key: string; group: 'opd'; visit: CounterVisit }
  | { key: string; group: 'ip'; admission: AdmissionRow }
  | { key: string; group: 'register'; patient: Patient }
  | { key: string; group: 'walkIn'; name: string };

const GROUP_TITLE: Record<Option['group'], string> = {
  opd: "Today's OPD",
  ip: 'Admitted',
  register: 'Other patients',
  walkIn: '',
};

const digits = (s: string) => s.replace(/\D/g, '');

/** A term worth asking the register about: two characters, and not just a token number. */
const searchesRegister = (term: string) => term.length >= 2 && !(digits(term) === term && term.length <= 3);

function visitMatches(v: CounterVisit, term: string) {
  const t = term.trim().toLowerCase();
  if (!t) return true;
  const d = digits(t);
  if (d && d === t && d.length <= 3 && String(v.tokenNo) === d) return true;
  // The whole token as called, "DRVL-3" (the dash may be left out: "drvl3").
  if (v.tokenCode && t.replace(/[^a-z0-9]/g, '') === v.tokenCode.toLowerCase().replace(/[^a-z0-9]/g, '')) return true;
  return v.patientName.toLowerCase().includes(t)
    || v.patientNo.toLowerCase().includes(t)
    || (d.length >= 4 && digits(v.phone).includes(d));
}

interface Props {
  visits: CounterVisit[];
  /** Admitted patients, only when medicines may go on the IP bill. */
  admitted: AdmissionRow[];
  chosen: CounterCustomer | null;
  onChoose: (customer: CounterCustomer | null) => void;
  /** The box was opened - a moment to fetch today's OPD again. */
  onOpen?: () => void;
  inputRef: RefObject<HTMLInputElement | null>;
}

/**
 * The pharmacy counter's one patient box. Empty, it lists today's OPD patients still
 * waiting for their medicines; typing searches today's OPD and the whole register by
 * token, name, phone or patient number; Enter on no match bills the typed name as a
 * walk-in. Once chosen it shows as a chip that clears back to a walk-in.
 */
export function CounterPatientBox({ visits, admitted, chosen, onChoose, onOpen, inputRef }: Props) {
  const [query, setQuery] = useState('');
  const [open, setOpen] = useState(false);
  const [highlight, setHighlight] = useState(0);
  // The register's answer, kept with the term it answers so a stale one is never shown.
  const [found, setFound] = useState<{ term: string; patients: Patient[] }>({ term: '', patients: [] });
  const term = query.trim();
  const register = useMemo(() => (found.term === term ? found.patients : []), [found, term]);

  // The register, searched once the term says something; today's OPD is filtered here.
  useEffect(() => {
    if (!searchesRegister(term)) return;
    const controller = new AbortController();
    const handle = setTimeout(() => {
      api.get<Patient[]>(`/api/patients?term=${encodeURIComponent(term)}&take=10`, controller.signal)
        .then((patients) => setFound({ term, patients }))
        .catch(() => { if (!controller.signal.aborted) setFound({ term, patients: [] }); });
    }, 250);
    return () => { clearTimeout(handle); controller.abort(); };
  }, [term]);

  const options = useMemo<Option[]>(() => {
    const opd = visits.filter((v) => visitMatches(v, term));
    // Empty box: who is waiting for medicines first, then the rest of the day.
    const ordered = term ? opd : [...opd.filter(awaitingPharmacy), ...opd.filter((v) => !awaitingPharmacy(v))];
    const list: Option[] = ordered.slice(0, 25).map((v) => ({ key: `v${v.visitId}`, group: 'opd', visit: v }));

    const t = term.toLowerCase();
    for (const a of admitted) {
      if (!t || a.patientName.toLowerCase().includes(t) || a.ipNo.toLowerCase().includes(t) || a.bedNo.toLowerCase().includes(t)) {
        list.push({ key: `a${a.id}`, group: 'ip', admission: a });
      }
    }

    const shown = new Set(opd.map((v) => v.patientId));
    for (const p of register) if (!shown.has(p.id)) list.push({ key: `p${p.id}`, group: 'register', patient: p });

    // A number typed in the box is a search, never a name to print on the bill.
    const nameLike = term !== '' && !/^[\d\s+\-()]+$/.test(term);
    list.push({ key: 'walk-in', group: 'walkIn', name: nameLike ? term : 'Guest' });
    return list;
  }, [term, visits, admitted, register]);

  const choose = (o: Option) => {
    setQuery('');
    setOpen(false);
    if (o.group === 'opd') onChoose({ kind: 'visit', visit: o.visit });
    else if (o.group === 'ip') onChoose({ kind: 'admitted', admission: o.admission });
    else if (o.group === 'register') {
      // Somebody found on the register who was also seen today is that visit's patient.
      const today = visits.find((v) => v.patientId === o.patient.id) ?? null;
      onChoose({ kind: 'patient', patient: o.patient, visit: today });
    } else onChoose({ kind: 'walkIn', name: o.name });
  };

  const onKeyDown = (e: KeyboardEvent<HTMLInputElement>) => {
    if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
      e.preventDefault();
      setOpen(true);
      const n = options.length;
      setHighlight((i) => (e.key === 'ArrowDown' ? (i + 1) % n : (i - 1 + n) % n));
    } else if (e.key === 'Enter') {
      e.preventDefault();
      const o = options[highlight];
      if (o) choose(o);
    } else if (e.key === 'Escape' && open) {
      e.preventDefault();
      e.stopPropagation();
      setOpen(false);
    }
  };

  if (chosen) {
    return (
      <div className="field grow counter-patient">
        <span className="field-label">Patient</span>
        <div className="counter-chip">
          <span>{describe(chosen)}</span>
          <button
            type="button"
            className="ghost"
            aria-label="Change patient"
            title="Change patient"
            onClick={() => onChoose(null)}
          >
            ✕
          </button>
        </div>
      </div>
    );
  }

  return (
    <div className="field grow counter-patient patient-picker">
      <label className="field-label" htmlFor="counter-patient">
        Patient <span className="field-note">F9 · token, name, phone or patient no. · Enter on no match bills a walk-in</span>
      </label>
      <input
        id="counter-patient"
        ref={inputRef}
        placeholder="Token, name, phone or patient no."
        value={query}
        autoComplete="off"
        role="combobox"
        aria-expanded={open}
        aria-controls="counter-patient-list"
        onChange={(e) => { setQuery(e.target.value); setHighlight(0); setOpen(true); }}
        onFocus={() => { setOpen(true); onOpen?.(); }}
        onBlur={() => setTimeout(() => setOpen(false), 150)}
        onKeyDown={onKeyDown}
      />
      {open && (
        <ul className="picker-results counter-patient-list" id="counter-patient-list" role="listbox">
          {options.map((o, i) => {
            const header = (i === 0 || options[i - 1].group !== o.group) && GROUP_TITLE[o.group];
            return (
              <li key={o.key}>
                {header && <div className="picker-group">{header}</div>}
                <button
                  type="button"
                  role="option"
                  aria-selected={i === highlight}
                  className={i === highlight ? 'active-match' : undefined}
                  onMouseEnter={() => setHighlight(i)}
                  onMouseDown={(e) => e.preventDefault()}
                  onClick={() => choose(o)}
                >
                  <OptionText option={o} />
                </button>
              </li>
            );
          })}
        </ul>
      )}
    </div>
  );
}

function OptionText({ option: o }: { option: Option }) {
  if (o.group === 'opd') {
    const v = o.visit;
    return (
      <span className="counter-option">
        <strong>Token {v.tokenCode}</strong> · {v.patientName}
        <span className="hint"> · {[v.patientNo, v.phone, v.doctorName].filter(Boolean).join(' · ')}</span>
        {v.billedNo
          ? <span className="badge paid">Billed {v.billedNo}</span>
          : v.prescriptionItems > 0
            ? <span className="badge unpaid">Rx {v.prescriptionItems} item{v.prescriptionItems === 1 ? '' : 's'}</span>
            : <span className="badge">{v.status === 'Completed' ? 'No Rx' : 'Not seen yet'}</span>}
      </span>
    );
  }
  if (o.group === 'ip') {
    const a = o.admission;
    return <span className="counter-option"><strong>{a.ipNo}</strong> · {a.patientName}<span className="hint"> · bed {a.bedNo} · {a.doctorName}</span></span>;
  }
  if (o.group === 'register') {
    const p = o.patient;
    return (
      <span className="counter-option">
        <strong>{p.patientNo}</strong> · {p.name}
        <span className="hint"> · {[p.phone, `${p.ageText} ${p.gender.charAt(0)}`].filter(Boolean).join(' · ')}</span>
      </span>
    );
  }
  return <span className="counter-option">↵ Bill to <strong>“{o.name}”</strong> as a walk-in (name only)</span>;
}

/** The chip's one line. */
function describe(c: CounterCustomer): string {
  switch (c.kind) {
    case 'visit': {
      const v = c.visit;
      return [v.patientName, v.patientNo, v.phone, `Token ${v.tokenCode}`, v.doctorName].filter(Boolean).join(' · ');
    }
    case 'patient': {
      const p = c.patient;
      return [p.name, p.patientNo, p.phone, c.visit ? `Token ${c.visit.tokenCode}` : null, c.visit?.doctorName]
        .filter(Boolean).join(' · ');
    }
    case 'admitted':
      return `${c.admission.patientName} · ${c.admission.ipNo} · bed ${c.admission.bedNo}`;
    case 'walkIn':
      return `${c.name} · walk-in`;
  }
}
