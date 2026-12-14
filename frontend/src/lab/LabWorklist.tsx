import type { LabOrder, LabOrderStatus } from '../api/types';

interface Props {
  orders: LabOrder[];
  statusLabels: Record<LabOrderStatus, string>;
  onOpen: (order: LabOrder) => void;
}

/**
 * Tests ordered from somewhere else — Diagnostics, the Dentist, a doctor —
 * waiting for the lab to work them.
 *
 * This leads the screen because it is how work actually reaches the counter:
 * a sample arrives with a form, and the operator looks for it here rather
 * than typing a name they may not have. Clicking a row opens that patient's
 * order straight at result entry.
 */
export function LabWorklist({ orders, statusLabels, onOpen }: Props) {
  if (orders.length === 0) return null;

  return (
    <section className="card">
      <h2>Waiting for the lab <span className="hint">· {orders.length}</span></h2>
      <table className="lab-requests">
        <thead>
          <tr><th>Ordered</th><th>Patient</th><th>Tests</th><th>From</th><th>Status</th></tr>
        </thead>
        <tbody>
          {orders.map((o) => (
            <tr key={o.id} onClick={() => onOpen(o)}>
              <td>
                {new Date(o.orderDate).toLocaleString('en-GB', { day: '2-digit', month: 'short', hour: '2-digit', minute: '2-digit' })}
                <div className="hint">{o.orderNo}</div>
              </td>
              <td>{o.patientName}<div className="hint">{o.patientNo}</div></td>
              <td>
                {o.reports.map((r) => r.reportName).join(', ')}
                {o.remarks && <div className="hint">{o.remarks}</div>}
              </td>
              <td>
                {o.diagnosticBillId ? <>Diagnostics {o.diagnosticBillNo}<div className="hint">paid there{o.referredBy ? ` · ${o.referredBy}` : ''}</div></>
                  : o.dentalCaseId ? <>Dentist<div className="hint">on the dental case{o.referredBy ? ` · ${o.referredBy}` : ''}</div></>
                  : <>Doctor{o.referredBy && <div className="hint">{o.referredBy}</div>}</>}
              </td>
              <td><span className="badge">{statusLabels[o.status]}</span></td>
            </tr>
          ))}
        </tbody>
      </table>
      <p className="hint">
        Already billed where they were ordered — nothing to collect at the counter. Click a row to
        collect the sample and enter results.
      </p>
    </section>
  );
}
