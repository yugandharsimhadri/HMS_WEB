import { useCallback, useState } from 'react';
import { api, ApiError } from '../api/client';
import type { LabReportSummary } from '../api/types';
import { useLoad } from '../shell/useLoad';
import { useModalBehaviour } from '../shell/useModalBehaviour';

interface Props {
  reportId: string;
  reportName: string;
  onPick: (text: string) => void;
  onClose: () => void;
}

/**
 * One test's ready summaries, to pick instead of typing. Picking one puts it
 * in the summary box, where it can still be edited.
 */
export function SummaryPicker({ reportId, reportName, onPick, onClose }: Props) {
  const [summaries, setSummaries] = useState<LabReportSummary[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const cardRef = useModalBehaviour(onClose);

  const load = useCallback(async () => {
    try {
      setSummaries(await api.remembered<LabReportSummary[]>(`/api/lab/reports/${reportId}/summaries?activeOnly=true`));
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Could not load the summaries.');
    }
  }, [reportId]);

  useLoad(load);

  return (
    <div className="overlay" role="dialog" aria-modal="true" aria-label={`Summaries for ${reportName}`}>
      <div className="overlay-card" ref={cardRef}>
        <div className="overlay-head">
          <h2>{reportName}: summary</h2>
        </div>

        <div className="overlay-body">
            {error && <p className="auth-error">{error}</p>}

            {summaries?.length === 0 && (
              <p className="hint">
                No ready summaries for this test yet. Add them in Masters → Lab reports, or use
                Suggest to write one from the results.
              </p>
            )}

            {summaries?.map((s) => (
              <button
                key={s.id}
                type="button"
                className="ghost phrase-option"
                onClick={() => { onPick(s.text); onClose(); }}
              >
                <span className="phrase-text">{s.text}</span>
              </button>
            ))}
        </div>

        <div className="overlay-actions">
          <button type="button" className="ghost" onClick={onClose}>Cancel</button>
        </div>
      </div>
    </div>
  );
}
