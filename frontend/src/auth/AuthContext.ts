/**
 * The session context and the hook that reads it.
 *
 * Apart from AuthProvider, which lives in AuthProvider.tsx: a module that
 * exports a component alongside anything else cannot be hot-replaced, so Vite
 * full-reloads the whole application on every edit to it. Splitting the two
 * also means a screen that only wants to know who is signed in does not
 * import the provider's sign-in logic.
 */
import { createContext, useContext } from 'react';

export interface Session {
  username: string;
  role: string;
  mustChangePassword: boolean;
  /** Shown in the shell so a person working across two clinics can see at a
   * glance which one they are signed into. */
  clinicName: string;
}

/**
 * The support identity, which belongs to no clinic.
 *
 * This constant only decides which screen the browser shows. It grants
 * nothing: a support token carries no tenant claim, so the API's default
 * authorization policy turns it away from every clinic route regardless of
 * what the browser believes. Editing this value in devtools changes the
 * menu, not the data.
 */
export const PLATFORM_ADMIN_ROLE = 'EnterpriseAdmin';

export interface AuthContextValue {
  session: Session | null;
  isAuthenticated: boolean;
  /** True when signed in as platform support rather than as a clinic's user.
   * Drives routing only — see PLATFORM_ADMIN_ROLE. */
  isPlatformAdmin: boolean;
  /** Username carries its own clinic ("reception@twinkle"), so there is no
   * separate clinic argument — it is asked for at registration only.
   * Returns the new session so the caller can route on it without waiting
   * for a re-render. */
  login: (username: string, password: string) => Promise<Session>;
  /** Clears the must-change flag after the user has actually chosen a new
   * password, so the forced-change gate lets them through. The server has
   * already cleared its own copy; this keeps the browser in step without a
   * round trip. */
  passwordChanged: () => void;
  logout: () => void;
}

export const AuthContext = createContext<AuthContextValue | null>(null);

export function useAuth(): AuthContextValue {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error('useAuth must be used within AuthProvider');
  return ctx;
}
