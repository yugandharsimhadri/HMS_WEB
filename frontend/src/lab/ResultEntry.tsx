import type { LabOrder } from '../api/types';
import { orderSummary, testLabel, type TestProgress } from './resultProgress';

interface Props {
  order: LabOrder;
  tests: TestProgress[];
  activeId: string | null;
  onPick: (orderReportId: string) => void;
  onChange: (rowKey: string, value: string) => void;
  onSave: () => void;
  onCancelTest: (orderReportId: string, reportName: string) => void;
  /** A verified or completed order has had its report released. */
  readOnly: boolean;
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
  order, tests, activeId, onPick, onChange, onSave, onCancelTest, readOnly,
}: Props) {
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
        {!readOnly && !active.cancelled && (
          <button type="button" className="primary" onClick={onSave}>
            Save and continue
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
            : !readOnly && (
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

        <table>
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
                    disabled={active.cancelled || readOnly}
                    onChange={(e) => onChange(row.key, e.target.value)}
                    style={{ width: '8rem' }}
                  />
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
        </table>

        {!readOnly && !active.cancelled && (
          <p className="hint">
            Clearing a box and saving takes that result back — which is how a test that was
            entered by mistake becomes cancellable.
          </p>
        )}
      </div>
    </>
  );
}
