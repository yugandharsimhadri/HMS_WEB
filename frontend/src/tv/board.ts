import type { DisplayBoard, DisplayDoctor } from '../api/types';

/** Whether this doctor has anybody at all today. */
export function hasSomebody(d: DisplayDoctor): boolean {
  return d.nowServing !== null || d.next.length > 0 || d.waiting > 0;
}

/**
 * Which panels the screen draws.
 *
 * A doctor the operator has picked is always drawn, even with nobody in front
 * of them — the screen was pointed at that doctor deliberately, and a blank
 * wall would read as a fault rather than as a quiet morning. Everyone else
 * appears only once they have somebody, so a clinic with five doctors and one
 * sitting does not put four empty columns on a television.
 */
export function panelsToShow(board: DisplayBoard | null, chosen: string | null): DisplayDoctor[] {
  if (!board) return [];
  if (chosen) return board.doctors.filter((d) => d.doctorId === chosen);
  return board.doctors.filter(hasSomebody);
}

/**
 * Doctors the operator may pick between. Every one the clinic has, not only
 * those with a queue: the screen is set up first thing in the morning, before
 * anybody has arrived.
 */
export function pickableDoctors(board: DisplayBoard | null): DisplayDoctor[] {
  return board?.doctors ?? [];
}

/**
 * How big the type is allowed to be, as a CSS class. One doctor fills the
 * screen; a grid of five cannot, and type that overflows its panel is worse
 * than type that is merely smaller.
 */
export function sizeClass(panelCount: number): string {
  if (panelCount <= 1) return 'tv-solo';
  if (panelCount <= 2) return 'tv-pair';
  if (panelCount <= 4) return 'tv-few';
  return 'tv-many';
}

/** The clock in the corner — the clinic's own local time, never a timezone-shifted one. */
export function clockText(now: Date): string {
  return now.toLocaleTimeString(undefined, { hour: 'numeric', minute: '2-digit' });
}

export function dateText(now: Date): string {
  return now.toLocaleDateString(undefined, { weekday: 'long', day: 'numeric', month: 'long' });
}

/**
 * Why the board is not being drawn, in the words a waiting room should read.
 *
 *   paused  — the reception PC's session has lapsed. Nothing is wrong with the
 *             television, and signing in at the desk fixes it by itself.
 *   closed  — this display address is not in use any more: the key was
 *             regenerated, or the clinic switched the display off.
 *   offline — the clinic system cannot be reached at all.
 *
 * None of them says "unauthorized", and none of them offers a password box.
 * Whoever can act on this is at the desk, not in front of the screen.
 */
export type BoardTrouble = 'paused' | 'closed' | 'offline';

export function troubleText(trouble: BoardTrouble): { title: string; detail: string } {
  if (trouble === 'paused') {
    return {
      title: 'Display paused',
      detail: 'Sign in at the reception desk and this screen will come back by itself.',
    };
  }
  if (trouble === 'closed') {
    return {
      title: 'Display not in use',
      detail: 'This screen’s address is no longer in use. Reception can set it up again from Settings.',
    };
  }
  return {
    title: 'Reconnecting',
    detail: 'The display has lost touch with the clinic system. It keeps trying.',
  };
}

/** "4 waiting", said properly for nobody and for one. */
export function waitingText(waiting: number): string {
  if (waiting === 0) return 'Nobody waiting';
  if (waiting === 1) return '1 waiting';
  return `${waiting} waiting`;
}
