import { useState } from 'react';
import type { LabOrder } from '../api/types';
import { orderSummary, testLabel, type TestProgress } from './resultProgress';
import { PhrasePicker } from './PhrasePicker';
import { SummaryPicker } from './SummaryPicker';

interface Props {
  order: LabOrder;
  tests: TestProgress[];
  activeId: string | null;
  onPick: (orderReportId: string) => void;
  onChange: (rowKey: string, value: string) => void;
  onSave: () => void;
  onCancelTest: (orderReportId: string, reportName: string) => void;
  /** Read the order's tests again, after one was set up in Masters. */
  onReload: () => void;
  /** The summary box was typed in. */
  onSummaryChange: (orderReportId: string, text: string) => void;
  /** A ready summary was picked: added to the box, never over what is typed. */
  onSummaryAdd: (orderReportId: string, text: string) => void;
  /** Draft a summary from the results on screen. */
  onSuggestSummary: () => void;
  /**
   * The order's report has already gone to the patient. Results can still be
   * corrected - the counter usually spots a mistyped value after the print,
   * not before - but it is an amendment: it asks why, and it is logged. A
   * test can no longer be cancelled, which the server refuses outright, so
   * that button goes rather than failing on the click.
   */
  released: boolean;
}

/**
 * Result entry, one test at a time.
 *
 * The screen used to stack every panel's analytes in one column under a single
 * Save — 88 inputs on a 27-panel order, with no way to tell what was done or
 * what a save would write. The operator now picks a test, fills it in, and
 * saves that test on its own.
 */
export function ResultEntry({
  order, tests, activeId, onPick, onChange, onSave, onCancelTest, onReload,
  onSummaryChange, onSummaryAdd, onSuggestSummary, released,
}: Props) {
  const [pickingSummary, setPickingSummary] = useState(false);
  const [phrasesFor, setPhrasesFor] = useState<{ key: string; analyteId: string; name: string } | null>(null);

  const active = tests.find((t) => t.orderReportId === activeId) ?? tests[0] ?? null;
  if (!active) return <p className="hint">Nothing to enter on this order.</p>;

  const line = order.reports.find((r) => r.id === active.orderReportId);
  const position = tests.findIndex((t) => t.orderReportId === active.orderReportId) + 1;

  return (
    <>
      <div className="entry-row">
        <label className="field grow">
          <span className="field-label">Test</span>
          <select value={active.orderReportId} onChange={(e) => onPick(e.target.value)}>
            {tests.map((t) => (
              <option key={t.orderReportId} value={t.orderReportId}>{testLabel(t)}</option>
            ))}
          </select>
        </label>
        {!active.cancelled && !active.notSetUp && (
          <button type="button" className="primary" onClick={onSave}>
            {released ? 'Correct this result' : 'Save and continue'}
          </button>
        )}
      </div>
      <p className="hint">
        Test {position} of {tests.length} · {orderSummary(tests)}
      </p>

      <div className="sub-card">
        <div className="sub-head">
          <h3 className="sub-heading">{active.reportName}</h3>
          {active.cancelled
            ? <span className="badge">Not reported</span>
            : !released && (
                <button
                  type="button"
                  className="ghost"
                  disabled={active.entered > 0}
                  title={active.entered > 0
                    ? 'Clear the results entered against this test, save it, then cancel it.'
                    : 'The test was not reported — a bad sample, a failed run. Its charge comes off the order.'}
                  onClick={() => onCancelTest(active.orderReportId, active.reportName)}
                >
                  Cancel test
                </button>
              )}
        </div>

        {active.cancelled && (
          <p className="hint">
            Cancelled{line?.cancelReason ? `: ${line.cancelReason}` : ''}
            {line?.cancelledBy ? ` — ${line.cancelledBy}` : ''}. Its charge came off the order, and it
            prints under "Not reported".
          </p>
        )}

        {active.notSetUp && (
          <>
            <p className="hint warn">
              {active.reportName} has no analytes set up, so there is nowhere to type its result. Add them
              in Masters → Lab reports → {active.reportName}, then press Check again. The test stays on this
              order and its bill meanwhile.
            </p>
            <button type="button" onClick={onReload}>Check again</button>
          </>
        )}

        {active.rows.length > 0 && <table>
          <thead>
            <tr><th>Analyte</th><th>Result</th><th>Units</th><th>Reference range</th><th>Flag</th></tr>
          </thead>
          <tbody>
            {active.rows.map((row) => (
              <tr key={row.key}>
                <td>{row.analyteName}</td>
                <td>
                  <input
                    value={row.value}
                    // Deliberately not type="number": a real analyser reports
                    // "< 148" below its detection limit and "> 1000" above its
                    // range, and a number input will not hold the "<". The
                    // server takes a plain or a bounded number and refuses
                    // anything else, so the guard that type lost is kept where
                    // it counts.
                    type="text"
                    inputMode={row.resultType === 'Numeric' ? 'decimal' : 'text'}
                    title={row.resultType === 'Numeric'
                      ? 'A number, or "< 148" / "> 1000" when the analyser could not read past its limit'
                      : undefined}
                    disabled={active.cancelled}
                    onChange={(e) => onChange(row.key, e.target.value)}
                    // A descriptive result is a sentence, not a number: a
                    // peripheral smear's phrase runs to a hundred characters,
                    // and 8rem shows a tenth of it.
                    style={{ width: row.resultType === 'Numeric' ? '8rem' : '22rem' }}
                  />
                  {row.hasPhrases && !active.cancelled && (
                    <button
                      type="button"
                      className="ghost"
                      title={`Pick one of the standard phrases for ${row.analyteName}`}
                      onClick={() => setPhrasesFor({
                        key: row.key, analyteId: row.analyteId, name: row.analyteName,
                      })}
                    >
                      Phrases
                    </button>
                  )}
                </td>
                <td>{row.units}</td>
                <td>{row.referenceRange || '—'}</td>
                <td>
                  {row.flag && row.flag !== 'Normal'
                    ? <span className="badge">{row.flag}</span>
                    : row.flag ? '—' : ''}
                </td>
              </tr>
            ))}
          </tbody>
        </table>}

        {phrasesFor && (
          <PhrasePicker
            analyteId={phrasesFor.analyteId}
            analyteName={phrasesFor.name}
            orderId={order.id}
            onPick={(text) => onChange(phrasesFor.key, text)}
            onClose={() => setPhrasesFor(null)}
          />
        )}

        {!active.cancelled && !active.notSetUp && (
          <div className="test-summary">
            <div className="sub-head">
              <label className="field-label" htmlFor={`summary-${active.orderReportId}`}>Summary</label>
              <div className="inline-form">
                {line?.reportId && (
                  <button type="button" className="ghost" onClick={() => setPickingSummary(true)}
                    title={`Pick one of the ready summaries for ${active.reportName}`}>
                    Ready summaries
                  </button>
                )}
                <button type="button" className="ghost" disabled={active.entered === 0} onClick={onSuggestSummary}
                  title={active.entered === 0 ? 'Enter the results first' : 'Write a summary from the results above, to edit'}>
                  Suggest
                </button>
              </div>
            </div>
            <textarea
              id={`summary-${active.orderReportId}`}
              rows={Math.max(2, active.summary.split('\n').length)}
              value={active.summary}
              onChange={(e) => onSummaryChange(active.orderReportId, e.target.value)}
              placeholder={`How ${active.reportName} reads overall`}
            />
            <p className="hint">
              Printed as “Summary” at the end of this test. Optional, and saved with its results.
            </p>
          </div>
        )}

        {pickingSummary && line?.reportId && (
          <SummaryPicker
            reportId={line.reportId}
            reportName={active.reportName}
            onPick={(text) => onSummaryAdd(active.orderReportId, text)}
            onClose={() => setPickingSummary(false)}
          />
        )}

        {!active.cancelled && !active.notSetUp && (
          <p className="hint">
            {released
              ? 'This report has been given to the patient. A change here is recorded in the audit log with your name and the reason, and the report needs printing again.'
              : 'Clearing a box and saving takes that result back — which is how a test that was entered by mistake becomes cancellable.'}
          </p>
        )}
      </div>
    </>
  );
}
