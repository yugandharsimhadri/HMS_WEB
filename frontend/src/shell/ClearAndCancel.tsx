interface Props {
  /**
   * Puts every field back the way the dialog opened: empty for a new record,
   * the saved values for one being edited. Nothing is written either way.
   */
  onClear: () => void;
  /** Closes without saving — the dialog's own onClose, or on a full screen
   * the navigation back to where the user came from. */
  onCancel: () => void;
  /** Mid-save: neither button should take the form out from under it. */
  busy?: boolean;
  /** False while the form is still exactly as it opened, so Clear is not
   * offered when it would do nothing. */
  canClear?: boolean;
  cancelLabel?: string;
}

/**
 * The two ways out of a form that are not "save", in one place so every
 * screen offers them in the same order with the same words.
 *
 * They are deliberately different things, and a screen needs both:
 *
 * - **Clear** keeps you here with an empty form. It is for the entry that
 *   went wrong — the wrong patient picked, half a bill keyed against the
 *   wrong person — where starting again is the quickest fix and leaving the
 *   screen would mean finding your way back.
 * - **Cancel** leaves. It is for the screen opened by mistake.
 *
 * Clearing an edit restores what was saved rather than emptying the fields:
 * on a record that already exists, blanking the name is not "start again",
 * it is one keystroke from destroying it. Either way nothing is written, so
 * neither button can lose anything already saved.
 *
 * Save stays with the form that owns it, since only that form knows what it
 * is called and when it may be pressed.
 */
export function ClearAndCancel({ onClear, onCancel, busy = false, canClear = true, cancelLabel = 'Cancel' }: Props) {
  return (
    <>
      {canClear && (
        <button
          type="button"
          className="ghost"
          disabled={busy}
          onClick={onClear}
          title="Empty the form and start again — nothing is saved"
        >
          Clear
        </button>
      )}
      <button type="button" className="ghost" disabled={busy} onClick={onCancel}>
        {cancelLabel}
      </button>
    </>
  );
}
