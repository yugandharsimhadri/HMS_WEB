import { useState } from 'react';
import { api, ApiError } from '../api/client';
import type { Appointment, ClinicDocumentKind, WhatsAppSendResult } from '../api/types';
import { useSettings } from '../settings/SettingsContext';
import { IconWhatsApp } from './icons';

/**
 * "Send on WhatsApp" beside a bill, receipt or prescription print button.
 *
 * Renders nothing unless WhatsApp is on for the clinic (platform support) and
 * the clinic has chosen bills or prescriptions on WhatsApp (Settings >
 * Features). The server builds the same PDF the print button opens and sends
 * it to the number on the patient's record; only the kind and id go from here.
 */
export function WhatsAppSendButton({ kind, id, className = 'ghost', label = 'Send on WhatsApp', iconOnly = false, onResult, prepare }: {
  kind: ClinicDocumentKind;
  /** The visit, sale, bill, dental payment, admission (IP bill) or IP payment. */
  id: string | null | undefined;
  className?: string;
  label?: string;
  /** Where there is no room (a queue tile): only the WhatsApp mark is shown; `label` stays
   *  the button's name and tooltip. */
  iconOnly?: boolean;
  /** Given, the "sent" / "failed" answer goes here instead of beside the button. */
  onResult?: (result: { ok: boolean; text: string }) => void;
  /** Runs first - a screen with unsaved edits saves them, so what is sent is what is on screen.
   *  Returning false stops the send (the screen has already said why). */
  prepare?: () => Promise<boolean>;
}) {
  const { whatsApp } = useSettings();
  const [sendingFor, setSendingFor] = useState<string | null>(null);
  // Kept with the id it is about, so moving to another bill does not show the last one's answer.
  const [result, setResult] = useState<{ id: string; ok: boolean; text: string } | null>(null);

  const allowed = kind === 'Prescription' ? whatsApp?.prescriptions : whatsApp?.bills;
  if (!allowed || !id) return null;

  const send = async () => {
    setSendingFor(id);
    setResult(null);
    try {
      if (prepare && !(await prepare())) return;
      const r = await api.post<WhatsAppSendResult>('/api/whatsapp/documents', { kind, id });
      setResult({ id, ok: r.sent, text: r.message });
      onResult?.({ ok: r.sent, text: r.message });
    } catch (err) {
      const text = err instanceof ApiError ? err.message : 'Could not send it on WhatsApp.';
      setResult({ id, ok: false, text });
      onResult?.({ ok: false, text });
    } finally {
      setSendingFor(null);
    }
  };

  const shown = result?.id === id ? result : null;
  return (
    <span className="whatsapp-send">
      <button type="button" className={iconOnly ? `${className} wa-icon`.trim() : className} disabled={sendingFor === id} onClick={() => void send()} aria-label={label}
              title={whatsApp?.logOnly ? 'WhatsApp is not set up on the server yet: this is only written to its log.' : iconOnly ? label : undefined}>
        {iconOnly ? <IconWhatsApp /> : sendingFor === id ? 'Sending…' : label}
      </button>
      {shown && !onResult && <span className={shown.ok ? 'hint whatsapp-ok' : 'hint whatsapp-failed'} role="status">{shown.text}</span>}
    </span>
  );
}

/**
 * "WhatsApp welcome" for a booked appointment: the fixed welcome on the approved
 * "common" template - "Hello {name}, Welcome to {clinic}. Your appointment with
 * {doctor} is booked for {day} at {time}." Nothing is typed. For a clinic that
 * does not send it automatically on booking (Settings > Features), or to send
 * it again. Shown whenever WhatsApp is on for the clinic.
 */
export function WhatsAppWelcomeButton({ appointment, onSent }: {
  appointment: Appointment;
  onSent?: () => void;
}) {
  const { whatsApp } = useSettings();
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState<{ id: string; ok: boolean; text: string } | null>(null);

  if (!whatsApp?.available || appointment.status !== 'Scheduled') return null;

  const send = async () => {
    setBusy(true);
    try {
      const r = await api.post<WhatsAppSendResult>(`/api/appointments/${appointment.id}/welcome`);
      setResult({ id: appointment.id, ok: r.sent, text: r.message });
      if (r.sent) onSent?.();
    } catch (err) {
      setResult({ id: appointment.id, ok: false, text: err instanceof ApiError ? err.message : 'Could not send the welcome.' });
    } finally {
      setBusy(false);
    }
  };

  const shown = result?.id === appointment.id ? result : null;
  return (
    <span className="whatsapp-send">
      <button type="button" className="ghost" disabled={busy || !appointment.patientPhone}
              onClick={(e) => { e.stopPropagation(); void send(); }}
              title={!appointment.patientPhone ? 'No phone number on file'
                : whatsApp.logOnly ? 'WhatsApp is not set up on the server yet: this is only written to its log.' : undefined}>
        {busy ? 'Sending…' : appointment.welcomeSentAt ? 'Resend welcome' : 'WhatsApp welcome'}
      </button>
      {shown && <span className={shown.ok ? 'hint whatsapp-ok' : 'hint whatsapp-failed'} role="status">{shown.text}</span>}
    </span>
  );
}
