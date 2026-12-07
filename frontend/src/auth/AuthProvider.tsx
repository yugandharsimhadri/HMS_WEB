import { useMemo, useState, type ReactNode } from 'react';
import { api } from '../api/client';
import { getToken, setToken as persistToken } from '../api/client';
import type { LoginResponse } from '../api/types';
import { AuthContext, PLATFORM_ADMIN_ROLE, type Session } from './AuthContext';

const SESSION_KEY = 'sivayaanhms.session';

/**
 * The stored session, or null.
 *
 * Guarded, because this runs inside AuthProvider's state initialiser — during
 * the very first render of the tree. A half-written or tampered-with value
 * threw from there, which React treats as a failed render of the whole
 * application: a blank page with no message and no route back, not even to
 * the login screen. A corrupt session should mean "signed out", which is
 * recoverable, and never "nothing works".
 */
function loadSession(): Session | null {
  try {
    const raw = localStorage.getItem(SESSION_KEY);
    return raw ? (JSON.parse(raw) as Session) : null;
  } catch {
    // Also covers localStorage itself throwing, which it does in a locked-down
    // browser profile as well as on corrupt JSON.
    return null;
  }
}

export function AuthProvider({ children }: { children: ReactNode }) {
  const [session, setSession] = useState<Session | null>(() => (getToken() ? loadSession() : null));

  const login = async (username: string, password: string) => {
    const result = await api.post<LoginResponse>('/api/auth/login', { username, password });
    persistToken(result.token);
    const next: Session = {
      username: result.username,
      role: result.role,
      mustChangePassword: result.mustChangePassword,
      clinicName: result.clinicName,
    };
    localStorage.setItem(SESSION_KEY, JSON.stringify(next));
    setSession(next);
    return next;
  };

  const passwordChanged = () => {
    setSession((current) => {
      if (!current) return current;
      const next = { ...current, mustChangePassword: false };
      localStorage.setItem(SESSION_KEY, JSON.stringify(next));
      return next;
    });
  };

  const logout = () => {
    persistToken(null);
    localStorage.removeItem(SESSION_KEY);
    setSession(null);
  };

  const value = useMemo(
    () => ({
      session,
      isAuthenticated: session !== null,
      isPlatformAdmin: session?.role === PLATFORM_ADMIN_ROLE,
      login,
      passwordChanged,
      logout,
    }),
    [session],
  );

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

