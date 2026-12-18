import { useEffect, useState, type RefObject } from 'react';
import type { FestiveKind, FestiveToday } from '../api/types';

/** This person's own "hide the decorations" choice, on this machine. The clinic's switch is in
 *  Settings; this one is for somebody who simply prefers the usual look. */
export const FESTIVE_HIDDEN_KEY = 'sivayaanhms:festive-hidden';
export const FESTIVE_HIDDEN_EVENT = 'sivayaanhms:festive-hidden-changed';

/** The kind to decorate with, or null: none today, or this person hid them. */
export function festiveKind(festive: FestiveToday | null | undefined, hidden: boolean): FestiveKind | null {
  return hidden ? null : festive?.kind ?? null;
}

/** The greeting with "{clinic}" filled in. Before anyone has signed in there is no clinic, and
 *  the greeting is the product's own. */
export function greetingText(greeting: string | null | undefined, clinicName: string | null | undefined): string {
  return (greeting ?? '').replaceAll('{clinic}', clinicName?.trim() || 'Sivayaan HMS').trim();
}

export function readFestiveHidden(): boolean {
  return localStorage.getItem(FESTIVE_HIDDEN_KEY) === 'yes';
}

export function setFestiveHidden(hidden: boolean) {
  if (hidden) localStorage.setItem(FESTIVE_HIDDEN_KEY, 'yes');
  else localStorage.removeItem(FESTIVE_HIDDEN_KEY);
  window.dispatchEvent(new Event(FESTIVE_HIDDEN_EVENT));
}

/** Whether this person hid the decorations, following changes made anywhere in the app. */
export function useFestiveHidden(): boolean {
  const [hidden, setHidden] = useState(readFestiveHidden);
  useEffect(() => {
    const onChange = () => setHidden(readFestiveHidden());
    window.addEventListener(FESTIVE_HIDDEN_EVENT, onChange);
    window.addEventListener('storage', onChange);
    return () => {
      window.removeEventListener(FESTIVE_HIDDEN_EVENT, onChange);
      window.removeEventListener('storage', onChange);
    };
  }, []);
  return hidden;
}

/**
 * Puts the theme's colours on the page while a screen that shows it is up: `data-festive` on the
 * root element, which index.css turns into the theme's accent and header colours. Taken off on
 * the way out, so a screen that does not decorate never inherits it.
 */
export function useFestiveRoot(kind: FestiveKind | null) {
  useEffect(() => {
    const root = document.documentElement;
    if (kind) root.dataset.festive = kind.toLowerCase();
    else delete root.dataset.festive;
    return () => { delete root.dataset.festive; };
  }, [kind]);
}

/**
 * How many pixels are empty below the content of `container` - the space a festive scene may use
 * without covering anything or taking anything's room. Elements marked `data-festive-decor` are
 * not content.
 *
 * Screens often stretch a wrapper to the bottom of the window. The measure goes down through
 * such a wrapper only while it has no box of its own (no background, border or shadow, no text
 * of its own); a card or panel that reaches the bottom counts as used to the bottom, so a scene
 * is never drawn over one. Followed as anything inside changes or resizes, and as the window
 * resizes, so the scene goes away the moment a list grows into its space. 0 when `enabled` is off.
 */
export function useSpareSpace(container: RefObject<HTMLElement | null>, enabled: boolean): number {
  const [spare, setSpare] = useState(0);

  useEffect(() => {
    const box = container.current;
    if (!enabled || !box) return;

    let frame = 0;
    let watched = new Set<Element>();
    const sizes = new ResizeObserver(() => measure());
    const watch = (el: Element) => {
      if (!watched.has(el)) { watched.add(el); sizes.observe(el); }
    };

    const measure = () => {
      cancelAnimationFrame(frame);
      frame = requestAnimationFrame(() => {
        const area = box.getBoundingClientRect();
        let used = area.top;
        for (const child of Array.from(box.children)) {
          if (child instanceof HTMLElement && child.dataset.festiveDecor === undefined) {
            used = Math.max(used, contentBottom(child, area.bottom, watch));
          }
        }
        setSpare(Math.max(0, Math.floor(area.bottom - used)));
      });
    };

    // Screens replace their content as they load and change: start watching afresh.
    const changes = new MutationObserver(() => {
      sizes.disconnect();
      watched = new Set();
      watch(box);
      measure();
    });
    changes.observe(box, { childList: true, subtree: true, characterData: true });
    window.addEventListener('resize', measure);
    watch(box);
    measure();

    return () => {
      cancelAnimationFrame(frame);
      sizes.disconnect();
      changes.disconnect();
      window.removeEventListener('resize', measure);
    };
  }, [container, enabled]);

  return enabled ? spare : 0;
}

/** The bottom of what is on screen inside `el`: content spilling out of a box counts, and the
 *  measure goes down through wrappers that only stretch or spill. */
function contentBottom(el: Element, limit: number, watch: (el: Element) => void): number {
  watch(el);
  const r = el.getBoundingClientRect();
  if (!(el instanceof HTMLElement)) return r.bottom;
  const spills = el.scrollHeight > el.clientHeight + 1 && getComputedStyle(el).overflowY === 'visible';
  let bottom = spills ? Math.max(r.bottom, r.top + el.scrollHeight) : r.bottom;
  if ((bottom >= limit - 1 || spills) && isBareWrapper(el)) {
    bottom = spills ? bottom : r.top;
    for (const child of Array.from(el.children)) bottom = Math.max(bottom, contentBottom(child, limit, watch));
  }
  return bottom;
}

/** A box nobody can see: no background, border or shadow, no text of its own, not a control. */
function isBareWrapper(el: HTMLElement): boolean {
  if (el.children.length === 0) return false;
  if (/^(INPUT|TEXTAREA|SELECT|BUTTON|IMG|SVG|CANVAS|VIDEO|IFRAME|TABLE)$/i.test(el.tagName)) return false;
  for (const node of Array.from(el.childNodes)) {
    if (node.nodeType === Node.TEXT_NODE && node.textContent?.trim()) return false;
  }
  const s = getComputedStyle(el);
  const clear = (c: string) => c === 'transparent' || c === 'rgba(0, 0, 0, 0)';
  return clear(s.backgroundColor) && s.backgroundImage === 'none' && s.boxShadow === 'none'
    && ['Top', 'Right', 'Bottom', 'Left'].every((side) => parseFloat(s.getPropertyValue(`border-${side.toLowerCase()}-width`)) === 0);
}

/** The tallest a scene is drawn, and the least room worth drawing one in. */
export const SCENE_MAX = 150;
export const SCENE_MIN = 84;

/** The height to draw a scene at in `spare` pixels of empty space, or 0 for none. A margin is
 *  kept above it so it never touches the content. */
export function sceneHeight(spare: number): number {
  const room = spare - 16;
  return room >= SCENE_MIN ? Math.min(SCENE_MAX, room) : 0;
}

/** Today on this computer as YYYY-MM-DD - the clinic's own day, never converted to UTC. */
export function localToday(): string {
  const d = new Date();
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}

function dayNumber(ymd: string): number {
  const [y, m, d] = ymd.split('-').map(Number);
  return Math.round(Date.UTC(y, m - 1, d) / 86_400_000);
}

/** Whole days from one YYYY-MM-DD to another. */
export function daysBetween(from: string, to: string): number {
  return dayNumber(to) - dayNumber(from);
}

/** The same day a year on (29 February becomes 28 February). */
export function addYear(ymd: string): string {
  if (!ymd) return ymd;
  const [y, m, d] = ymd.split('-').map(Number);
  const last = new Date(Date.UTC(y + 1, m, 0)).getUTCDate();
  return `${y + 1}-${String(m).padStart(2, '0')}-${String(Math.min(d, last)).padStart(2, '0')}`;
}

/** "On now", "Starts in 3 days", "Ended" - what a theme is doing, for support's console. */
export function themeStatus(isOn: boolean, startsOn: string, endsOn: string, today: string): string {
  if (!isOn) return 'Off';
  if (!startsOn || !endsOn) return 'On, once it has dates';
  if (today > endsOn) return 'Ended - choose next year\u2019s dates';
  if (today >= startsOn) return `On now, until ${endsOn}`;
  const n = daysBetween(today, startsOn);
  return n === 1 ? 'Starts tomorrow' : `Starts in ${n} days`;
}

/** A YYYY-MM-DD as people read it: 20 Dec 2026. */
export function dayText(ymd: string): string {
  const [y, m, d] = ymd.split('-').map(Number);
  return new Date(y, m - 1, d).toLocaleDateString('en-IN', { day: 'numeric', month: 'short', year: 'numeric' });
}

/** What support is told after a save: when the clinics will actually see it, so a theme saved
 *  ahead of its first day is not mistaken for one that does not work. */
export function savedMessage(isOn: boolean, startsOn: string, endsOn: string, today: string): string {
  if (!isOn) return 'Saved. It is off, so no clinic sees it.';
  if (today > endsOn) return `Saved, but its last day (${dayText(endsOn)}) has passed, so no clinic sees it. Choose new dates.`;
  if (today < startsOn) {
    const n = daysBetween(today, startsOn);
    return `Saved. It starts on ${dayText(startsOn)}, in ${n} day${n === 1 ? '' : 's'}; until then clinics see nothing. To show it now, make the first day today.`;
  }
  return `Saved. Clinics see it within a minute, until ${dayText(endsOn)}.`;
}
