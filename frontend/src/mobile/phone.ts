import { useSyncExternalStore } from 'react';

/**
 * Which version of the app this device gets: the phone version, or the desktop one every
 * computer and tablet has always had.
 *
 * A phone is a narrow screen AND a touch screen. Both, so a narrow window on a laptop stays
 * on the desktop version and a tablet keeps the screens it already fits. A person on a phone
 * can still choose the desktop version ("Use desktop view"), and the choice is kept on that
 * device only.
 *
 * Nothing on the desktop side reads this but App.tsx, which picks the shell. The desktop
 * screens themselves are never changed for the phone: the phone has its own, in this folder.
 */
export const PHONE_QUERY = '(max-width: 767px) and (pointer: coarse)';

/** This device's own choice, if it made one: "desktop" or "phone". */
const VIEW_KEY = 'sivayaanhms:view';

type View = 'desktop' | 'phone';

const listeners = new Set<() => void>();

function storedView(): View | null {
  try {
    const v = localStorage.getItem(VIEW_KEY);
    return v === 'desktop' || v === 'phone' ? v : null;
  } catch {
    return null;
  }
}

function isPhoneDevice(): boolean {
  return typeof window !== 'undefined' && typeof window.matchMedia === 'function' && window.matchMedia(PHONE_QUERY).matches;
}

function subscribe(onChange: () => void): () => void {
  listeners.add(onChange);
  const media = typeof window.matchMedia === 'function' ? window.matchMedia(PHONE_QUERY) : null;
  media?.addEventListener('change', onChange);
  window.addEventListener('storage', onChange);
  return () => {
    listeners.delete(onChange);
    media?.removeEventListener('change', onChange);
    window.removeEventListener('storage', onChange);
  };
}

/** "phone-device|choice", one string so React compares it by value. */
function snapshot(): string {
  return `${isPhoneDevice() ? 'phone' : 'other'}|${storedView() ?? ''}`;
}

/** What App.tsx needs: whether to show the phone shell, and whether this is a phone at all. */
export function useDeviceLayout(): { phoneShell: boolean; phoneDevice: boolean } {
  const [device, choice] = useSyncExternalStore(subscribe, snapshot, () => 'other|').split('|');
  const phoneDevice = device === 'phone';
  // A stored "phone" also opens the phone version on a computer: how the browser tests and a
  // developer see it without a phone. Nothing on screen offers it to a computer user.
  const phoneShell = choice === 'phone' || (phoneDevice && choice !== 'desktop');
  return { phoneShell, phoneDevice };
}

/** Keep this device on one version (null: decide by the screen again). */
export function chooseView(view: View | null): void {
  try {
    if (view) localStorage.setItem(VIEW_KEY, view);
    else localStorage.removeItem(VIEW_KEY);
  } catch {
    // A locked-down browser: the choice lasts until the page is reloaded.
  }
  listeners.forEach((l) => l());
}
