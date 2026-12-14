import { useLayoutEffect, useRef, useState, type ReactNode } from 'react';
import { ApiError } from '../api/client';
import { useModalBehaviour } from './useModalBehaviour';

/**
 * Asks before something that cannot be undone but carries no reason — deleting
 * a master row, dropping a line from a list. A cancellation of money or of
 * care uses ReasonDialog instead: those are recorded in the audit log with a
 * reason, and this dialog takes none.
 *
 * It exists because `window.confirm` cannot be used here. It ignores the
 * theme, it cannot carry a reason or a word of explanation, and an automated
 * browser suppresses it — so a guarded action silently does nothing, which is
 * how one shipped untested.
 *
 * Focus opens on "Keep it", not on the destructive button, so Enter on a
 * dialog the user did not read keeps the row.
 */
export function ConfirmDialog({
  title,
  question,
  confirmLabel,
  cancelLabel = 'Keep it',
  children,
  onConfirm,
  onClose,
}: {
  title: string;
  question: string;
  confirmLabel: string;
  cancelLabel?: string;
  /** Anything more to show under the question — what else goes, what is kept. */
  children?: ReactNode;
  /**
   * Throw to keep the dialog open with the message on it, which is where the
   * eye already is; resolve and it closes itself.
   */
  onConfirm: () => Promise<void>;
  onClose: () => void;
}) {
  const cardRef = useModalBehaviour(onClose);
  const keepRef = useRef<HTMLButtonElement>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  // Focus the safe button, not the destructive one. `autoFocus` was not
  // enough — the dialog opened with "Delete it" focused, so a stray Enter on
  // a dialog nobody read would have deleted the row. A layout effect runs
  // before useModalBehaviour's, which then sees focus already inside the card
  // and leaves it alone.
  //
  // Run again when the work finishes, for the refused case: the button that
  // was clicked goes disabled while the call is in flight, which drops focus
  // to the document — and then Escape no longer reaches this dialog, because
  // the hook only acts on keys pressed inside the card.
  useLayoutEffect(() => { if (!busy) keepRef.current?.focus(); }, [busy]);

  const go = async () => {
    setBusy(true);
    setError(null);
    try {
      await onConfirm();
      onClose();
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
        </div>
        <div className="overlay-actions">
          <button type="button" className="danger" disabled={busy} onClick={() => void go()}>
            {confirmLabel}
          </button>
          <button type="button" className="ghost" disabled={busy} ref={keepRef} onClick={onClose}>
            {cancelLabel}
          </button>
        </div>
      </div>
    </div>
  );
}
