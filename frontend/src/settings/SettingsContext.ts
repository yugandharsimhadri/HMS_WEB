import { createContext, useContext } from 'react';
import type { FestiveToday, GeneralSettings, WhatsAppStatus } from '../api/types';

/**
 * The clinic's module switches, fetched once per session instead of once per
 * screen.
 *
 * Seven components each loaded `/api/settings/general` on mount — the shell
 * and six pages — so opening Patients issued the same request twice at the
 * same moment, and every navigation issued it again. It is a handful of
 * booleans that change when an admin edits Features, which is a few times a
 * year, and it decides what the navigation rail shows; refetching it on every
 * mount bought nothing and cost a round trip each time. Over a tunnel to a
 * clinic's own server that round trip is visible.
 *
 * Kept as a plain context rather than a caching library: this is the only
 * piece of genuinely global, slow-moving state in the application, and one
 * provider is a smaller thing to own than a dependency.
 *
 * The provider itself is in SettingsProvider.tsx. A module that exports a
 * component alongside anything else cannot be hot-replaced, so Vite
 * full-reloads the application on every edit to it.
 */
export interface SettingsContextValue {
  /** Null until the first load finishes, and after a failure. Consumers
   *  already treat null as "assume the default", which is what the module
   *  flags' `!== false` checks do. */
  general: GeneralSettings | null;
  /** True while the first load is in flight, so a caller can tell "not
   *  loaded yet" from "loaded, and this module really is off". */
  loading: boolean;
  /** Set when the load failed, so a screen can say so instead of silently
   *  rendering as though every optional module were switched off. */
  error: string | null;
  /** Re-read from the server. Called after Features is saved. */
  refresh: () => void;
  /** Which WhatsApp buttons to show. Null until loaded, or if it could not
   *  be read - the buttons then simply do not appear. */
  whatsApp: WhatsAppStatus | null;
  /** The festive theme the clinic shows today. Null until loaded or if it could not be read:
   *  the screens then simply look as they always do. */
  festive: FestiveToday | null;
}

export const SettingsContext = createContext<SettingsContextValue | null>(null);

/** Fired by the Features tab after a save. Kept as a window event because the
 *  emitter and the provider have no other relationship, and inverting that
 *  would mean threading a callback through the whole settings screen. */
export const SETTINGS_CHANGED_EVENT = 'sivayaanhms:general-settings-changed';

export function useSettings(): SettingsContextValue {
  const ctx = useContext(SettingsContext);
  if (!ctx) throw new Error('useSettings must be used within SettingsProvider');
  return ctx;
}

/** The common case: just the flags, for a screen that only wants to know
 *  which modules are on. */
export function useGeneralSettings(): GeneralSettings | null {
  return useSettings().general;
}
