import { useCallback, useState } from 'react';
import { api, ApiError } from '../api/client';
import type { LabResultPhrase } from '../api/types';
import { useLoad } from '../shell/useLoad';
import { useModalBehaviour } from '../shell/useModalBehaviour';

interface Props {
  analyteId: string;
  analyteName: string;
  /** The order being typed into, so a phrase can be marked as the likely one. */
  orderId: string;
  onPick: (text: string) => void;
  onClose: () => void;
}

/**
 * The standard phrases for one descriptive analyte, to pick instead of typing.
 *
 * A peripheral smear is reported in set sentences a laboratory keeps on a sheet
 * beside the microscope. Typing them by hand is slow and, worse, inconsistent:
 * the same finding reaches two reports in two wordings and a doctor comparing
 * them cannot tell whether anything changed.
 *
 * Picking one fills the box and closes. Nothing here constrains the result -
 * the box stays free text, so a finding nobody wrote a phrase for is still
 * reportable, and a picked phrase can be edited afterwards.
 */
export function PhrasePicker({ analyteId, analyteName, orderId, onPick, onClose }: Props) {
  const [phrases, setPhrases] = useState<LabResultPhrase[]>([]);
  const [error, setError] = useState<string | null>(null);
  useModalBehaviour(onClose);

  const load = useCallback(async () => {
    try {
      setPhrases(await api.get<LabResultPhrase[]>(
        `/api/lab/analytes/${analyteId}/phrases?orderId=${orderId}`));
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Could not load the phrases.');
    }
  }, [analyteId, orderId]);

  useLoad(load);

  // Marked first, because that is the one the technician most often wants; the
  // rest keep the order the laboratory put them in.
  const ordered = [...phrases].sort((a, b) => Number(b.suggested) - Number(a.suggested));

  return (
    <div className="overlay">
      <div className="overlay-card">
        <div className="overlay-head">
          <h2>{analyteName}</h2>
        </div>

        <div className="overlay-body">
          {error && <p className="hint">{error}</p>}

          {!error && phrases.length === 0 && (
            <p className="hint">
              No standard phrases are set up for this analyte yet. You can add them in
              Masters → Lab analytes.
            </p>
          )}

          {ordered.map((p) => (
            <button
              key={p.id}
              type="button"
              className="ghost phrase-option"
              onClick={() => { onPick(p.text); onClose(); }}
            >
              <span className="phrase-text">{p.text}</span>
              {p.suggested && <span className="badge">Fits this patient</span>}
              {!p.suggested && p.guideAnalyteName && (
                <span className="hint">{guideLabel(p)}</span>
              )}
            </button>
          ))}

          {phrases.some((p) => p.suggested) && (
            <p className="hint">
              "Fits this patient" compares what is already entered on this order. It is a
              suggestion, not a rule — the slide in front of you decides.
            </p>
          )}
        </div>

        <div className="overlay-actions">
          <button type="button" className="ghost" onClick={onClose}>Cancel</button>
        </div>
      </div>
    </div>
  );
}

/** "Hemoglobin 8 – 10.5", or an open-ended band where only one bound is set. */
function guideLabel(p: LabResultPhrase): string {
  const name = p.guideAnalyteName ?? '';
  if (p.guideLow !== null && p.guideHigh !== null) return `${name} ${p.guideLow} – ${p.guideHigh}`;
  if (p.guideLow !== null) return `${name} ${p.guideLow} and above`;
  if (p.guideHigh !== null) return `${name} up to ${p.guideHigh}`;
  return name;
}
