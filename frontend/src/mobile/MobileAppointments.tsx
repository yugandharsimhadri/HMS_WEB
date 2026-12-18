import { useCallback, useEffect, useMemo, useState } from 'react';
import { api, ApiError, openPdf } from '../api/client';
import type { Appointment, AppointmentModuleContext, BookAppointmentResult, CheckInResult, Doctor, PatientLookup } from '../api/types';
import { PatientEditorDialog } from '../opd/PatientEditorDialog';
import { useGeneralSettings } from '../settings/SettingsContext';
import { PatientPicker } from '../shell/PatientPicker';
import { ReasonDialog } from '../shell/ReasonDialog';
import { useLoad } from '../shell/useLoad';
import { useModalBehaviour } from '../shell/useModalBehaviour';
import { usePatientSearch } from '../shell/usePatientSearch';
import { WhatsAppWelcomeButton } from '../shell/WhatsAppSendButton';
import { localDate, timeOf } from './rules';

const CONTEXT_LABELS: Record<AppointmentModuleContext, string> = {
  General: 'General (OPD)',
  Pediatrics: 'Pediatrics',
  Dentist: 'Dentist',
  PathologyLab: 'Pathology Lab',
};

const tomorrow = () => {
  const d = new Date();
  d.setDate(d.getDate() + 1);
  return localDate(d);
};

/**
 * Appointments on a phone: a day's list, a sheet of actions for one (check in, slip, WhatsApp
 * welcome, reschedule, cancel with a reason), and booking as a screen of its own. The same
 * endpoints as the desktop screen (pages/AppointmentsPage.tsx), and the same messages.
 */
export function MobileAppointments() {
  const [date, setDate] = useState(localDate);
  const [list, setList] = useState<Appointment[]>([]);
  const [doctors, setDoctors] = useState<Doctor[]>([]);
  const [status, setStatus] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [openId, setOpenId] = useState<string | null>(null);
  const [cancelling, setCancelling] = useState<Appointment | null>(null);
  const [booking, setBooking] = useState(false);

  const loadDay = useCallback(async (forDate: string) => {
    try {
      setList(await api.get<Appointment[]>(`/api/appointments?date=${forDate}`));
      setError(null);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "Could not load the day's appointments.");
    }
  }, []);
  const loadThisDay = useCallback(() => loadDay(date), [loadDay, date]);
  useLoad(loadThisDay);

  useEffect(() => {
    void api.remembered<Doctor[]>('/api/doctors').then(setDoctors).catch(() => {
      // Booking says "Select a doctor" if this never arrives.
    });
  }, []);

  const open = list.find((a) => a.id === openId) ?? null;

  const run = async (fn: () => Promise<string>) => {
    setError(null);
    try {
      setStatus(await fn());
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'That did not go through.');
    }
    await loadDay(date);
  };

  const checkIn = (a: Appointment) => {
    setOpenId(null);
    void run(async () => {
      const r = await api.post<CheckInResult>(`/api/appointments/${a.id}/check-in`);
      if (r.dentalSitting) return `${r.patientName} checked in — token ${r.tokenCode}, dental sitting on an open case, no consultation fee.`;
      return r.isReview
        ? `${r.patientName} checked in — token ${r.tokenCode}, review, no fee due.`
        : r.packageName
          ? `${r.patientName} checked in — token ${r.tokenCode}, package consultation (${r.packageName}), no fee due.`
          : `${r.patientName} checked in — token ${r.tokenCode}.`;
    });
  };

  const reschedule = (a: Appointment, newDate: string, newTime: string) => {
    setOpenId(null);
    // An empty time keeps the slot's original hour.
    const time = newTime || new Date(a.scheduledOn).toTimeString().slice(0, 5);
    void run(async () => {
      const moved = await api.post<Appointment>(`/api/appointments/${a.id}/reschedule`, {
        scheduledOn: `${newDate}T${time}:00`,
        durationMinutes: null,
      });
      return `${a.patientName} moved to ${new Date(moved.scheduledOn).toLocaleDateString()} ${timeOf(moved.scheduledOn)} (${moved.appointmentNo}).`;
    });
  };

  const printSlip = async (id: string) => {
    try {
      await openPdf(`/api/print/appointment/${id}`);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not open the slip.');
    }
  };

  if (booking) {
    return (
      <BookAppointment
        doctors={doctors}
        onClose={() => setBooking(false)}
        onBooked={async (message, bookedFor) => {
          setBooking(false);
          setStatus(message);
          if (bookedFor === date) await loadDay(date);
        }}
      />
    );
  }

  return (
    <div className="m-page">
      <header className="m-head">
        <div className="m-row">
          <h1>Appointments</h1>
          <input type="date" aria-label="Day" value={date} onChange={(e) => e.target.value && setDate(e.target.value)} />
        </div>
        <p className="m-sub">{list.length === 0 ? 'Nothing booked for this day' : `${list.length} appointment(s)`}</p>
      </header>

      {error && <p className="auth-error" role="alert">{error}</p>}
      {status && <p className="hint status-line" role="status">{status}</p>}

      <section className="m-list" aria-label="Appointments">
        {list.map((a) => (
          <button type="button" key={a.id} className="m-card" onClick={() => setOpenId(a.id)}>
            <span className="m-row">
              <strong className="m-name">{a.patientName}</strong>
              <span>{timeOf(a.scheduledOn)}</span>
            </span>
            <span className="m-sub">{a.doctorName} · {CONTEXT_LABELS[a.moduleContext]}{a.reason ? ` · ${a.reason}` : ''}</span>
            <span className="m-row">
              <span className="badge">{a.status}</span>
              <span className="m-sub">{a.appointmentNo}</span>
            </span>
          </button>
        ))}
      </section>

      <button type="button" className="primary m-fab" onClick={() => setBooking(true)}>+ Book appointment</button>

      {open && (
        <AppointmentSheet
          appointment={open}
          onClose={() => setOpenId(null)}
          onCheckIn={() => checkIn(open)}
          onSlip={() => void printSlip(open.id)}
          onWelcomeSent={() => void loadDay(date)}
          onReschedule={(d, t) => reschedule(open, d, t)}
          onCancel={() => { setOpenId(null); setCancelling(open); }}
        />
      )}

      {cancelling && (
        <ReasonDialog
          title="Cancel appointment"
          question={`Cancel ${cancelling.patientName}'s appointment at ${timeOf(cancelling.scheduledOn)}?`}
          confirmLabel="Cancel appointment"
          placeholder="e.g. patient asked to cancel"
          onClose={() => setCancelling(null)}
          onConfirm={async (reason) => {
            const a = cancelling;
            setCancelling(null);
            await run(async () => {
              await api.post(`/api/appointments/${a.id}/cancel`, { reason });
              return `${a.patientName}'s appointment cancelled.`;
            });
          }}
        />
      )}
    </div>
  );
}

function AppointmentSheet({ appointment: a, onClose, onCheckIn, onSlip, onWelcomeSent, onReschedule, onCancel }: {
  appointment: Appointment;
  onClose: () => void;
  onCheckIn: () => void;
  onSlip: () => void;
  onWelcomeSent: () => void;
  onReschedule: (date: string, time: string) => void;
  onCancel: () => void;
}) {
  const cardRef = useModalBehaviour(onClose);
  const [moving, setMoving] = useState(false);
  const [newDate, setNewDate] = useState('');
  const [newTime, setNewTime] = useState('');
  const [error, setError] = useState<string | null>(null);
  const scheduled = a.status === 'Scheduled';

  return (
    <div className="m-sheet-backdrop" onClick={onClose}>
      <div className="m-sheet" ref={cardRef} role="dialog" aria-modal="true" aria-label={a.appointmentNo} onClick={(e) => e.stopPropagation()}>
        <div className="m-sheet-grip" aria-hidden="true" />
        <div className="m-sheet-title">{a.patientName} · {timeOf(a.scheduledOn)}</div>
        <p className="m-sheet-sub">{a.appointmentNo} · {a.doctorName} · {a.status}{a.patientPhone ? ` · ${a.patientPhone}` : ''}</p>

        {scheduled && <button type="button" className="primary m-wide" onClick={onCheckIn}>Check in</button>}
        <div className="m-grid">
          <button type="button" onClick={onSlip}>Slip</button>
          {a.patientPhone && <a className="button" href={`tel:${a.patientPhone}`}>Call</a>}
          {scheduled && <button type="button" onClick={() => setMoving((m) => !m)}>Reschedule</button>}
        </div>
        <div className="m-wa"><WhatsAppWelcomeButton appointment={a} onSent={onWelcomeSent} /></div>

        {moving && (
          <div className="m-form">
            <label className="field">
              <span className="field-label">New date</span>
              <input type="date" value={newDate} onChange={(e) => setNewDate(e.target.value)} />
            </label>
            <label className="field">
              <span className="field-label">New time <span className="field-note">blank keeps {timeOf(a.scheduledOn)}</span></span>
              <input type="time" value={newTime} onChange={(e) => setNewTime(e.target.value)} />
            </label>
            {error && <p className="auth-error" role="alert">{error}</p>}
            <button type="button" className="m-wide" onClick={() => (newDate ? onReschedule(newDate, newTime) : setError('Enter the new date.'))}>Move appointment</button>
          </div>
        )}

        {scheduled && <button type="button" className="danger m-wide" onClick={onCancel}>Cancel appointment</button>}
        <button type="button" className="ghost m-wide" onClick={onClose}>Close</button>
      </div>
    </div>
  );
}

/** Booking, as a screen of its own: who, when and with whom, what for. */
function BookAppointment({ doctors, onClose, onBooked }: {
  doctors: Doctor[];
  onClose: () => void;
  onBooked: (message: string, bookedFor: string) => Promise<void>;
}) {
  const general = useGeneralSettings();
  const [patient, setPatient] = useState<PatientLookup | null>(null);
  const [adding, setAdding] = useState(false);
  const [chosenDoctor, setChosenDoctor] = useState('');
  const [chosenContext, setChosenContext] = useState<AppointmentModuleContext>('General');
  const [day, setDay] = useState(tomorrow);
  const [time, setTime] = useState('10:00');
  const [duration, setDuration] = useState('15');
  const [reason, setReason] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const { search, setSearch, matches, reset } = usePatientSearch({ onSingleMatch: setPatient });

  // The first doctor until one is picked; a doctor who has gone from the list is not kept.
  const doctorId = doctors.some((d) => d.id === chosenDoctor) ? chosenDoctor : (doctors[0]?.id ?? '');

  /** Only modules that are on: booking against one that is off is refused by the server. */
  const contexts = useMemo(() => {
    if (!general) return ['General'] as AppointmentModuleContext[];
    const on: AppointmentModuleContext[] = [];
    if (general.opdEnabled) on.push('General');
    if (general.pediatricsEnabled) on.push('Pediatrics');
    if (general.dentistEnabled) on.push('Dentist');
    if (general.pathologyLabEnabled) on.push('PathologyLab');
    return on;
  }, [general]);
  const context = contexts.includes(chosenContext) ? chosenContext : (contexts[0] ?? chosenContext);

  const book = async (print: boolean) => {
    setError(null);
    if (!patient) { setError('Select a patient, or add a new one.'); return; }
    if (!doctorId) { setError('Select a doctor.'); return; }
    if (!day) { setError('Enter a valid date.'); return; }
    setBusy(true);
    try {
      // Naive local date-time, never toISOString(): the server keeps clinic-local times.
      const { appointment: saved, welcome } = await api.post<BookAppointmentResult>('/api/appointments', {
        patientId: patient.id,
        doctorId,
        scheduledOn: `${day}T${time || '00:00'}:00`,
        durationMinutes: Number(duration) > 0 ? Number(duration) : 15,
        moduleContext: context,
        reason: reason.trim() || null,
        notes: null,
      });
      const welcomeNote = !welcome ? '' : welcome.sent ? ' WhatsApp welcome sent.' : ` WhatsApp welcome not sent: ${welcome.message}`;
      if (print) await openPdf(`/api/print/appointment/${saved.id}`);
      await onBooked(`${saved.appointmentNo} booked for ${new Date(saved.scheduledOn).toLocaleDateString()} ${timeOf(saved.scheduledOn)}.${welcomeNote}`, day);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not book the appointment.');
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="m-page">
      <header className="m-head">
        <div className="m-row m-back-row">
          <button type="button" className="ghost m-back" onClick={onClose} aria-label="Back to the appointments">‹</button>
          <h1 className="m-grow">Book appointment</h1>
        </div>
      </header>

      <div className="m-form">
        <div className="field">
          <span className="field-label">Who is coming</span>
          {patient ? (
            <div className="m-card m-picked">
              <span><strong>{patient.name}</strong> · {patient.ageText} {patient.gender.charAt(0)}{patient.phone ? ` · ${patient.phone}` : ''}</span>
              <button type="button" className="ghost" onClick={() => { setPatient(null); reset(); }}>Change</button>
            </div>
          ) : (
            <PatientPicker
              group="Appointments"
              search={search}
              onSearchChange={setSearch}
              matches={matches}
              onPick={(p) => { setPatient(p); reset(); }}
              onNewPatient={() => setAdding(true)}
              label={(p) => <>{p.name} · {p.ageText} {p.gender.charAt(0)}{p.phone && ` · ${p.phone}`}</>}
            />
          )}
        </div>
        <label className="field">
          <span className="field-label">For</span>
          <select value={context} onChange={(e) => setChosenContext(e.target.value as AppointmentModuleContext)}>
            {contexts.map((c) => <option key={c} value={c}>{CONTEXT_LABELS[c]}</option>)}
          </select>
        </label>
        <label className="field">
          <span className="field-label">Doctor</span>
          <select value={doctorId} onChange={(e) => setChosenDoctor(e.target.value)}>
            {doctors.map((d) => <option key={d.id} value={d.id}>{d.name}</option>)}
          </select>
        </label>
        <div className="m-two">
          <label className="field">
            <span className="field-label">Date</span>
            <input type="date" value={day} onChange={(e) => setDay(e.target.value)} />
          </label>
          <label className="field">
            <span className="field-label">Time</span>
            <input type="time" value={time} onChange={(e) => setTime(e.target.value)} />
          </label>
        </div>
        <label className="field">
          <span className="field-label">Duration (minutes)</span>
          <input type="number" inputMode="numeric" min={1} value={duration} onChange={(e) => setDuration(e.target.value)} />
        </label>
        <label className="field">
          <span className="field-label">Reason</span>
          <input value={reason} onChange={(e) => setReason(e.target.value)} />
        </label>

        {error && <p className="auth-error" role="alert">{error}</p>}
        <button type="button" className="primary m-wide" disabled={busy} onClick={() => void book(false)}>Book appointment</button>
        <button type="button" className="m-wide" disabled={busy} onClick={() => void book(true)}>Book and print the slip</button>
      </div>

      {adding && (
        <PatientEditorDialog
          existing={null}
          onClose={() => setAdding(false)}
          onSaved={(_message, saved) => {
            if (saved) setPatient(saved);
            setAdding(false);
            reset();
          }}
        />
      )}
    </div>
  );
}
