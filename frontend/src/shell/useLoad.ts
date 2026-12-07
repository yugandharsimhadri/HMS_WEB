import { useEffect } from 'react';

/**
 * Loads a screen's data, and loads it again when what it reads from changes.
 *
 * `load` must be memoised with useCallback: its identity is the dependency,
 * so the list the loader closes over - a date, a tab, a search term - is what
 * decides when it runs again. A loader that takes arguments is bound with its
 * own useCallback at the call site, which keeps the decision about *when* to
 * reload next to the values it depends on:
 *
 *     const loadThisDay = useCallback(() => loadDay(date), [loadDay, date]);
 *     useLoad(loadThisDay);
 *
 * Why this is a hook rather than the effect written out twenty-three times:
 *
 *  - It is the same four lines on every screen, and the lint rule
 *    react/set-state-in-effect reported every one of them. The rule is right
 *    in general - setting state during an effect renders once with the wrong
 *    value and again with the right one - but it reports any effect that
 *    calls a function whose body sets state, without seeing that the state is
 *    set after an await. Fetching a screen's data on mount is the one thing
 *    an effect is for, so the reasoning belongs in one documented place
 *    rather than as twenty-three suppressions or twenty-three ignored
 *    warnings.
 *  - Anything a loader does synchronously before its first await - setting a
 *    "loading" flag, clearing an error - does still render twice. That is
 *    cheap and usually invisible, because React drops a render that sets a
 *    value to what it already was. Work out anything else while rendering
 *    instead; that is what the rule is for, and what the warnings it found
 *    outside this pattern were fixed to do.
 */
export function useLoad(load: () => void | Promise<void>) {
  useEffect(() => { void load(); }, [load]);
}
