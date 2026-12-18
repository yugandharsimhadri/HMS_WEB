import { useCallback, useMemo, useState } from 'react';
import { api, ApiError } from '../api/client';
import type { ClinicHealth, HealthBoard, WatchWindowKey } from '../api/types';
import { useLoad } from '../shell/useLoad';
import { PlatformClinicWatch } from './PlatformClinicWatch';
import { HEALTH_LABEL, WATCH_WINDOWS, change, seenAgo } from './platformWatch';

const NEEDS_A_CALL: ClinicHealth[] = ['AtRisk', 'Slipping', 'NotStarted'];

/**
 * The Enterprise Admin's health board: every clinic, worst first, with why - who to phone
 * today. Counts and times only (EnterpriseController): no patient, bill or prescription.
 * A row opens the clinic's own watch, user by user.
 */
export function PlatformHealthPanel() {
  const [range, setRange] = useState<WatchWindowKey>('24h');
  const [board, setBoard] = useState<HealthBoard | null>(null);
  const [open, setOpen] = useState<string | null>(null);
  const [onlyCalls, setOnlyCalls] = useState(false);
  const [search, setSearch] = useState('');
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    setError(null);
    try {
      setBoard(await api.get<HealthBoard>(`/api/platform/health?window=${range}`));
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not load the health board.');
    }
  }, [range]);

  useLoad(load);

  const visible = useMemo(() => {
    const term = search.trim().toLowerCase();
    return (board?.clinics ?? []).filter((c) =>
      (!onlyCalls || NEEDS_A_CALL.includes(c.health)) &&
      (!term || c.clinicName.toLowerCase().includes(term) || c.slug.toLowerCase().includes(term)));
  }, [board, onlyCalls, search]);

  if (open) {
    return <PlatformClinicWatch tenantId={open} range={range} onRange={setRange} onBack={() => setOpen(null)} />;
  }

  const windowLabel = WATCH_WINDOWS.find((w) => w.key === range)?.label.toLowerCase() ?? range;

  return (
    <>
      <div className="inline-form">
        <label>Window</label>
        {WATCH_WINDOWS.map((w) => (
          <button key={w.key} type="button" className={w.key === range ? 'tab active' : 'tab'} onClick={() => setRange(w.key)}>
            {w.label}
          </button>
        ))}
        <input placeholder="Find a clinic" value={search} onChange={(e) => setSearch(e.target.value)} />
        <button type="button" className="ghost" onClick={() => void load()}>Refresh</button>
      </div>
      <p className="hint">
        Records are recounted every 15 minutes; who is using it and refusals are saved every minute.
        Health compares the last 7 days with the 7 before, whatever the window.
      </p>

      {error && <p className="auth-error">{error}</p>}

      <div className="kpi-row">
        <div className="kpi">
          <span className="kpi-label">Clinics working</span>
          <span className="kpi-value">{board ? `${board.clinicsWorking} of ${board.clinics.length}` : '…'}</span>
          <span className="kpi-delta">entered records, {windowLabel}</span>
        </div>
        <div className="kpi">
          <span className="kpi-label">People using it</span>
          <span className="kpi-value">{board?.peopleSeen ?? '…'}</span>
          <span className="kpi-delta">signed-in staff, {windowLabel}</span>
        </div>
        <button type="button" className={`kpi${onlyCalls ? ' kpi-selected' : ''}`} onClick={() => setOnlyCalls(!onlyCalls)}>
          <span className="kpi-label">Need a call</span>
          <span className={`kpi-value${board && board.needACall > 0 ? ' watch-crit' : ''}`}>{board?.needACall ?? '…'}</span>
          <span className="kpi-delta">{onlyCalls ? 'showing only these - click for all' : 'at risk, slipping or not started'}</span>
        </button>
        <div className="kpi">
          <span className="kpi-label">Licences due</span>
          <span className={`kpi-value${board && board.licencesDueSoon > 0 ? ' watch-warn' : ''}`}>{board?.licencesDueSoon ?? '…'}</span>
          <span className="kpi-delta">in the next 14 days</span>
        </div>
      </div>

      <section className="card">
        <table>
          <thead>
            <tr>
              <th>Clinic</th>
              <th>Health</th>
              <th>Why</th>
              <th className="num">People</th>
              <th className="num">Records</th>
              <th>Trend</th>
              <th className="num">Refusals</th>
              <th className="num">Failed sign-ins</th>
              <th>Last seen</th>
              <th>Licence</th>
              <th aria-label="Open" />
            </tr>
          </thead>
          <tbody>
            {visible.map((c) => {
              const top = Math.max(...c.trend, 1);
              const delta = change(c.records, c.recordsBefore);
              return (
                <tr key={c.tenantId}>
                  <td className="usage-clinic">
                    <strong>{c.clinicName}</strong>
                    <div className="hint"><code>{c.slug}</code> · set up {c.onboardingDone} of {c.onboardingTotal}</div>
                  </td>
                  <td><span className={`badge watch-${c.health.toLowerCase()}`}>{HEALTH_LABEL[c.health]}</span></td>
                  <td className="watch-why">{c.why}</td>
                  <td className="num">{c.usersSeen} / {c.users}</td>
                  <td className="num">
                    {c.records}
                    {delta && <div className={`hint ${delta.startsWith('-') ? 'watch-crit' : ''}`}>{delta}</div>}
                  </td>
                  <td>
                    <span className="watch-spark" title={`Records in 8 parts of the window: ${c.trend.join(', ')}`}>
                      {c.trend.map((n, i) => <i key={i} style={{ height: `${Math.max(2, Math.round((n / top) * 22))}px` }} />)}
                    </span>
                  </td>
                  <td className="num">
                    {c.refusals}
                    {c.failures > 0 && <div className="hint watch-crit">{c.failures} errors</div>}
                  </td>
                  <td className={`num${c.failedSignIns > 0 ? ' watch-warn' : ''}`}>{c.failedSignIns}</td>
                  <td>{seenAgo(c.lastSeen)}</td>
                  <td>
                    <span className={`licence-${c.licenseStatus.replace(/\s+/g, '-').toLowerCase()}`}>{c.licenseStatus}</span>
                    {c.licenseExpiresOn && <div className="hint">{new Date(c.licenseExpiresOn).toLocaleDateString('en-IN')}</div>}
                  </td>
                  <td><button type="button" className="ghost" onClick={() => setOpen(c.tenantId)}>Open</button></td>
                </tr>
              );
            })}
            {visible.length === 0 && (
              <tr><td colSpan={11}>{board ? 'No clinic matches.' : 'Loading…'}</td></tr>
            )}
          </tbody>
        </table>
        <p className="hint usage-note">
          Counts and times only. No patient, bill or prescription reaches this screen.
        </p>
      </section>
    </>
  );
}
