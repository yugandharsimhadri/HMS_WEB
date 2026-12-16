import { useState } from 'react';
import type { ClinicalHistory, HistoryLabReport, HistoryVisit } from '../api/types';
import { LAB_STATUS } from '../dental/labTests';

const day = (iso: string | null) =>
  iso ? new Date(iso).toLocaleDateString('en-GB', { day: '2-digit', month: 'short', year: 'numeric' }) : '';

/** Allergies, blood group and an ongoing pregnancy's flags, above the consultation. */
export function HistoryBanner({ history }: { history: ClinicalHistory }) {
  const p = history.pregnancy;
  if (!history.allergies && !history.bloodGroup && !p) return null;
  return (
    <div className="history-banner" role="note">
      {history.allergies && <span className="badge unpaid">Allergies: {history.allergies}</span>}
      {history.bloodGroup && <span className="badge">Blood group {history.bloodGroup}</span>}
      {p && (
        <span className="badge">
          Pregnant{p.weeks !== null ? ` · ${p.weeks}w ${p.days}d` : ''}{p.edd ? ` · due ${day(p.edd)}` : ''}
        </span>
      )}
      {p?.riskFlags.map((r) => <span key={r} className="badge unpaid">{r}</span>)}
      {p?.riskNotes && <span className="badge">{p.riskNotes}</span>}
    </div>
  );
}

/**
 * Earlier visits, newest first, beside the consultation: what was found,
 * the vitals, what was prescribed, the tests asked for and the results that
 * came back. "Repeat prescription" copies a visit's medicines into today's.
 * Doctor and Admin only - the API refuses everyone else.
 */
export function PatientHistoryPanel({ history, onRepeat }: {
  history: ClinicalHistory;
  onRepeat: (visit: HistoryVisit) => void;
}) {
  // The most recent visit opens on its own; the rest one click away.
  const [open, setOpen] = useState<string | null>(history.visits[0]?.id ?? null);

  return (
    <aside className="card history-panel" aria-label="Previous visits">
      <h2>Previous visits <span className="hint">· {history.visits.length}</span></h2>
      {history.visits.length === 0 && <p className="hint">No earlier visits.</p>}

      {history.visits.map((v) => {
        const isOpen = open === v.id;
        const vitals = [
          v.weightKg !== null && `Wt ${v.weightKg} kg`,
          v.bloodPressure && `BP ${v.bloodPressure}`,
          v.temperatureF !== null && `T ${v.temperatureF}°F`,
          v.heartRateBpm !== null && `HR ${v.heartRateBpm}`,
          v.spo2Percent !== null && `SpO₂ ${v.spo2Percent}%`,
          v.heightCm !== null && `Ht ${v.heightCm} cm`,
        ].filter(Boolean).join(' · ');
        return (
          <div key={v.id} className={isOpen ? 'history-visit open' : 'history-visit'}>
            <button type="button" className="history-visit-head" aria-expanded={isOpen} onClick={() => setOpen(isOpen ? null : v.id)}>
              <strong>{day(v.scheduledOn)}</strong>
              <span className="hint">{v.doctorName}</span>
              <span className="history-visit-summary">{v.diagnosis || v.complaint || 'No notes'}</span>
            </button>
            {isOpen && (
              <div className="history-visit-body">
                {v.complaint && <p><span className="hint">Complaint</span> {v.complaint}</p>}
                {v.diagnosis && <p><span className="hint">Diagnosis</span> {v.diagnosis}</p>}
                {v.notes && <p><span className="hint">Advice</span> {v.notes}</p>}
                {vitals && <p className="hint">{vitals}</p>}

                {v.prescription.length > 0 && (
                  <>
                    <div className="history-subhead">
                      <span>Prescription</span>
                      <button type="button" className="ghost" onClick={() => onRepeat(v)}>Repeat prescription</button>
                    </div>
                    <ul className="history-list">
                      {v.prescription.map((p, i) => (
                        <li key={`${p.medicineName}-${i}`}>
                          {p.medicineName}
                          <span className="hint"> {[p.dosage, p.frequency, p.days ? `${p.days} days` : null, p.instructions].filter(Boolean).join(' · ')}</span>
                        </li>
                      ))}
                    </ul>
                  </>
                )}

                {v.testsRequested.length > 0 && (
                  <p><span className="hint">Tests asked for</span> {v.testsRequested.join(', ')}</p>
                )}
                {v.labReports.map((r) => <LabReport key={`${r.orderNo}-${r.reportName}`} report={r} />)}
                {v.followUpOn && <p className="hint">Review was due {day(v.followUpOn)}</p>}
              </div>
            )}
          </div>
        );
      })}

      {history.labInProgress.length > 0 && (
        <>
          <h3>Lab tests in progress</h3>
          {history.labInProgress.map((o) => (
            <div key={o.orderNo} className="history-lab">
              <div className="history-subhead">
                <span>{o.tests.join(', ')}</span>
                <span className="hint">{day(o.orderDate)} · {LAB_STATUS[o.status]}</span>
              </div>
            </div>
          ))}
        </>
      )}

      {history.otherLabReports.length > 0 && (
        <>
          <h3>Other lab reports</h3>
          {history.otherLabReports.map((r) => <LabReport key={`${r.orderNo}-${r.reportName}`} report={r} showDate />)}
        </>
      )}
    </aside>
  );
}

function LabReport({ report, showDate }: { report: HistoryLabReport; showDate?: boolean }) {
  return (
    <div className="history-lab">
      <div className="history-subhead">
        <span>{report.reportName}</span>
        <span className="hint">{showDate ? day(report.orderDate) : report.orderNo}</span>
      </div>
      <table>
        <tbody>
          {report.results.map((x, i) => (
            <tr key={`${x.analyte}-${i}`} className={x.flag === 'Normal' ? undefined : 'history-flagged'}>
              <td>{x.analyte}</td>
              <td><strong>{x.value}</strong> {x.units}{x.flag !== 'Normal' ? ` (${x.flag})` : ''}</td>
              <td className="hint">{x.range}</td>
            </tr>
          ))}
        </tbody>
      </table>
      {report.summary && <p className="test-summary-text"><span className="hint">Summary</span> {report.summary}</p>}
    </div>
  );
}
