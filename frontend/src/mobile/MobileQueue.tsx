import { useCallback, useEffect, useMemo, useState } from 'react';
import { api, ApiError, openPdf } from '../api/client';
import type { Doctor, OpdDay, Visit, VisitPharmacyBill, VisitStatus } from '../api/types';
import { BookVisitDialog } from '../opd/BookVisitDialog';
import { CollectFeeDialog } from '../opd/CollectFeeDialog';
import { ReasonDialog } from '../shell/ReasonDialog';
import { useModalBehaviour } from '../shell/useModalBehaviour';
import { useLoad } from '../shell/useLoad';
import { WhatsAppSendButton } from '../shell/WhatsAppSendButton';
import { canCancel, feeText, isWaiting, localDate, noFeeReason, STATUS_CLASS, STATUS_TEXT, timeOf } from './rules';

/**
 * The OPD queue on a phone: the day's tokens as a list, waiting first. Tapping one opens its
 * actions as a sheet from the bottom. Booking, the fee and cancelling open the desktop's own
 * windows (shown full screen by mobile.css), so their rules are the same code.
 *
 * One call to open, as on the desktop: GET /api/visits/day. The doctors come from app start.
 * The consultation is not on the phone in this version.
 */
export function MobileQueue() {
  const [date, setDate] = useState(localDate);
  const [all, setAll] = useState<Visit[]>([]);
  const [medBills, setMedBills] = useState<Map<string, VisitPharmacyBill>>(new Map());
  const [doctors, setDoctors] = useState<Doctor[]>([]);
  const [doctorTab, setDoctorTab] = useState<string | null>(null);
  const [status, setStatus] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [openId, setOpenId] = useState<string | null>(null);
  const [booking, setBooking] = useState(false);
  const [collecting, setCollecting] = useState<Visit | null>(null);
  const [cancelling, setCancelling] = useState<Visit | null>(null);

  const refresh = useCallback(async (forDate: string) => {
    try {
      const day = await api.get<OpdDay>(`/api/visits/day?date=${forDate}`);
      if (day.visits) { setAll(day.visits); setError(null); }
      else setError('Could not load the queue.');
      setMedBills(new Map((day.pharmacyBills ?? []).map((b) => [b.visitId, b])));
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not load the queue.');
    }
  }, []);
  const refreshThisDay = useCallback(() => refresh(date), [refresh, date]);
  useLoad(refreshThisDay);

  useEffect(() => {
    void api.remembered<Doctor[]>('/api/doctors').then(setDoctors).catch(() => {
      // Only the doctor chips need it; without them the list shows everyone.
    });
  }, []);

  const { waiting, completed } = useMemo(() => {
    const mine = all.filter((v) => !doctorTab || v.doctorId === doctorTab);
    return { waiting: mine.filter(isWaiting), completed: mine.filter((v) => v.status === 'Completed') };
  }, [all, doctorTab]);

  // Always the visit as it stands in the latest list, never a copy held from before a refresh.
  const open = all.find((v) => v.id === openId) ?? null;

  const act = async (fn: () => Promise<unknown>, ok: string) => {
    setError(null);
    try {
      await fn();
      setStatus(ok);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'That did not work.');
    }
    await refresh(date);
  };

  const setStatusOf = (v: Visit, next: VisitStatus, message: string) => {
    setOpenId(null);
    void act(() => api.post(`/api/visits/${v.id}/status`, { status: next }), message);
  };

  const print = async (path: string, unavailable: string) => {
    setError(null);
    try {
      await openPdf(path);
    } catch (err) {
      setError(err instanceof ApiError && err.status === 400 ? unavailable : err instanceof ApiError ? err.message : String(err));
    }
  };

  const takeFee = (v: Visit) => {
    const why = noFeeReason(v);
    setOpenId(null);
    if (why) setStatus(why);
    else setCollecting(v);
  };

  const doctorsToday = doctors.filter((d) => all.some((v) => v.doctorId === d.id));

  const card = (v: Visit) => (
    <button type="button" key={v.id} className="m-card m-token" data-visit={v.id} onClick={() => setOpenId(v.id)}>
      <span className="m-row">
        <strong className="m-name">{v.patient.name}</strong>
        <span className="token">{v.tokenCode}</span>
      </span>
      <span className="m-sub">
        {v.patient.ageText} {v.patient.gender.charAt(0)} · {timeOf(v.scheduledOn)} · {v.doctor.name}
      </span>
      <span className="m-row">
        <span className={`status-chip ${STATUS_CLASS[v.status]}`}>{STATUS_TEXT[v.status]}</span>
        <span className={`badge ${v.feeSettled ? 'paid' : 'unpaid'}`}>{feeText(v)}</span>
      </span>
    </button>
  );

  return (
    <div className="m-page">
      <header className="m-head">
        <div className="m-row">
          <h1>OPD queue</h1>
          <input type="date" aria-label="Day" value={date} onChange={(e) => e.target.value && setDate(e.target.value)} />
        </div>
        {doctorsToday.length > 1 && (
          <div className="m-chips" role="tablist" aria-label="Doctor">
            <button type="button" role="tab" aria-selected={!doctorTab} className={!doctorTab ? 'm-chip on' : 'm-chip'} onClick={() => setDoctorTab(null)}>All</button>
            {doctorsToday.map((d) => (
              <button type="button" role="tab" key={d.id} aria-selected={doctorTab === d.id} className={doctorTab === d.id ? 'm-chip on' : 'm-chip'} onClick={() => setDoctorTab(d.id)}>{d.name}</button>
            ))}
          </div>
        )}
        <p className="m-sub">{waiting.length} waiting · {completed.length} completed</p>
      </header>

      {error && <p className="auth-error" role="alert">{error}</p>}
      {status && <p className="hint status-line" role="status">{status}</p>}

      <section className="m-list" aria-label="Waiting">
        {waiting.map(card)}
        {waiting.length === 0 && <p className="m-empty">Nobody waiting.</p>}
      </section>
      {completed.length > 0 && (
        <section className="m-list" aria-label="Completed">
          <h2 className="m-section">Completed</h2>
          {completed.map(card)}
        </section>
      )}

      <button type="button" className="primary m-fab" onClick={() => setBooking(true)}>+ Book visit</button>

      {open && (
        <TokenSheet
          visit={open}
          medBill={medBills.get(open.id) ?? null}
          onClose={() => setOpenId(null)}
          onFee={() => takeFee(open)}
          onStatus={(next, message) => setStatusOf(open, next, message)}
          onPrint={print}
          onCancel={() => { setOpenId(null); setCancelling(open); }}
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

      {collecting && (
        <CollectFeeDialog
          visit={collecting}
          onClose={() => setCollecting(null)}
          onCollected={async (message) => {
            setCollecting(null);
            await refresh(date);
            setStatus(message);
          }}
        />
      )}

      {cancelling && (
        <ReasonDialog
          title="Cancel token"
          question={`Cancel token ${cancelling.tokenCode} for ${cancelling.patient.name}?`}
          confirmLabel="Cancel token"
          placeholder="e.g. patient left without waiting"
          onClose={() => setCancelling(null)}
          onConfirm={async (reason) => {
            const v = cancelling;
            setCancelling(null);
            await act(() => api.post(`/api/visits/${v.id}/status`, { status: 'Cancelled', reason }), `Token ${v.tokenCode} cancelled.`);
          }}
        />
      )}
    </div>
  );
}

/** One token's actions, from the bottom of the screen. */
function TokenSheet({ visit: v, medBill, onClose, onFee, onStatus, onPrint, onCancel }: {
  visit: Visit;
  medBill: VisitPharmacyBill | null;
  onClose: () => void;
  onFee: () => void;
  onStatus: (next: VisitStatus, message: string) => void;
  onPrint: (path: string, unavailable: string) => Promise<void>;
  onCancel: () => void;
}) {
  const cardRef = useModalBehaviour(onClose);
  const [note, setNote] = useState<{ ok: boolean; text: string } | null>(null);
  const feeDue = v.canCollectFee && v.status !== 'Cancelled' && !v.feePaid;

  return (
    <div className="m-sheet-backdrop" onClick={onClose}>
      <div className="m-sheet" ref={cardRef} role="dialog" aria-modal="true" aria-label={`Token ${v.tokenCode}`} onClick={(e) => e.stopPropagation()}>
        <div className="m-sheet-grip" aria-hidden="true" />
        <div className="m-sheet-title">{v.patient.name} · {v.tokenCode}</div>
        <p className="m-sheet-sub">
          {v.doctor.name} · {timeOf(v.scheduledOn)} · {STATUS_TEXT[v.status]}
          {v.complaint ? ` · ${v.complaint}` : ''}
        </p>

        {feeDue && <button type="button" className="primary m-wide" onClick={onFee}>Take fee ₹{v.fee.toFixed(2)}</button>}

        <div className="m-grid">
          {v.status === 'Booked' && (
            <button type="button" onClick={() => onStatus('Waiting', `Token ${v.tokenCode} marked arrived.`)}>Arrived</button>
          )}
          {isWaiting(v) && (
            <button type="button" onClick={() => onStatus('Completed', `Token ${v.tokenCode} moved to completed.`)}>Complete</button>
          )}
          {v.status === 'Completed' && (
            <button type="button" onClick={() => onStatus('Waiting', `Token ${v.tokenCode} moved back to waiting.`)}>Reopen</button>
          )}
          {v.feeSettled && v.status !== 'Cancelled' && (
            <button type="button" onClick={() => void onPrint(`/api/print/receipt/${v.id}?reprint=true`, 'No receipt to print.')}>
              {v.feePaid ? 'Receipt' : 'Token slip'}
            </button>
          )}
          <button type="button" onClick={() => void onPrint(`/api/print/prescription/${v.id}`, `Could not print the slip for token ${v.tokenCode}.`)}>
            Rx pad
          </button>
          {v.status === 'Completed' && medBill && (
            <button type="button" onClick={() => void onPrint(`/api/print/bill/${medBill.saleId}?reprint=true`, 'No pharmacy bill to print.')}>
              Med bill
            </button>
          )}
        </div>

        <div className="m-wa">
          {v.feeSettled && v.status !== 'Cancelled' && (
            <WhatsAppSendButton kind="OpdReceipt" id={v.id} className="" label={v.feePaid ? 'WhatsApp receipt' : 'WhatsApp slip'} onResult={setNote} />
          )}
          {v.status !== 'Cancelled' && <WhatsAppSendButton kind="Prescription" id={v.id} className="" label="WhatsApp Rx" onResult={setNote} />}
        </div>
        {note && <p className={`hint ${note.ok ? 'whatsapp-ok' : 'whatsapp-failed'}`} role="status">{note.text}</p>}

        {canCancel(v) && <button type="button" className="danger m-wide" onClick={onCancel}>Cancel visit</button>}
        <button type="button" className="ghost m-wide" onClick={onClose}>Close</button>
      </div>
    </div>
  );
}
