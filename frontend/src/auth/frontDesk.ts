import type { GeneralSettings, UserRole } from '../api/types';

/**
 * The Reception login: the front desk only - the OPD queue (booking, the fee, the token's
 * status), Appointments and the patient register. The server refuses it everything else
 * (FrontDeskAttribute in the API); this keeps the menu and the address bar to the same screens,
 * so the desk never opens a screen only to be refused on it.
 */
const FRONT_DESK = ['/', '/patients', '/appointments'];

export function isReception(role: UserRole | string | undefined | null): boolean {
  return role === 'Reception';
}

/** Whether this login may open a screen at this address (`/`, `/patients`, `/ip/123`...). */
export function opensScreen(role: UserRole | string | undefined | null, pathname: string): boolean {
  if (!isReception(role)) return true;
  return FRONT_DESK.some((to) => (to === '/' ? pathname === '/' : pathname === to || pathname.startsWith(`${to}/`)));
}

/** Where a Reception login lands: the queue, or the next front-desk screen when OPD is off. */
export function frontDeskHome(general: GeneralSettings | null | undefined): string {
  if (general?.opdEnabled !== false) return '/';
  return general?.appointmentsEnabled ? '/appointments' : '/patients';
}
