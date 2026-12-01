import { useState } from 'react';
import { api, ApiError } from '../api/client';
import type { ClinicDocumentKind, Patient, WhatsAppSendResult } from '../api/types';
import { useSettings } from '../settings/SettingsContext';

/**
 * "Send on WhatsApp" beside a bill, receipt or prescription print button.
 *
 * Renders nothing unless WhatsApp is on for the clinic (platform support) and
 * the clinic has chosen bills or prescriptions on WhatsApp (Settings >
 * Features). The server builds the same PDF the print button opens and sends
 * it to the number on the patient's record; only the kind and id go from here.
 */
export function WhatsAppSendButton({ kind, id, className = 'ghost', label = 'Send on WhatsApp', prepare }: {
  kind: ClinicDocumentKind;
  /** The visit, sale, bill, dental payment, admission (IP bill) or IP payment. */
  id: string | null | undefined;
  className?: string;
  label?: string;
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
    } catch (err) {
      setResult({ id, ok: false, text: err instanceof ApiError ? err.message : 'Could not send it on WhatsApp.' });
    } finally {
      setSendingFor(null);
    }
  };

  const shown = result?.id === id ? result : null;
  return (
    <span className="whatsapp-send">
      <button type="button" className={className} disabled={sendingFor === id} onClick={() => void send()} aria-label={label}
              title={whatsApp?.logOnly ? 'WhatsApp is not set up on the server yet: this is only written to its log.' : undefined}>
        {sendingFor === id ? 'Sending…' : label}
      </button>
      {shown && <span className={shown.ok ? 'hint whatsapp-ok' : 'hint whatsapp-failed'} role="status">{shown.text}</span>}
    </span>
  );
}

/** The limit WhatsApp (and SivaCom) put on one template value. */
const MAX_MESSAGE = 200;

/**
 * "WhatsApp message" for the selected patient: staff type one line and it goes
 * out on the approved "common" template - "Hello {name}, {message} Thank you,
 * Sivayaan Technologies." Shown whenever WhatsApp is on for the clinic.
 */
export function WhatsAppMessageButton({ patient }: { patient: Patient }) {
  const { whatsApp } = useSettings();
  const [open, setOpen] = useState(false);
  const [text, setText] = useState('');
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState<{ patientId: string; ok: boolean; text: string } | null>(null);

  if (!whatsApp?.available) return null;

  const send = async () => {
    setBusy(true);
    try {
      const r = await api.post<WhatsAppSendResult>('/api/whatsapp/message', { patientId: patient.id, text });
      setResult({ patientId: patient.id, ok: r.sent, text: r.message });
      if (r.sent) { setText(''); setOpen(false); }
    } catch (err) {
      setResult({ patientId: patient.id, ok: false, text: err instanceof ApiError ? err.message : 'Could not send the message.' });
    } finally {
      setBusy(false);
    }
  };

  const shown = result?.patientId === patient.id ? result : null;
  return (
    <span className="whatsapp-send">
      <button type="button" className="ghost" disabled={!patient.phone} onClick={() => setOpen(!open)}
              title={patient.phone ? undefined : 'No phone number on file'}>
        WhatsApp message
      </button>
      {shown && !open && <span className={shown.ok ? 'hint whatsapp-ok' : 'hint whatsapp-failed'} role="status">{shown.text}</span>}
      {open && (
        <span className="whatsapp-compose">
          <span className="hint">Hello {patient.name},</span>
          <input
            autoFocus
            value={text}
            maxLength={MAX_MESSAGE}
            placeholder="Your report is ready for collection."
            onChange={(e) => setText(e.target.value)}
            onKeyDown={(e) => { if (e.key === 'Enter' && text.trim() && !busy) { e.preventDefault(); void send(); } }}
            aria-label={`Message to ${patient.name}`}
          />
          <span className="hint">Thank you, Sivayaan Technologies. · {text.length}/{MAX_MESSAGE}</span>
          <button type="button" className="primary" disabled={busy || !text.trim()} onClick={() => void send()}>
            {busy ? 'Sending…' : 'Send'}
          </button>
          <button type="button" className="ghost" onClick={() => setOpen(false)}>Cancel</button>
          {shown && !shown.ok && <span className="hint whatsapp-failed" role="status">{shown.text}</span>}
        </span>
      )}
    </span>
  );
}
