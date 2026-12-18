import { useGeneralSettings, useSettings } from '../settings/SettingsContext';
import { useCallback, useEffect, useMemo, useState, type ReactNode } from 'react';
import { useNavigate } from 'react-router-dom';
import { useAuth } from '../auth/AuthContext';
import { isReception } from '../auth/frontDesk';
import { api, ApiError, openPdf } from '../api/client';
import type { ClinicProfile, ClinicSession, Doctor, OpdDay, Visit, VisitPharmacyBill, VisitStatus } from '../api/types';
import { describeSession, isInSession, SESSIONS } from '../opd/session';
import { BookVisitDialog } from '../opd/BookVisitDialog';
import { CollectFeeDialog } from '../opd/CollectFeeDialog';
import { describeCombo, useHotkey } from '../shell/hotkeys';
import { ShortcutHints } from '../shell/ShortcutHints';
import { ReasonDialog } from '../shell/ReasonDialog';
import { WhatsAppSendButton } from '../shell/WhatsAppSendButton';
import { useLoad } from '../shell/useLoad';

/** How a status should read at a glance. The word still appears — colour
 *  alone would fail a colour-blind receptionist and a monochrome screen. */
const STATUS_CLASS: Record<VisitStatus, string> = {
  Booked: 's-booked',
  Waiting: 's-waiting',
  InConsultation: 's-consult',
  Completed: 's-done',
  Cancelled: 's-cancelled',
};

const STATUS_TEXT: Record<VisitStatus, string> = {
  Booked: 'Booked',
  Waiting: 'Waiting',
  InConsultation: 'In consultation',
  Completed: 'Completed',
  Cancelled: 'Cancelled',
};

const StatusChip = ({ status }: { status: VisitStatus }) => (
  <span className={`status-chip ${STATUS_CLASS[status]}`}>{STATUS_TEXT[status]}</span>
);

/** Still to be seen — everything that has not finished or been cancelled.
 * Mirrors the desktop's Visit.IsWaiting. */
const isWaiting = (v: Visit) =>
  v.status === 'Booked' || v.status === 'Waiting' || v.status === 'InConsultation';

/** A visit can be cancelled only while it is Booked or Waiting and nothing
 * has been taken for it. Mirrors Visit.CanCancel — the server refuses too. */
const canCancel = (v: Visit) => !v.feePaid && (v.status === 'Booked' || v.status === 'Waiting');

const today = () => new Date().toISOString().slice(0, 10);

export function OpdQueuePage() {
  const navigate = useNavigate();
  // The front desk books, marks arrivals and takes the fee; the consultation is the doctor's.
  const frontDesk = isReception(useAuth().session?.role);

  const [date, setDate] = useState(today);
  const [all, setAll] = useState<Visit[]>([]);
  /** The latest medicine bill raised against each of the day's visits, by visit id. */
  const [medBills, setMedBills] = useState<Map<string, VisitPharmacyBill>>(new Map());
  const [doctors, setDoctors] = useState<Doctor[]>([]);
  const [clinic, setClinic] = useState<ClinicProfile | null>(null);
  // Tiles vs rows is a Settings choice. Derived rather than held in state:
  // it is a straight read of a value the provider already has, and copying
  // it into local state only created a window where the two disagreed.
  const general = useGeneralSettings();
  // Which WhatsApp buttons exist - checked here too, so a tile counts only the buttons it shows.
  const { whatsApp } = useSettings();
  // The answer to the last WhatsApp send from a tile, shown under that tile's buttons.
  const [waNote, setWaNote] = useState<{ id: string; ok: boolean; text: string } | null>(null);
  const useTiles = general ? general.queueLayout === 'Tiles' : true;

  const [doctorTab, setDoctorTab] = useState<string | null>(null); // null = All
  const [session, setSession] = useState<ClinicSession>('FullDay');

  const [status, setStatus] = useState('');
  const [error, setError] = useState<string | null>(null);

  const [booking, setBooking] = useState(false);
  const [collectingFor, setCollectingFor] = useState<Visit | null>(null);

  // The keyboard's cursor. Held as an id, never as a row object: the list is
  // refetched after every action, and a held object goes stale the moment
  // anything changes underneath it.
  const [chosenId, setChosenId] = useState<string | null>(null);

  const refresh = useCallback(async (forDate: string) => {
    try {
      const day = await api.get<OpdDay>(`/api/visits/day?date=${forDate}`);
      if (day.visits) setAll(day.visits);
      else setError('Could not load the queue.');
      // Optional: without them the queue simply offers no Med bill button. Oldest first from
      // the server, so the last one kept for a visit is its latest bill.
      setMedBills(new Map((day.pharmacyBills ?? []).map((b) => [b.visitId, b])));
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not load the queue.');
    }
  }, []);

  useEffect(() => {
    void api.remembered<Doctor[]>('/api/doctors').then(setDoctors).catch(() => {
      // Optional enrichment: an empty list here costs a little typing, not
      // correctness, and no screen states anything about it being empty.
    });
    void api.remembered<ClinicProfile>('/api/settings/clinic').then(setClinic).catch(() => {
      // Optional enrichment: an empty list here costs a little typing, not
      // correctness, and no screen states anything about it being empty.
    });
  }, []);

  const refreshThisDay = useCallback(() => refresh(date), [refresh, date]);
  useLoad(refreshThisDay);

  // Split into the two columns for the chosen doctor and sitting. Visits
  // outside the sitting are counted rather than dropped: an afternoon
  // walk-in belongs to neither, and a queue that quietly loses somebody is
  // worse than one that says it is filtered.
  const { waiting, completed, hidden } = useMemo(() => {
    const w: Visit[] = [];
    const c: Visit[] = [];
    let h = 0;

    for (const v of all) {
      if (doctorTab && v.doctorId !== doctorTab) continue;

      if (clinic && !isInSession(clinic, session, v.scheduledOn)) {
        if (isWaiting(v) || v.status === 'Completed') h++;
        continue;
      }

      if (isWaiting(v)) w.push(v);
      else if (v.status === 'Completed') c.push(v);
    }

    return { waiting: w, completed: c, hidden: h };
  }, [all, doctorTab, session, clinic]);

  // Waiting first, then completed — the order the eye travels and therefore
  // the order Up and Down should travel too.
  const ordered = useMemo(() => [...waiting, ...completed], [waiting, completed]);

  // Keep a cursor on screen. If the selected visit filtered away - a doctor
  // tab changed, a sitting changed, it was cancelled - fall back to the top
  // rather than leaving the shortcuts pointed at nothing. Worked out while
  // rendering rather than corrected in an effect afterwards, so no render
  // ever has F-keys aimed at a visit that is no longer listed.
  const selectedId = ordered.some((v) => v.id === chosenId) ? chosenId : (ordered[0]?.id ?? null);

  const selected = useMemo(
    () => ordered.find((v) => v.id === selectedId) ?? null,
    [ordered, selectedId],
  );

  const move = useCallback(
    (delta: number) => {
      if (ordered.length === 0) return;
      const at = ordered.findIndex((v) => v.id === selectedId);
      const next = at === -1 ? 0 : (at + delta + ordered.length) % ordered.length;
      setChosenId(ordered[next].id);
      document
        .querySelector(`[data-visit="${ordered[next].id}"]`)
        ?.scrollIntoView({ block: 'nearest' });
    },
    [ordered, selectedId],
  );

  const subtitle = useMemo(() => {
    const when = new Date(`${date}T00:00:00`).toLocaleDateString(undefined, {
      weekday: 'short', day: '2-digit', month: 'short',
    });
    let line = `${waiting.length} waiting · ${completed.length} completed · ${when}`;
    if (session !== 'FullDay' && clinic) {
      line += ` · ${session} sitting, ${describeSession(clinic, session)}`;
      if (hidden > 0) line += ` · ${hidden} more today outside these hours`;
    }
    return line;
  }, [waiting.length, completed.length, date, session, clinic, hidden]);

  /** True when the action went through. Callers that go somewhere afterwards
   *  have to know: a refused status change used to leave the error on screen
   *  and open the consultation anyway. */
  const act = async (fn: () => Promise<void>, ok: string) => {
    setError(null);
    try {
      await fn();
      await refresh(date);
      setStatus(ok);
      return true;
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'That did not work.');
      await refresh(date);
      return false;
    }
  };

  const setStatusOf = (visit: Visit, next: VisitStatus, message: string) =>
    act(() => api.post(`/api/visits/${visit.id}/status`, { status: next }), message);

  const cancel = async (visit: Visit) => {
    if (!canCancel(visit)) {
      setStatus(
        visit.feePaid
          ? `Token ${visit.tokenCode} has already been paid and cannot be cancelled.`
          : `Token ${visit.tokenCode} is already ${visit.status.toLowerCase()}.`,
      );
      await refresh(date);
      return;
    }

    // Cancelling asks why, for the audit log.
    setCancelling(visit);
  };
  const [cancelling, setCancelling] = useState<Visit | null>(null);

  const consult = async (visit: Visit) => {
    // Moving to InConsultation before opening is what takes the tile out of
    // the "not started" state for anyone else looking at the queue. A visit
    // already in consultation is simply reopened — the doctor coming back to
    // their own patient is not a second consultation.
    if (visit.status === 'InConsultation') { navigate(`/consultation/${visit.id}`); return; }

    // The server refuses a second patient for the same doctor; without this
    // check the refusal was shown and the consultation opened regardless.
    const started = await act(
      () => api.post(`/api/visits/${visit.id}/status`, { status: 'InConsultation' }),
      `Token ${visit.tokenCode} in consultation.`,
    );
    if (started) navigate(`/consultation/${visit.id}`);
  };

  const collectFee = (visit: Visit) => {
    if (visit.isReview) {
      setStatus(`Token ${visit.tokenCode} is a review inside the doctor's OPD validity window — no fee is due.`);
      return;
    }
    if (visit.isPackageConsultation) {
      setStatus(`Token ${visit.tokenCode} is a health package's consultation, paid for on the package bill — no fee is due.`);
      return;
    }
    if (visit.feePaid) {
      setStatus(`Token ${visit.tokenCode} has already paid — use Receipt to reprint.`);
      return;
    }
    setCollectingFor(visit);
  };

  const print = async (path: string, unavailable: string) => {
    setError(null);
    try {
      await openPdf(path);
    } catch (err) {
      setStatus(err instanceof ApiError && err.status === 400 ? unavailable : String(err));
    }
  };

  // The counter's keys. Bound to the same functions the buttons call, so a
  // shortcut can never drift away from what the button does — and every one
  // of them refuses politely rather than silently when it does not apply.
  const G = 'OPD queue';
  useHotkey('f2', 'Book a visit', G, () => setBooking(true));
  useHotkey('arrowdown', 'Next in queue', G, () => move(1));
  useHotkey('arrowup', 'Previous in queue', G, () => move(-1));
  useHotkey('enter', 'Open consultation', G, () => {
    if (selected && isWaiting(selected)) void consult(selected);
  }, { enabled: !frontDesk });
  useHotkey('f4', 'Collect the fee', G, () => {
    if (selected) collectFee(selected);
  });
  useHotkey('f6', 'Mark arrived', G, () => {
    if (selected && selected.status === 'Booked') {
      void setStatusOf(selected, 'Waiting', `Token ${selected.tokenCode} marked arrived.`);
    }
  });
  useHotkey('f8', 'Move to completed', G, () => {
    if (selected && isWaiting(selected)) {
      void setStatusOf(selected, 'Completed', `Token ${selected.tokenCode} moved to completed.`);
    }
  });

  const actions = (visit: Visit, inTile = false) => {
    // On a tile a WhatsApp send is the mark beside the button that prints the same paper,
    // the pair taking one cell; in the table they stay two labelled buttons.
    const withWhatsApp = (print: ReactNode, send: ReactNode) =>
      inTile && send ? <span className="with-wa">{print}{send}</span> : <>{print}{send}</>;
    const waProps = inTile ? { iconOnly: true, onResult: (r: { ok: boolean; text: string }) => setWaNote({ id: visit.id, ...r }) } : {};
    return <div className="row-actions">
      {/* Every button says in full what it does when pointed at - on a narrow tile it is the quickest check. */}
      {visit.status === 'Booked' && (
        <button type="button" title="The patient has come in - move to Waiting (F6)" onClick={() => setStatusOf(visit, 'Waiting', `Token ${visit.tokenCode} marked arrived.`)}>
          Arrived
        </button>
      )}
      {isWaiting(visit) && !frontDesk && (
        <button type="button" title="Open the consultation (Enter)" onClick={() => consult(visit)}>Consult</button>
      )}
      {/* "Back to waiting" lives inside the consultation (beside Close), where a
          consultation opened on the wrong token is noticed - it took a whole row here. */}
      {isWaiting(visit) && (
        <button
          type="button"
          title="Move to Completed (F8)"
          onClick={() => setStatusOf(visit, 'Completed', `Token ${visit.tokenCode} moved to completed.`)}
        >
          Complete
        </button>
      )}
      {visit.status === 'Completed' && (
        <button
          type="button"
          title="Move the patient back to Waiting"
          onClick={() => setStatusOf(visit, 'Waiting', `Token ${visit.tokenCode} moved back to waiting.`)}
        >
          Reopen
        </button>
      )}
      {/* A missed or wrong line on a finished prescription is put right without
          sending the patient back to the waiting column. */}
      {visit.status === 'Completed' && !frontDesk && (
        <button type="button" title="Open the consultation to correct the prescription" onClick={() => navigate(`/consultation/${visit.id}`)}>
          Edit Rx
        </button>
      )}
      {/* A review inside the doctor's OPD validity window has no fee to take. */}
      {visit.canCollectFee && visit.status !== 'Cancelled' && (
        <button type="button" title="Take the consultation fee (F4)" onClick={() => collectFee(visit)}>Fee</button>
      )}
      {/* A review takes no money and gets no receipt number, but it still gets
          paper: a slip naming the doctor, the token and the receipt the fee was
          actually paid on. */}
      {visit.feeSettled && visit.status !== 'Cancelled' && withWhatsApp(
        <button
          type="button"
          title={visit.feePaid ? 'Print the fee receipt again' : 'Print the token slip'}
          onClick={() => print(`/api/print/receipt/${visit.id}?reprint=true`, 'No receipt to print.')}
        >
          {visit.feePaid ? 'Receipt' : 'Slip'}
        </button>,
        whatsApp?.bills && (
          <WhatsAppSendButton kind="OpdReceipt" id={visit.id} className="" label={visit.feePaid ? 'WhatsApp receipt' : 'WhatsApp slip'} {...waProps} />
        ),
      )}
      {/* Prints whether or not anything has been recorded, and whether or not
          the fee has been taken: a clinic asked to print the slip before the
          consultation and write on it during, so an empty one comes out as the
          letterhead, the vitals column and blank space under Rx to write in. */}
      {withWhatsApp(<button
        type="button"
        title="Print the prescription slip. Nothing recorded yet prints a blank one to write on."
        onClick={() => print(`/api/print/prescription/${visit.id}`, `Could not print the slip for token ${visit.tokenCode}.`)}
      >
        Rx
      </button>,
      visit.status !== 'Cancelled' && whatsApp?.prescriptions && (
        <WhatsAppSendButton kind="Prescription" id={visit.id} className="" label="WhatsApp Rx" {...waProps} />
      ))}
      {/* The pharmacy's receipt for this token's medicines, once they are billed. */}
      {visit.status === 'Completed' && medBills.get(visit.id) && withWhatsApp(
        <button
          type="button"
          title={`Pharmacy bill ${medBills.get(visit.id)!.billNo} · ₹${medBills.get(visit.id)!.netAmount.toFixed(2)}`}
          onClick={() => print(`/api/print/bill/${medBills.get(visit.id)!.saleId}?reprint=true`, 'No pharmacy bill to print.')}
        >
          Med bill
        </button>,
        whatsApp?.bills && (
          <WhatsAppSendButton kind="PharmacyBill" id={medBills.get(visit.id)!.saleId} className="" label="WhatsApp med bill" {...waProps} />
        ),
      )}
      {canCancel(visit) && (
        <button type="button" className="danger" title="Cancel the visit - asks why" onClick={() => cancel(visit)}>Cancel</button>
      )}
    </div>;
  };

  const tile = (visit: Visit) => (
    <div
      className={visit.id === selectedId ? 'tile selected-row' : 'tile'}
      key={visit.id}
      data-visit={visit.id}
      onClick={() => setChosenId(visit.id)}
    >
      {/* Name first, token on the right; age · time · doctor end to end underneath. */}
      <div className="tile-head">
        <strong className="tile-name" title={visit.patient.name}>{visit.patient.name}</strong>
        <span className="token">{visit.tokenCode}</span>
        <div className="hint tile-sub" title={`${visit.patient.ageText} ${visit.patient.gender} · ${visit.doctor.name}`}>
          {`${visit.patient.ageText} `}
          {visit.patient.gender.charAt(0)} ·{' '}
          {new Date(visit.scheduledOn).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })} ·{' '}
          {visit.doctor.name}
        </div>
      </div>
      {/* Status, complaint and the fee share one line, to keep the tile short. */}
      <div className="tile-meta">
        <StatusChip status={visit.status} />
        {visit.complaint && <span className="hint complaint" title={visit.complaint}>{visit.complaint}</span>}
        <span
          className={`badge ${visit.feeSettled ? 'paid' : 'unpaid'}`}
          title={visit.isReview ? "A review inside the doctor's OPD validity window — no fee is due."
            : visit.isPackageConsultation ? 'The consultation of a health package, paid for on the package bill.'
            : visit.feePaid && visit.feeConcession > 0
              ? `Fee ₹${visit.fee.toFixed(2)} less concession ₹${visit.feeConcession.toFixed(2)}${visit.feeConcessionReason ? ` (${visit.feeConcessionReason})` : ''}`
              : undefined}
        >
          {visit.isReview || visit.isPackageConsultation ? visit.feeBadge : visit.feePaid ? `₹${visit.feeNet.toFixed(2)} paid${visit.feeConcession > 0 ? '*' : ''}` : `₹${visit.fee.toFixed(2)}`}
        </span>
      </div>
      {actions(visit, true)}
      {waNote?.id === visit.id && (
        <p className={`hint wa-note ${waNote.ok ? 'whatsapp-ok' : 'whatsapp-failed'}`} role="status">{waNote.text}</p>
      )}
    </div>
  );

  const rows = (list: Visit[]) => (
    <table className="rc-6">
      <thead>
        <tr>
          <th>Token</th><th>Patient</th><th>Time</th><th>Doctor</th><th>Status</th><th>Fee</th><th>Actions</th>
        </tr>
      </thead>
      <tbody>
        {list.map((v) => (
          <tr
            key={v.id}
            data-visit={v.id}
            className={v.id === selectedId ? 'selected-row' : undefined}
            onClick={() => setChosenId(v.id)}
          >
            <td>{v.tokenCode}</td>
            <td>
              {v.patient.name}
              <span className="hint"> · {v.patient.ageText} {v.patient.gender.charAt(0)}</span>
            </td>
            <td>{new Date(v.scheduledOn).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })}</td>
            <td>{v.doctor.name}</td>
            <td><StatusChip status={v.status} /></td>
            <td className="num">{(v.feePaid ? v.feeNet : v.fee).toFixed(2)}{v.isReview ? ' (review)' : v.isPackageConsultation ? ' (package)' : v.feePaid ? ' (paid)' : ''}</td>
            <td>{actions(v)}</td>
          </tr>
        ))}
        {list.length === 0 && <tr><td colSpan={7}>Nobody here.</td></tr>}
      </tbody>
    </table>
  );

  const column = (title: string, list: Visit[]) => (
    <section className="card queue-column">
      <h2>{title} <span className="hint">({list.length})</span></h2>
      {useTiles ? (
        list.length === 0 ? <p className="hint">Nobody here.</p> : <div className="tiles">{list.map(tile)}</div>
      ) : (
        rows(list)
      )}
    </section>
  );

  return (
    <div className="page wide">
      <div className="page-head">
        <div>
          <h1>OPD Queue</h1>
          <p className="hint">{subtitle}</p>
        </div>
        <div className="inline-form">
          <input type="date" value={date} onChange={(e) => setDate(e.target.value)} />
          <select value={session} onChange={(e) => setSession(e.target.value as ClinicSession)}>
            {SESSIONS.map((s) => <option key={s.id} value={s.id}>{s.label}</option>)}
          </select>
          {/* A link rather than a button, and a new tab rather than a route
              change: the whole point of the waiting-room screen is that it sits
              on the second display while this one carries on working. */}
          <a
            className="button ghost"
            href="/tv"
            target="_blank"
            rel="noopener"
            title="Opens the waiting-room board in its own tab — drag it onto the television and press Full screen"
          >
            Waiting-room screen ↗
          </a>
          <button type="button" className="primary" onClick={() => setBooking(true)}>
            Book visit <span className="kbd">{describeCombo('f2')}</span>
          </button>
        </div>
      </div>

      {/* One tab per doctor rather than a column repeated on every row — the
          duplication that dominated the old desktop screen. */}
      <div className="tabs">
        <button
          type="button"
          className={doctorTab === null ? 'tab active' : 'tab'}
          onClick={() => setDoctorTab(null)}
        >
          All doctors
        </button>
        {doctors.map((d) => (
          <button
            key={d.id}
            type="button"
            className={doctorTab === d.id ? 'tab active' : 'tab'}
            onClick={() => setDoctorTab(d.id)}
          >
            {d.name}
          </button>
        ))}
      </div>

      {error && <p className="auth-error">{error}</p>}
      {status && <p className="hint status-line">{status}</p>}

      <div className="queue-columns">
        {column('Waiting', waiting)}
        {column('Completed', completed)}
      </div>

      <ShortcutHints keys={[['arrowup arrowdown', 'move'], ...(frontDesk ? [] : [['enter', 'consult'] as [string, string]]), ['f4', 'fee'], ['f6', 'arrived'], ['f8', 'complete'], ['f2', 'book visit']]} />

      {cancelling && (
        <ReasonDialog
          title="Cancel token"
          question={`Cancel token ${cancelling.tokenCode} for ${cancelling.patient.name}?`}
          confirmLabel="Cancel token"
          placeholder="e.g. patient left without waiting"
          onClose={() => setCancelling(null)}
          onConfirm={async (reason) => {
            const visit = cancelling;
            setCancelling(null);
            await act(() => api.post(`/api/visits/${visit.id}/status`, { status: 'Cancelled', reason }), `Token ${visit.tokenCode} cancelled.`);
          }}
        />
      )}

      {booking && (
        <BookVisitDialog
          doctors={doctors}
          preferredDoctorId={doctorTab}
          date={date}
          onClose={() => setBooking(false)}
          onBooked={async (message) => {
            setBooking(false);
            await refresh(date);
            setStatus(message);
          }}
        />
      )}

      {collectingFor && (
        <CollectFeeDialog
          visit={collectingFor}
          onClose={() => setCollectingFor(null)}
          onCollected={async (message) => {
            setCollectingFor(null);
            await refresh(date);
            setStatus(message);
          }}
        />
      )}
    </div>
  );
}
