import { useCallback, useMemo, useState } from 'react';
import { api, ApiError } from '../api/client';
import { useAuth } from '../auth/AuthContext';
import type { PlatformAdminAccount, PlatformClinic, PlatformMessaging, ResetPasswordResponse } from '../api/types';
import { PlatformUsagePanel } from './PlatformUsagePanel';
import { PlatformHealthPanel } from './PlatformHealthPanel';
import { PlatformMastersPanel } from './PlatformMastersPanel';
import { PlatformThemesPanel } from './PlatformThemesPanel';
import { useLoad } from '../shell/useLoad';

/** Empty string is what a cleared date input gives back, and it means "no
 * expiry" — distinct from a date that simply has not loaded yet. */
type DateDraft = Record<string, string>;

function isoDate(value: string | null): string {
  return value ? value.slice(0, 10) : '';
}

/**
 * The support console. Deliberately its own screen, outside the clinic
 * shell, with its own layout and no navigation into the application — there
 * is nothing here to navigate to.
 *
 * Two jobs: put a locked-out clinic owner back in, and move a licence date.
 * No patient, visit or bill appears anywhere on this page, and no endpoint
 * behind it can return one.
 */
export function PlatformConsolePage() {
  const { session, logout } = useAuth();
  const [clinics, setClinics] = useState<PlatformClinic[]>([]);
  const [search, setSearch] = useState('');
  const [drafts, setDrafts] = useState<DateDraft>({});
  const [issued, setIssued] = useState<ResetPasswordResponse | null>(null);
  const [status, setStatus] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [view, setView] = useState<'health' | 'usage' | 'clinics' | 'masters' | 'themes'>('health');
  const [messaging, setMessaging] = useState<PlatformMessaging | null>(null);

  const load = useCallback(async () => {
    try {
      const [found, msg] = await Promise.all([
        api.get<PlatformClinic[]>('/api/platform/clinics'),
        api.get<PlatformMessaging>('/api/platform/messaging'),
      ]);
      setClinics(found);
      setMessaging(msg);
      setDrafts(Object.fromEntries(found.map((c) => [c.tenantId, isoDate(c.licenseExpiresOn)])));
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not load the clinic list.');
    }
  }, []);

  useLoad(load);

  const visible = useMemo(() => {
    const term = search.trim().toLowerCase();
    if (!term) return clinics;
    return clinics.filter((c) =>
      c.clinicName.toLowerCase().includes(term) ||
      // Slugs and usernames are stored lower case, so these matched today by
      // convention rather than by rule. Folded anyway: nothing on the column
      // enforces the convention, and a support console that quietly fails to
      // find a clinic is worse than one that is a shade slower.
      c.slug.toLowerCase().includes(term) ||
      c.admins.some((a) => a.username.toLowerCase().includes(term)));
  }, [clinics, search]);

  const resetPassword = async (clinic: PlatformClinic, admin: PlatformAdminAccount) => {
    // The one destructive thing on this page: it locks the real owner out of
    // their own clinic until they are told the new password. Worth a pause,
    // especially since the list shows several clinics at once and the rows
    // look alike.
    const ok = window.confirm(
      `Reset the password for ${admin.username} at ${clinic.clinicName}?\n\n` +
      'Their current password stops working immediately. You will be shown a ' +
      'temporary one to read back to them, once.');
    if (!ok) return;

    setError(null);
    setStatus('');
    setBusy(true);
    try {
      const result = await api.post<ResetPasswordResponse>(
        `/api/platform/clinics/${clinic.tenantId}/admins/${admin.userId}/reset-password`, {});
      setIssued(result);
      await load();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not reset that password.');
    } finally {
      setBusy(false);
    }
  };

  const saveLicense = async (clinic: PlatformClinic) => {
    setError(null);
    setIssued(null);
    setBusy(true);
    try {
      const draft = drafts[clinic.tenantId] ?? '';
      await api.put(`/api/platform/clinics/${clinic.tenantId}/license`, {
        expiresOn: draft === '' ? null : draft,
      });
      await load();
      setStatus(draft === ''
        ? `${clinic.clinicName} now has no licence expiry.`
        : `${clinic.clinicName}'s licence now runs to ${new Date(draft).toLocaleDateString()}.`);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not update that licence.');
    } finally {
      setBusy(false);
    }
  };

  const setWhatsApp = async (clinic: PlatformClinic, enabled: boolean) => {
    setError(null);
    setIssued(null);
    setBusy(true);
    try {
      await api.put(`/api/platform/clinics/${clinic.tenantId}/whatsapp`, { enabled });
      await load();
      setStatus(enabled
        ? `WhatsApp messages are now on for ${clinic.clinicName}.`
        : `WhatsApp messages are now off for ${clinic.clinicName}. Its staff reset passwords through their clinic admin.`);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not change WhatsApp for that clinic.');
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="platform-page">
      <header className="platform-head">
        <div>
          <h1>Sivayaan HMS · Platform support</h1>
          <p className="hint">
            {clinics.length} registered clinic(s). Signed in as {session?.username}. This console shows how each clinic
            is doing and how much it is using, resets a clinic admin's password, moves a licence date and switches WhatsApp messages per clinic — it cannot open a clinic or read its records.
          </p>
        </div>
        <div className="inline-form">
          <input
            placeholder="Find a clinic or admin"
            value={search}
            onChange={(e) => setSearch(e.target.value)}
          />
          <button type="button" className="ghost" onClick={() => void load()}>Refresh</button>
          <button type="button" className="ghost" onClick={logout}>Sign out</button>
        </div>
      </header>

      <div className="tabs">
        <button type="button" className={view === 'health' ? 'tab active' : 'tab'} onClick={() => setView('health')}>
          Health
        </button>
        <button type="button" className={view === 'usage' ? 'tab active' : 'tab'} onClick={() => setView('usage')}>
          Usage
        </button>
        <button type="button" className={view === 'clinics' ? 'tab active' : 'tab'} onClick={() => setView('clinics')}>
          Clinics &amp; licences
        </button>
        <button type="button" className={view === 'masters' ? 'tab active' : 'tab'} onClick={() => setView('masters')}>
          Shared masters
        </button>
        <button type="button" className={view === 'themes' ? 'tab active' : 'tab'} onClick={() => setView('themes')}>
          Themes
        </button>
      </div>

      {view === 'health' && <PlatformHealthPanel />}
      {view === 'usage' && <PlatformUsagePanel />}
      {view === 'masters' && <PlatformMastersPanel />}
      {view === 'themes' && <PlatformThemesPanel clinics={clinics} />}

      {view === 'clinics' && (<>
      {error && <p className="auth-error">{error}</p>}
      {status && <p className="hint status-line">{status}</p>}

      {/* The solution-wide half of the switch, read from the server's configuration. Off, the
          per-clinic switches below are kept but nothing is sent to anyone. */}
      {messaging && (
        <section className={messaging.solutionWhatsAppEnabled ? 'card whatsapp-summary' : 'card whatsapp-summary off'}>
          <strong>
            WhatsApp messaging: {messaging.solutionWhatsAppEnabled ? 'on for the solution' : 'OFF for every clinic'}
          </strong>
          <span className="hint">
            {messaging.solutionWhatsAppEnabled
              ? `Each clinic below is switched on or off here. New clinics start ${messaging.newClinicsWhatsApp ? 'on' : 'off'}. `
              : 'Messaging:WhatsAppEnabled is false in the server configuration, so the switches below have no effect until it is turned back on. '}
            Sent through: {messaging.transport}.
          </span>
        </section>
      )}

      {/* Shown once, and deliberately hard to miss — it cannot be recovered
          from anywhere afterwards, because it is hashed the moment it is
          issued. */}
      {issued && (
        <section className="card issued-password">
          <h2>Temporary password for {issued.username}</h2>
          <p className="issued-value">{issued.temporaryPassword}</p>
          <p className="hint">
            Read this back to them now — it is not stored anywhere and cannot be shown again. They will be
            asked to choose their own password as soon as they sign in. If it is lost, issue another.
          </p>
          <button type="button" className="ghost" onClick={() => setIssued(null)}>Done</button>
        </section>
      )}

      <section className="card">
        <table>
          <thead>
            <tr>
              <th>Clinic</th><th>Address</th><th>Registered</th>
              <th>Licence</th><th>Expires</th><th>WhatsApp</th><th>Admins</th>
            </tr>
          </thead>
          <tbody>
            {visible.map((c) => (
              <tr key={c.tenantId}>
                <td>{c.clinicName}</td>
                <td><code>{c.slug}</code></td>
                <td>{new Date(c.createdAt).toLocaleDateString()}</td>
                <td>
                  <span className={`badge licence-${c.licenseStatus.replace(/\s+/g, '-').toLowerCase()}`}>
                    {c.licenseStatus}
                  </span>
                  {c.licenseStatus === 'Expiring' && (
                    <div className="hint">{c.daysRemaining} day(s) left</div>
                  )}
                  {c.licenseStatus === 'Expired' && (
                    <div className="hint">cannot sign in</div>
                  )}
                </td>
                <td>
                  <div className="inline-form">
                    <input
                      type="date"
                      value={drafts[c.tenantId] ?? ''}
                      onChange={(e) => setDrafts({ ...drafts, [c.tenantId]: e.target.value })}
                    />
                    <button
                      type="button"
                      className="ghost"
                      disabled={busy || (drafts[c.tenantId] ?? '') === isoDate(c.licenseExpiresOn)}
                      onClick={() => void saveLicense(c)}
                    >
                      Save
                    </button>
                  </div>
                  <p className="hint">Clear the date for no expiry.</p>
                </td>
                <td>
                  <label className="checkbox-label">
                    <input
                      type="checkbox"
                      checked={c.whatsAppEnabled}
                      disabled={busy}
                      onChange={(e) => void setWhatsApp(c, e.target.checked)}
                      aria-label={`WhatsApp messages for ${c.clinicName}`}
                    />
                    <span>{c.whatsAppEnabled ? 'On' : 'Off'}</span>
                  </label>
                  <div className="hint">
                    {!c.whatsAppEnabled ? 'No WhatsApp messages'
                      : messaging && !messaging.solutionWhatsAppEnabled ? 'Off for the solution'
                      : 'Welcome, reset codes, and the bills, prescriptions and reminders the clinic chooses'}
                  </div>
                </td>
                <td>
                  {c.admins.map((a) => (
                    <div key={a.userId} className="admin-row">
                      <div>
                        <strong>{a.username}</strong>
                        {!a.isActive && <span className="hint"> · disabled</span>}
                        <div className="hint">
                          {a.lastLoginOn
                            ? `Last signed in ${new Date(a.lastLoginOn).toLocaleString()}`
                            : 'Never signed in'}
                        </div>
                      </div>
                      <button
                        type="button"
                        className="ghost"
                        disabled={busy}
                        onClick={() => void resetPassword(c, a)}
                      >
                        Reset password
                      </button>
                    </div>
                  ))}
                  {c.admins.length === 0 && <span className="hint">No admin account.</span>}
                </td>
              </tr>
            ))}
            {visible.length === 0 && (
              <tr><td colSpan={7}>{clinics.length === 0 ? 'No clinics registered yet.' : 'No clinic matches.'}</td></tr>
            )}
          </tbody>
        </table>
      </section>
      </>)}
    </div>
  );
}
