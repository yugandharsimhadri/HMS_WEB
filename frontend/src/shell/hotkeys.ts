import { useEffect, useLayoutEffect, useRef } from 'react';
import { useSyncExternalStore } from 'react';

/**
 * The keyboard layer.
 *
 * Every shortcut in the app registers itself here rather than attaching its
 * own listener, for two reasons. The shortcut sheet behind `?` is generated
 * from this registry, so it lists what is genuinely bound right now instead
 * of a hand-kept list that drifts out of date. And a single listener can
 * enforce one rule consistently: a shortcut must never fire while somebody
 * is typing.
 */

/** The group for shortcuts that work on every screen. Named once so the
 *  sheet can order it last without matching on a loose string. */
export const ANYWHERE = 'Anywhere';

export interface Shortcut {
  /** Normalised combo, e.g. "mod+k", "f2", "shift+/" */
  combo: string;
  /** What it does, in the words the user would use. */
  label: string;
  /** Grouping for the sheet. */
  group: string;
  handler: (e: KeyboardEvent) => void;
  /** Fire even while a field has focus. Only Escape and the palette do. */
  whileTyping?: boolean;
  /**
   * Checked before the key is claimed. A shortcut that only applies in one
   * place — arrowing a search box's results, say — must not swallow the key
   * everywhere else, and deciding that *after* preventDefault would already
   * have broken the number spinner next door.
   */
  when?: () => boolean;
  /** When it was bound, on the same clock as dialogs opening; see openModals. */
  stamp?: number;
}

/**
 * Every binding of a combo, oldest first; the last one is the one that fires.
 *
 * A stack, not a single slot. Two things on screen can bind the same key at
 * once, such as the shell's Escape and a dialog's Escape, or a page's arrows
 * and a patient picker inside a dialog opened over it. With one slot, the
 * newer binding replaced the older one, and when the newer one unmounted it
 * deleted the key outright, so the older binding stayed dead until its own
 * screen remounted. After closing the bed-transfer dialog, for example,
 * Escape no longer closed the shortcut sheet for the rest of the session.
 * With a stack, closing the dialog hands the key back to the binding beneath.
 */
const registry = new Map<string, Shortcut[]>();

/** The binding that currently answers a combo, if any. */
function active(combo: string): Shortcut | undefined {
  const stack = registry.get(combo);
  return stack?.[stack.length - 1];
}

const listeners = new Set<() => void>();

/** Registration order is the sheet's order, so it reads front-desk-first. */
let seq = 0;
const order = new Map<string, number>();

/**
 * The dialogs open right now, each by the clock reading taken as it opened.
 *
 * A screen's shortcuts belong to the screen. With a dialog open over it they
 * must stay quiet, or a key meant for the dialog acts on the page underneath:
 * Enter on the Book visit dialog's Find button opened the consultation of
 * whoever was selected in the queue behind it, instead of pressing Find.
 * A binding made before the top dialog opened is the screen's; one made
 * after it - the dialog's own, or a picker inside it - still answers.
 */
const openModals: number[] = [];

/** A reading of the clock, taken while a dialog renders - before any of its
 *  children bind their keys. */
export function modalStamp(): number {
  return seq++;
}

/** Marks a dialog open until the returned function is called. */
export function openModalLayer(stamp: number): () => void {
  openModals.push(stamp);
  return () => {
    const at = openModals.indexOf(stamp);
    if (at >= 0) openModals.splice(at, 1);
  };
}

/** True when a dialog opened after this binding was made, so it is not its key. */
function beneathDialog(hit: Shortcut): boolean {
  if (openModals.length === 0 || hit.whileTyping) return false;
  return (hit.stamp ?? 0) < Math.max(...openModals);
}

function announce() {
  for (const l of listeners) l();
}

function subscribe(l: () => void) {
  listeners.add(l);
  return () => {
    listeners.delete(l);
  };
}

let snapshot: Shortcut[] = [];
let dirty = true;

function getSnapshot(): Shortcut[] {
  if (dirty) {
    snapshot = [...registry.values()].map((stack) => stack[stack.length - 1]).sort(
      (a, b) => (order.get(a.combo) ?? 0) - (order.get(b.combo) ?? 0),
    );
    dirty = false;
  }
  return snapshot;
}

/** Everything currently bound, for the shortcut sheet. */
export function useShortcutList(): Shortcut[] {
  return useSyncExternalStore(subscribe, getSnapshot);
}

/** "Ctrl" on Windows and Linux, "Cmd" on a Mac, without asking twice. */
export const isMac =
  typeof navigator !== 'undefined' && /Mac|iPhone|iPad/.test(navigator.platform || '');

export const modLabel = isMac ? 'Cmd' : 'Ctrl';

/** Render a combo the way a person would read it: "mod+k" -> "Ctrl K". */
export function describeCombo(combo: string): string {
  return combo
    .split('+')
    .map((part) => {
      if (part === 'mod') return modLabel;
      if (part === 'shift') return 'Shift';
      if (part === 'alt') return isMac ? 'Option' : 'Alt';
      if (part === 'escape') return 'Esc';
      if (part === 'arrowup') return 'Up';
      if (part === 'arrowdown') return 'Down';
      if (part === 'enter') return 'Enter';
      if (/^f\d+$/.test(part)) return part.toUpperCase();
      if (part === '/') return '/';
      if (part === '?') return '?';
      return part.toUpperCase();
    })
    .join(' ');
}

function comboOf(e: KeyboardEvent): string {
  const parts: string[] = [];
  if (e.ctrlKey || e.metaKey) parts.push('mod');
  if (e.altKey) parts.push('alt');

  const key = e.key;

  // Shifted punctuation is identified by the character it produces, not by
  // Shift plus the key underneath — "?" is Shift+/ on one layout and its own
  // key on another, and only the character is stable across both.
  if (key.length === 1 && !/[a-z0-9]/i.test(key)) return [...parts, key].join('+');

  // For everything else Shift is a real modifier and has to be part of the
  // combo. Reading it off the character alone fails here: Shift+D arrives as
  // "D", one character long, and dropping the modifier silently turns
  // Ctrl+Shift+D into Ctrl+D.
  if (e.shiftKey) parts.push('shift');

  return [...parts, key.toLowerCase()].join('+');
}

function isTyping(target: EventTarget | null): boolean {
  const el = target as HTMLElement | null;
  if (!el) return false;
  const tag = el.tagName;
  return (
    tag === 'INPUT' ||
    tag === 'TEXTAREA' ||
    tag === 'SELECT' ||
    el.isContentEditable === true
  );
}

let attached = false;

function attach() {
  if (attached) return;
  attached = true;

  window.addEventListener(
    'keydown',
    (e) => {
      const combo = comboOf(e);
      const hit = active(combo);
      if (!hit) return;

      if (isTyping(e.target) && !hit.whileTyping) return;

      // Left alone, the key does what it would anyway - Enter presses the
      // focused button, an arrow moves through a list.
      if (beneathDialog(hit)) return;

      // Asked before the key is claimed, never after: returning here leaves
      // the keystroke to whatever would normally have handled it.
      if (hit.when && !hit.when()) return;

      // A browser shortcut we are deliberately taking over (Ctrl K is
      // "search" in some browsers) has to be stopped, or both fire.
      e.preventDefault();
      hit.handler(e);
    },
    // Capture, so a dialog that stops propagation on its own container
    // cannot silently disable Escape.
    true,
  );
}

/**
 * Bind one shortcut for as long as the component is mounted.
 *
 * The handler and the `when` guard are held in refs and read at key-press
 * time, so this registers once per mount rather than once per render.
 *
 * They used to sit in the dependency array. Every call site passes an inline
 * arrow, which is a new function on every render, so the effect re-ran on
 * every render: a Map write, a `seq` increment and an `announce()` per
 * shortcut per keystroke. `announce()` wakes every `useShortcutList`
 * subscriber, and `ShortcutHints` — mounted at the foot of most screens —
 * is one. On the pharmacy counter, with nine shortcuts on the page plus the
 * shell's five and the picker's four, a single character typed into the
 * medicine box re-registered eighteen bindings and re-rendered the hint strip
 * eighteen times. Invisible on a developer's laptop; not on the machine a
 * clinic buys.
 *
 * Refs are the right tool precisely because a keystroke is not a render: the
 * handler only has to be current when a key is actually pressed, and a ref is
 * always current by then. The old doc comment described a `deps` parameter
 * this function has never had.
 */
export function useHotkey(
  combo: string,
  label: string,
  group: string,
  handler: (e: KeyboardEvent) => void,
  opts: { whileTyping?: boolean; enabled?: boolean; when?: () => boolean } = {},
) {
  const { whileTyping = false, enabled = true, when } = opts;

  const handlerRef = useRef(handler);
  const whenRef = useRef(when);

  // useLayoutEffect, not render and not useEffect: assigning during render is
  // a side effect React is entitled to discard, and a plain effect runs after
  // paint, which would leave a stale handler for a key pressed in that gap.
  // Layout effects flush before the browser paints, so the ref is current by
  // the time anyone can press anything.
  useLayoutEffect(() => {
    handlerRef.current = handler;
    whenRef.current = when;
  });

  useEffect(() => {
    if (!enabled) return;
    attach();

    const key = combo.toLowerCase();

    // Stable wrappers: the registry holds these for the lifetime of the
    // binding, and they read whatever the refs currently point at.
    const stableHandler = (e: KeyboardEvent) => handlerRef.current(e);
    const stableWhen = () => (whenRef.current ? whenRef.current() : true);

    // Re-stamped on every registration, not just the first. Keeping the
    // first number a combo ever got meant the sheet ordered by whichever
    // screen happened to use F2 first, so a later screen's own keys were
    // listed after keys it shares with an earlier one. Effects run
    // child-before-parent, so this gives page shortcuts first, then the
    // ones that work anywhere.
    const stamp = seq++;
    order.set(key, stamp);

    const entry: Shortcut = { combo: key, label, group, handler: stableHandler, whileTyping, when: stableWhen, stamp };
    const stack = registry.get(key);
    if (stack) stack.push(entry);
    else registry.set(key, [entry]);
    dirty = true;
    announce();

    return () => {
      // Remove only this binding, wherever it sits in the stack. Whatever was
      // bound beneath it answers the key again; a newer binding above it
      // (two screens binding F2 in sequence during a route change) stays put.
      const current = registry.get(key);
      if (!current) return;
      const at = current.indexOf(entry);
      if (at < 0) return;
      current.splice(at, 1);
      if (current.length === 0) registry.delete(key);
      dirty = true;
      announce();
    };
  }, [combo, label, group, whileTyping, enabled]);
}
