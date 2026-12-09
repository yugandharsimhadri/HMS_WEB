import { useState, type ReactNode } from 'react';
import { ApiError } from '../api/client';
import { useModalBehaviour } from './useModalBehaviour';

/**
 * Asks before a cancellation and takes the reason, which is required: every cancellation
 * goes into the audit log with who did it and why. The server refuses a blank reason too.
 */
export function ReasonDialog({ title, question, confirmLabel, placeholder, children, onConfirm, onClose }: {
  title: string;
  question: string;
  confirmLabel: string;
  placeholder?: string;
  /** Anything more to show above the reason - a warning, a choice. */
  children?: ReactNode;
  onConfirm: (reason: string) => Promise<void>;
  onClose: () => void;
}) {
  const cardRef = useModalBehaviour(onClose);
  const [reason, setReason] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const go = async () => {
    if (!reason.trim()) { setError('Say why - every cancellation is recorded with its reason.'); return; }
    setBusy(true);
    setError(null);
    try {
      await onConfirm(reason.trim());
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'That did not go through.');
      setBusy(false);
    }
  };

  return (
    <div className="overlay" role="dialog" aria-modal="true" aria-label={title}>
      <div className="overlay-card" ref={cardRef}>
        <div className="overlay-head"><h2>{title}</h2></div>
        <div className="overlay-body">
          {error && <p className="auth-error">{error}</p>}
          <p>{question}</p>
          {children}
          <div className="settings-row reason-row">
            <label htmlFor="cancel-reason">Reason <span className="field-note">required</span></label>
            <textarea
              id="cancel-reason"
              rows={2}
              autoFocus
              value={reason}
              onChange={(e) => setReason(e.target.value)}
              placeholder={placeholder ?? 'Why is this being cancelled?'}
            />
            <p className="hint">Recorded in the audit log with your name and the time.</p>
          </div>
        </div>
        <div className="overlay-actions">
          <button type="button" className="danger" disabled={busy} onClick={() => void go()}>{confirmLabel}</button>
          <button type="button" className="ghost" onClick={onClose}>Keep it</button>
        </div>
      </div>
    </div>
  );
}
