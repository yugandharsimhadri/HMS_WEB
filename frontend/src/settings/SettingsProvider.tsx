import { useCallback, useEffect, useMemo, useState, type ReactNode } from 'react';
import { api } from '../api/client';
import { useAuth } from '../auth/AuthContext';
import { SETTINGS_CHANGED_EVENT, SettingsContext } from './SettingsContext';
import type { FestiveToday, GeneralSettings, WhatsAppStatus } from '../api/types';
import { useLoad } from '../shell/useLoad';

/** Loads what SettingsContext hands out, once per signed-in session. */
export function SettingsProvider({ children }: { children: ReactNode }) {
  const { session } = useAuth();
  const username = session?.username ?? null;

  const [general, setGeneral] = useState<GeneralSettings | null>(null);
  /** Who `general` and `whatsApp` were read for. */
  const [loadedFor, setLoadedFor] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [whatsApp, setWhatsApp] = useState<WhatsAppStatus | null>(null);
  const [festive, setFestive] = useState<FestiveToday | null>(null);

  const load = useCallback(async () => {
    if (username === null) return;
    setLoading(true);
    // Separate from the settings read: a failure here hides the WhatsApp
    // buttons and nothing else.
    void api.remembered<WhatsAppStatus>('/api/whatsapp/status').then(setWhatsApp).catch(() => setWhatsApp(null));
    // Part of the same start-up answer. A failure only leaves the screens undecorated.
    void api.remembered<FestiveToday>('/api/app/festive').then(setFestive).catch(() => setFestive(null));
    try {
      setGeneral(await api.remembered<GeneralSettings>('/api/settings/general'));
      setLoadedFor(username);
      setError(null);
    } catch {
      // Deliberately keeps whatever was loaded before rather than blanking
      // the nav: a failed refresh should not make modules disappear from
      // under someone mid-shift.
      setError('Could not read the clinic settings.');
    } finally {
      setLoading(false);
    }
  }, [username]);

  // Only once signed in - load() returns at once without a username. Asking
  // before that guarantees a 401, which the API client now treats as an
  // expired session and redirects on, so an unauthenticated fetch here would
  // bounce the login screen to itself.
  useLoad(load);

  useEffect(() => {
    const onChanged = () => void load();
    window.addEventListener(SETTINGS_CHANGED_EVENT, onChanged);
    return () => window.removeEventListener(SETTINGS_CHANGED_EVENT, onChanged);
  }, [load]);

  // Handed out only to whoever it was read for. Signing out, or signing in as
  // another clinic on the same machine, must not show the previous clinic's
  // module flags; clearing them in an effect instead left them on screen for
  // the render in between, which is the render the person actually saw.
  const mine = username !== null && loadedFor === username;

  const value = useMemo(
    () => ({
      general: mine ? general : null,
      loading,
      error,
      refresh: () => void load(),
      whatsApp: mine ? whatsApp : null,
      festive: mine ? festive : null,
    }),
    [mine, general, loading, error, load, whatsApp, festive],
  );

  return <SettingsContext.Provider value={value}>{children}</SettingsContext.Provider>;
}
