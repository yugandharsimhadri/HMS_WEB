import { useCallback, useMemo, useState } from 'react';
import { api, ApiError } from '../api/client';
import type { FestiveKind, FestiveThemeEdit, FestiveThemeView, PlatformClinic } from '../api/types';
import { useLoad } from '../shell/useLoad';
import { FestiveScene, FestiveStrip } from '../festive/FestiveArt';
import { addYear, daysBetween, greetingText, localToday, savedMessage, themeStatus } from '../festive/festive';

/**
 * Festive themes: support decides when Christmas and Sankranthi decorate the clinics' screens, and
 * which clinics. One theme a day; a clinic can still switch them off in its Settings, and anyone
 * can hide them on their own computer. Nothing printed changes.
 */
export function PlatformThemesPanel({ clinics }: { clinics: PlatformClinic[] }) {
  const [themes, setThemes] = useState<FestiveThemeView[]>([]);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    setError(null);
    try {
      setThemes(await api.get<FestiveThemeView[]>('/api/platform/themes'));
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not load the festive themes.');
    }
  }, []);

  useLoad(load);

  return (
    <section className="card">
      <h2>Festive themes</h2>
      <p className="hint">
        Decorations for a festival on the clinics&apos; screens: the festive colours, a greeting and a line of lights in the
        header, and a picture in empty space at the bottom of a screen, on the waiting-room television and on the sign-in
        page. They never cover anything a clinic uses or take its room, and nothing printed changes. Only one theme shows
        on a day. A clinic can switch them off in Settings; anyone can hide them on their own computer.
      </p>
      {error && <p className="auth-error">{error}</p>}
      {themes.map((t) => <ThemeCard key={t.kind} theme={t} clinics={clinics} onSaved={load} />)}
    </section>
  );
}

function ThemeCard({ theme, clinics, onSaved }: { theme: FestiveThemeView; clinics: PlatformClinic[]; onSaved: () => Promise<void> }) {
  const [edit, setEdit] = useState<FestiveThemeEdit>(() => ({
    isOn: theme.isOn,
    startsOn: theme.startsOn.slice(0, 10),
    endsOn: theme.endsOn.slice(0, 10),
    greeting: theme.greeting,
    greetingLocal: theme.greetingLocal,
    everyClinic: theme.everyClinic,
    clinicIds: theme.clinicIds,
  }));
  const [search, setSearch] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [status, setStatus] = useState<string | null>(null);

  const change = (patch: Partial<FestiveThemeEdit>) => { setStatus(null); setEdit((e) => ({ ...e, ...patch })); };
  const chosen = useMemo(() => new Set(edit.clinicIds), [edit.clinicIds]);
  const shown = useMemo(() => {
    const term = search.trim().toLowerCase();
    return term ? clinics.filter((c) => c.clinicName.toLowerCase().includes(term) || c.slug.toLowerCase().includes(term)) : clinics;
  }, [clinics, search]);
  const toggleClinic = (id: string) =>
    change({ clinicIds: chosen.has(id) ? edit.clinicIds.filter((c) => c !== id) : [...edit.clinicIds, id] });

  const save = async () => {
    setBusy(true);
    setError(null);
    setStatus(null);
    try {
      await api.put(`/api/platform/themes/${theme.kind}`, {
        ...edit,
        greetingLocal: edit.greetingLocal?.trim() ? edit.greetingLocal : null,
        clinicIds: edit.everyClinic ? [] : edit.clinicIds,
      });
      setStatus(savedMessage(edit.isOn, edit.startsOn, edit.endsOn, localToday()));
      await onSaved();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not save the theme.');
    } finally {
      setBusy(false);
    }
  };

  const today = localToday();
  const days = edit.startsOn && edit.endsOn ? daysBetween(edit.startsOn, edit.endsOn) + 1 : 0;
  const swatch = theme.kind === 'Christmas' ? ['christmas-a', 'christmas-b'] : ['sankranthi-a', 'sankranthi-b'];
  const sample = clinics[0]?.clinicName ?? 'City Care Clinic';

  return (
    <div className="card settings-form" style={{ marginTop: 'var(--gap)' }}>
      <div className="inline-form">
        <h3>
          <span className={`festive-swatch ${swatch[0]}`} /><span className={`festive-swatch ${swatch[1]}`} /> {label(theme.kind)}
        </h3>
        <span className="hint">{themeStatus(edit.isOn, edit.startsOn, edit.endsOn, today)}</span>
      </div>

      <label className="checkbox-label module-toggle">
        <input type="checkbox" checked={edit.isOn} onChange={() => change({ isOn: !edit.isOn })} />
        <span><strong>On</strong> <span className="hint">(shows on the days below; off, it shows nowhere)</span></span>
      </label>

      <div className="settings-row">
        <label htmlFor={`fest-from-${theme.kind}`}>From</label>
        <input id={`fest-from-${theme.kind}`} type="date" value={edit.startsOn} onChange={(e) => change({ startsOn: e.target.value })} />
      </div>
      <div className="settings-row">
        <label htmlFor={`fest-to-${theme.kind}`}>To</label>
        <input id={`fest-to-${theme.kind}`} type="date" value={edit.endsOn} onChange={(e) => change({ endsOn: e.target.value })} />
        <button type="button" onClick={() => change({ startsOn: addYear(edit.startsOn), endsOn: addYear(edit.endsOn) })}>Next year</button>
        {days > 0 && <span className="hint">{days} day{days === 1 ? '' : 's'}, both days included</span>}
      </div>
      <div className="settings-row">
        <label htmlFor={`fest-greet-${theme.kind}`}>Greeting</label>
        <input id={`fest-greet-${theme.kind}`} value={edit.greeting} maxLength={80} onChange={(e) => change({ greeting: e.target.value })} />
      </div>
      <p className="hint">Write {'{clinic}'} where the clinic&apos;s name goes. The sign-in page, where nobody has said which clinic yet, shows Sivayaan HMS.</p>
      <div className="settings-row">
        <label htmlFor={`fest-local-${theme.kind}`}>In the local language</label>
        <input id={`fest-local-${theme.kind}`} value={edit.greetingLocal ?? ''} maxLength={80}
               onChange={(e) => change({ greetingLocal: e.target.value })} placeholder="Optional" />
      </div>

      <fieldset className="ip-rules">
        <legend>Which clinics</legend>
        <label className="checkbox-label">
          <input type="radio" name={`fest-who-${theme.kind}`} checked={edit.everyClinic} onChange={() => change({ everyClinic: true })} />
          <span>Every clinic <span className="hint">(and the sign-in page)</span></span>
        </label>
        <label className="checkbox-label">
          <input type="radio" name={`fest-who-${theme.kind}`} checked={!edit.everyClinic} onChange={() => change({ everyClinic: false })} />
          <span>Only the clinics chosen below {!edit.everyClinic && <span className="hint">({chosen.size} chosen)</span>}</span>
        </label>
        {!edit.everyClinic && (
          <>
            <input type="search" placeholder="Find a clinic" value={search} onChange={(e) => setSearch(e.target.value)} />
            <div className="festive-clinics">
              {shown.map((c) => (
                <label key={c.tenantId}>
                  <input type="checkbox" checked={chosen.has(c.tenantId)} onChange={() => toggleClinic(c.tenantId)} />
                  {c.clinicName}
                </label>
              ))}
              {shown.length === 0 && <span className="hint">No clinic matches.</span>}
            </div>
          </>
        )}
      </fieldset>

      <p className="hint">How it looks (the header and the picture under a screen):</p>
      <div className="festive-preview" aria-hidden="true">
        <div className={`festive-preview-bar ${theme.kind.toLowerCase()}`}>
          {greetingText(edit.greeting, sample)}{edit.greetingLocal?.trim() ? ` · ${edit.greetingLocal}` : ''}
          <div className="festive-strip"><FestiveStrip kind={theme.kind} /></div>
        </div>
        <div className="festive-preview-scene"><FestiveScene kind={theme.kind} /></div>
      </div>

      {error && <p className="auth-error">{error}</p>}
      {status && <p className="hint">{status}</p>}
      {theme.updatedAt && <p className="hint">Last changed {theme.updatedAt.slice(0, 16).replace('T', ' ')}{theme.updatedBy ? ` by ${theme.updatedBy}` : ''}.</p>}
      <div className="overlay-actions">
        <button type="button" className="primary" disabled={busy} onClick={() => void save()}>{busy ? 'Saving…' : `Save ${label(theme.kind)}`}</button>
      </div>
    </div>
  );
}

function label(kind: FestiveKind) {
  return kind === 'Christmas' ? 'Christmas' : 'Sankranthi';
}
