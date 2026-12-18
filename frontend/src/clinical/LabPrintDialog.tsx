import { useState } from 'react';
import { ApiError, openPdf } from '../api/client';
import { useModalBehaviour } from '../shell/useModalBehaviour';
import { labReportPath, type PrintableTest } from './labPrint';

/**
 * Print report, for an order with more than one test: tick the tests to print (all of them to
 * begin with), and choose whether each starts a page of its own. One PDF either way: several
 * would open as several tabs, which a browser's pop-up blocker stops after the first.
 *
 * Ticking every test prints the whole order, exactly as Print did before this window, the
 * tests the lab could not report included; a print of some of them leaves that list off.
 */
export function LabPrintDialog({
  orderId,
  orderNo,
  tests,
  unreported = 0,
  header = null,
  onClose,
}: {
  orderId: string;
  orderNo: string;
  tests: PrintableTest[];
  /** Tests on the order the lab could not report. */
  unreported?: number;
  /** The letterhead choice for this print; null follows the clinic's setting. */
  header?: boolean | null;
  onClose: () => void;
}) {
  const cardRef = useModalBehaviour(onClose);
  const [ticked, setTicked] = useState<Set<string>>(() => new Set(tests.map((t) => t.id)));
  const [newPage, setNewPage] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const all = ticked.size === tests.length;
  const toggle = (id: string) =>
    setTicked((was) => {
      const next = new Set(was);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });

  const print = async () => {
    setBusy(true);
    setError(null);
    try {
      // In the order the report prints them, whatever order they were ticked in.
      const chosen = all ? null : tests.filter((t) => ticked.has(t.id)).map((t) => t.id);
      await openPdf(labReportPath(orderId, { tests: chosen, newPage: newPage && ticked.size > 1, header }));
      onClose();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not open the report.');
      setBusy(false);
    }
  };

  return (
    <div className="overlay" role="dialog" aria-modal="true" aria-label="Print report">
      <div className="overlay-card" ref={cardRef}>
        <div className="overlay-head"><h2>Print report — {orderNo}</h2></div>
        <div className="overlay-body">
          {error && <p className="auth-error">{error}</p>}
          <p className="hint">Tick the tests to print. They print in one PDF.</p>
          <label className="checkbox-label">
            <input
              type="checkbox"
              checked={all}
              ref={(box) => { if (box) box.indeterminate = ticked.size > 0 && !all; }}
              onChange={() => setTicked(all ? new Set() : new Set(tests.map((t) => t.id)))}
            />
            <strong>All tests</strong>
          </label>
          {tests.map((t) => (
            <label key={t.id} className="checkbox-label">
              <input type="checkbox" checked={ticked.has(t.id)} onChange={() => toggle(t.id)} />
              {t.name}
            </label>
          ))}
          <label className="checkbox-label lab-print-newpage">
            <input type="checkbox" checked={newPage} disabled={ticked.size < 2} onChange={(e) => setNewPage(e.target.checked)} />
            Start each test on a new page
          </label>
          <p className="hint">Each test then prints as a report of its own, with the patient's details and signature, so its pages can be handed out separately.</p>
          {!all && unreported > 0 && <p className="hint">Tests the lab could not report are listed only when every test is printed.</p>}
        </div>
        <div className="overlay-actions">
          <button type="button" disabled={busy || ticked.size === 0} onClick={() => void print()}>
            {all ? 'Print all' : `Print ${ticked.size} of ${tests.length}`}
          </button>
          <button type="button" className="ghost" disabled={busy} onClick={onClose}>Cancel</button>
        </div>
      </div>
    </div>
  );
}
