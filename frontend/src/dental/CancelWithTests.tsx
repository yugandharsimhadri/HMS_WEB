import { useState } from 'react';
import type { LabOrder } from '../api/types';
import { ReasonDialog } from '../shell/ReasonDialog';
import { day, money } from './teeth';
import { LAB_STATUS } from './labTests';

/**
 * Asks before cancelling a case, or taking a procedure off one, and takes the reason for the
 * audit log. When lab tests are ordered on the case it warns, listing them: tests the lab
 * has not taken a sample for can go in the same step (always, when the whole case is
 * cancelled); tests already at the lab stay, and the warning says what that means.
 */
export function CancelWithTestsDialog({ mode, title, question, confirmLabel, orders, onConfirm, onClose }: {
  /** Cancelling the whole case takes its waiting tests with it; a procedure lets the doctor choose. */
  mode: 'case' | 'procedure';
  title: string;
  question: string;
  confirmLabel: string;
  /** The lab orders billed on this case. */
  orders: LabOrder[];
  onConfirm: (reason: string, cancelTests: boolean) => Promise<void>;
  onClose: () => void;
}) {
  const waiting = orders.filter((o) => o.status === 'Ordered');
  const started = orders.filter((o) => o.status !== 'Ordered');
  const [withTests, setWithTests] = useState(mode === 'case');
  const sum = (list: LabOrder[]) => list.reduce((s, o) => s + o.finalAmount, 0);

  return (
    <ReasonDialog
      title={title}
      question={question}
      confirmLabel={confirmLabel}
      placeholder={mode === 'case' ? 'e.g. patient moved to another city' : 'e.g. not needed after the X-ray'}
      onClose={onClose}
      onConfirm={(reason) => onConfirm(reason, mode === 'case' || (withTests && waiting.length > 0))}
    >
      {orders.length > 0 && (
        <div className="lab-warning" role="alert">
          <p className="lab-warning-head"><span aria-hidden="true">⚠</span> Lab tests are ordered on this case</p>
          <table className="rc-3 lab-warning-list">
            <tbody>
              {orders.map((o) => (
                <tr key={o.id}>
                  <td>{o.orderNo}<div className="hint">{day(o.orderDate)}</div></td>
                  <td>{o.reports.map((r) => r.reportName).join(', ')}<div className="hint">{LAB_STATUS[o.status]}</div></td>
                  <td>{money(o.finalAmount)}</td>
                </tr>
              ))}
            </tbody>
          </table>
          {waiting.length > 0 && (mode === 'case' ? (
            <p>
              {waiting.length === 1 ? 'The order not yet sampled is' : `The ${waiting.length} orders not yet sampled are`} cancelled
              with the case, with the same reason, and {money(sum(waiting))} comes off it.
            </p>
          ) : (
            <label className="checkbox-label">
              <input type="checkbox" checked={withTests} onChange={(e) => setWithTests(e.target.checked)} />
              <span>Also cancel the {waiting.length === 1 ? 'order' : `${waiting.length} orders`} not yet sampled ({money(sum(waiting))} off the case)</span>
            </label>
          ))}
          {started.length > 0 && (
            <p className="lab-warning-strong">
              The lab has already started on {started.length === 1 ? started[0].orderNo : `${started.length} orders`} ({money(sum(started))}).
              {' '}{started.length === 1 ? 'It' : 'They'} cannot be cancelled, and the charge stays on the case.
              {mode === 'case' && ' A cancelled case takes no payments - collect for the tests first, or complete the case instead.'}
            </p>
          )}
        </div>
      )}
    </ReasonDialog>
  );
}
