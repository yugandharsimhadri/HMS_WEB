import { useState, type ReactNode } from 'react';
import { ClearAndCancel } from './ClearAndCancel';
import { ConfirmDialog } from './ConfirmDialog';
import { useModalBehaviour } from './useModalBehaviour';

/**
 * The window around every master record's form - a test, a vaccine, a package, a procedure:
 * its heading, the error line, and Save, Delete, Clear and Cancel in one order with the same
 * words. The fields are the editor's own, given as children.
 *
 * Delete asks first, on ConfirmDialog, which is also where a refusal shows ("already billed,
 * deactivate instead"). Leave `remove` out where the record is only ever deactivated.
 */
export function MasterEditorDialog({
  label, title, wide = false, error, busy, canSave = true, onSave, remove, onClear, onClose, children, after,
}: {
  /** What this is, for a screen reader: "Vaccine". */
  label: string;
  title: string;
  wide?: boolean;
  error: string | null;
  busy: boolean;
  /** False while the form is not yet safe to save - its list still loading, say. */
  canSave?: boolean;
  onSave: () => void;
  remove?: {
    question: string;
    /** What else goes with it, or is kept. */
    note?: string;
    run: () => Promise<void>;
  } | null;
  onClear: () => void;
  onClose: () => void;
  children: ReactNode;
  /** Lists that save on their own, under the form: inside it, their buttons would submit it. */
  after?: ReactNode;
}) {
  const cardRef = useModalBehaviour(onClose);
  const [confirming, setConfirming] = useState(false);

  const form = (
    <form className="overlay-body settings-form" onSubmit={(e) => { e.preventDefault(); onSave(); }}>
      {error && <p className="auth-error">{error}</p>}

      {children}

      <div className="overlay-actions">
        <button type="submit" disabled={busy || !canSave}>Save</button>
        {remove && (
          <button type="button" className="ghost" disabled={busy} onClick={() => setConfirming(true)}>
            Delete
          </button>
        )}
        <ClearAndCancel onClear={onClear} onCancel={onClose} busy={busy} />
      </div>
    </form>
  );

  return (
    <>
      <div className="overlay" role="dialog" aria-modal="true" aria-label={label}>
        <div className={wide ? 'overlay-card wide' : 'overlay-card'} ref={cardRef}>
          <div className="overlay-head">
            <h2>{title}</h2>
          </div>
          {after ? <div className="overlay-scroll">{form}{after}</div> : form}
        </div>
      </div>

      {confirming && remove && (
        <ConfirmDialog
          title={`Delete ${label.toLowerCase()}`}
          question={remove.question}
          confirmLabel="Delete it"
          onConfirm={remove.run}
          onClose={() => setConfirming(false)}
        >
          {remove.note && <p className="hint">{remove.note}</p>}
        </ConfirmDialog>
      )}
    </>
  );
}
