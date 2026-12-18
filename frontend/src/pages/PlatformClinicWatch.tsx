import { useCallback, useState } from 'react';
import { api, ApiError } from '../api/client';
import type { ClinicWatch, WatchWindowKey } from '../api/types';
import { useLoad } from '../shell/useLoad';
import { HEALTH_LABEL, KIND_LABEL, WATCH_WINDOWS, change, level, seenAgo, sliceLabel } from './platformWatch';

interface Props {
  tenantId: string;
  range: WatchWindowKey;
  onRange: (window: WatchWindowKey) => void;
  onBack: () => void;
}

/**
 * One clinic in the Enterprise Admin watch: records over the window, onboarding, each
 * user's timeline, where people were refused, and what happened - counts and times, from
 * one call. Never a patient, a bill or a prescription.
 */
export function PlatformClinicWatch({ tenantId, range, onRange, onBack }: Props) {
  const [watch, setWatch] = useState<ClinicWatch | null>(null);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    setError(null);
    try {
      setWatch(await api.get<ClinicWatch>(`/api/platform/clinics/${tenantId}/watch?window=${range}`));
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not load this clinic.');
    }
  }, [tenantId, range]);

  useLoad(load);

  const c = watch?.clinic;
  const top = Math.max(1, ...(watch?.slices.map((s) => s.records) ?? []));
  const useTop = Math.max(1, ...(watch?.users.flatMap((u) => u.use) ?? []));
  const madeTop = Math.max(1, ...(watch?.users.flatMap((u) => u.made) ?? []));
  const slices = watch?.slices ?? [];
  const delta = c ? change(c.records, c.recordsBefore) : '';

  return (
    <>
      <div className="inline-form">
        <button type="button" className="ghost" onClick={onBack}>← All clinics</button>
        {WATCH_WINDOWS.map((w) => (
          <button key={w.key} type="button" className={w.key === range ? 'tab active' : 'tab'} onClick={() => onRange(w.key)}>
            {w.label}
          </button>
        ))}
        <button type="button" className="ghost" onClick={() => void load()}>Refresh</button>
      </div>

      {error && <p className="auth-error">{error}</p>}
      {!watch || !c ? (!error && <p className="hint">Loading…</p>) : (
        <>
          <section className="card watch-head">
            <div>
              <h2>
                {c.clinicName} <span className={`badge watch-${c.health.toLowerCase()}`}>{HEALTH_LABEL[c.health]}</span>
              </h2>
              <p className="hint">
                <code>{c.slug}</code> · registered {new Date(c.registeredOn).toLocaleDateString('en-IN')} · licence{' '}
                {c.licenseExpiresOn ? `${new Date(c.licenseExpiresOn).toLocaleDateString('en-IN')} (${c.licenseStatus})` : c.licenseStatus}
                {' '}· WhatsApp {watch.whatsAppEnabled ? 'on' : 'off'} · {c.users} active user(s)
              </p>
            </div>
            <p className="watch-why">{c.why}</p>
          </section>

          <div className="watch-grid">
            <section className="card">
              <h3>Records entered</h3>
              <p className="hint">
                {c.records} in this window{delta && <> · <span className={delta.startsWith('-') ? 'watch-crit' : ''}>{delta}</span> on the window before ({c.recordsBefore})</>}
              </p>
              <div className="watch-bars" role="img" aria-label={`Records per ${watch.sliceMinutes} minutes`}>
                {slices.map((s) => (
                  <i
                    key={s.from}
                    className={s.records > 0 ? 'on' : ''}
                    style={{ height: `${Math.max(2, Math.round((s.records / top) * 72))}px` }}
                    title={`${sliceLabel(s.from, watch.sliceMinutes)}: ${s.records} records, ${s.requests} requests`}
                  />
                ))}
              </div>
              {slices.length > 0 && (
                <div className="watch-axis hint">
                  <span>{sliceLabel(slices[0].from, watch.sliceMinutes)}</span>
                  <span>{sliceLabel(slices[Math.floor(slices.length / 2)].from, watch.sliceMinutes)}</span>
                  <span>{sliceLabel(slices[slices.length - 1].from, watch.sliceMinutes)}</span>
                </div>
              )}
              {watch.byKind.length > 0 && (
                <div className="watch-kinds">
                  {watch.byKind.map((k) => <span key={k.kind} className="badge">{KIND_LABEL[k.kind] ?? k.kind} {k.count}</span>)}
                </div>
              )}
            </section>

            <section className="card">
              <h3>Setting up · {c.onboardingDone} of {c.onboardingTotal}</h3>
              <ul className="watch-steps">
                {watch.onboarding.map((s) => (
                  <li key={s.name} className={s.done ? 'done' : ''}>
                    <span aria-hidden="true">{s.done ? '✓' : '○'}</span> {s.name}
                  </li>
                ))}
              </ul>
            </section>
          </div>

          <section className="card">
            <h3>People</h3>
            <p className="hint">One cell per {watch.sliceMinutes >= 60 * 24 ? 'day' : watch.sliceMinutes >= 60 ? `${watch.sliceMinutes / 60} hour(s)` : `${watch.sliceMinutes} minutes`}: pale, using it; solid, entering records.</p>
            <table>
              <thead>
                <tr>
                  <th>User</th>
                  <th>Device</th>
                  <th>Last seen</th>
                  <th className="num">Sign-ins</th>
                  <th className="num">Records</th>
                  <th className="num">Refusals</th>
                  <th>Activity</th>
                </tr>
              </thead>
              <tbody>
                {watch.users.map((u) => (
                  <tr key={u.userId} className={u.isActive ? '' : 'watch-inactive'}>
                    <td>
                      <strong>{u.displayName || u.username}</strong>
                      <div className="hint">{u.displayName ? `${u.username} · ` : ''}{u.role}{u.isActive ? '' : ' · switched off'}</div>
                    </td>
                    <td>{u.device ?? '—'}</td>
                    <td>{seenAgo(u.lastSeen)}</td>
                    <td className="num">
                      {u.signIns}
                      {u.failedSignIns > 0 && <div className="hint watch-crit">{u.failedSignIns} refused</div>}
                    </td>
                    <td className="num">{u.records}</td>
                    <td className="num">
                      {u.refusals}
                      {u.failures > 0 && <div className="hint watch-crit">{u.failures} errors</div>}
                    </td>
                    <td>
                      <span className="watch-strip" style={{ gridTemplateColumns: `repeat(${u.use.length}, 1fr)` }}>
                        {u.use.map((n, i) => {
                          const made = u.made[i] ?? 0;
                          const cls = made > 0 ? `m${level(made, madeTop)}` : n > 0 ? `u${level(n, useTop)}` : '';
                          return <i key={i} className={cls} title={slices[i] ? `${sliceLabel(slices[i].from, watch.sliceMinutes)}: ${made} records, ${n} requests` : undefined} />;
                        })}
                      </span>
                    </td>
                  </tr>
                ))}
                {watch.users.length === 0 && <tr><td colSpan={7}>No users.</td></tr>}
              </tbody>
            </table>
          </section>

          <div className="watch-grid">
            <section className="card">
              <h3>Where people were stopped</h3>
              {watch.issues.length === 0 ? <p className="hint">No refusals or errors in this window.</p> : (
                <table>
                  <thead><tr><th>Where</th><th>What</th><th className="num">Times</th><th>Who</th></tr></thead>
                  <tbody>
                    {watch.issues.map((i) => (
                      <tr key={`${i.area}-${i.kind}`}>
                        <td><code>{i.area}</code></td>
                        <td className={i.kind === 'Failed' ? 'watch-crit' : 'watch-warn'}>{i.kind === 'Failed' ? 'Server error' : 'Refused'}</td>
                        <td className="num">{i.count}</td>
                        <td>{i.who}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              )}
              <p className="hint">The screen's endpoint only: a refusal's message can name a patient, so it is not kept.</p>
            </section>

            <section className="card">
              <h3>What happened</h3>
              {watch.events.length === 0 ? <p className="hint">Nothing in this window.</p> : (
                <ul className="watch-events">
                  {watch.events.map((e, i) => (
                    <li key={i} className={`watch-${e.tone}`}>
                      <span className="watch-when">{sliceLabel(e.at, watch.sliceMinutes >= 360 ? 360 : 15)}</span>
                      <span><strong>{e.who}</strong> {e.what}</span>
                    </li>
                  ))}
                </ul>
              )}
            </section>
          </div>
        </>
      )}
    </>
  );
}
