import { useCallback, useEffect, useMemo, useState } from 'react';
import { api, ApiError } from '../api/client';
import type {
  ReminderDay,
  ReminderFilter,
  ReminderItem,
  ReminderSendSummary,
  ReminderSourceKind,
  ReminderSummary,
  WhatsAppReminderStatus,
} from '../api/types';
import { ReasonDialog } from '../shell/ReasonDialog';
import { useGeneralSettings } from '../settings/SettingsContext';
import { useLoad } from '../shell/useLoad';

/** The desktop's ReminderLeadDayOptions. Editable in the desktop, so the
 * field stays a number input with these as quick picks rather than a
 * closed dropdown. */
const LEAD_DAY_OPTIONS = [1, 3, 7, 14, 30];

/** Follow-ups are the follow-up date the doctor set on the prescription;
 * vaccinations are doses due by the child's age and the schedule (shown only
 * with Pediatrics on). */
const REMINDER_FILTERS: { value: ReminderFilter; label: string; title: string }[] = [
  { value: 'All', label: 'All', title: 'Everything due' },
  { value: 'FollowUp', label: 'Follow-ups', title: 'The follow-up date the doctor set on the prescription' },
  { value: 'Vaccination', label: 'Vaccinations', title: "Vaccine doses due by the child's age and the schedule" },
  { value: 'Appointment', label: 'Appointments', title: 'Appointments booked' },
];

const KIND_LABEL: Record<ReminderSourceKind, string> = {
  FollowUp: 'follow-up',
  VaccineDue: 'vaccination',
  Appointment: 'appointment',
  DentalSitting: 'dental sitting',
};

const shortDate = (iso: string) => new Date(iso).toLocaleDateString(undefined, { day: 'numeric', month: 'short', year: 'numeric' });
const dateTime = (iso: string) => new Date(iso).toLocaleString([], { day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' });
const viaLabel = (via: ReminderItem['remindedVia']) => (via === 'Whatsapp' ? 'WhatsApp' : 'marked');

type SortKey = 'due' | 'lastVisit';
type Sort = { key: SortKey; desc: boolean } | null;

/** Midnight today, so "overdue" means a date genuinely past and not merely
 * earlier this morning. */
const startOfToday = () => { const d = new Date(); d.setHours(0, 0, 0, 0); return d; };

const isOverdue = (iso: string) => new Date(iso) < startOfToday();

/** The reminders in a row: a combined row carries its parts, a plain one is
 * its own only part. */
const partsOf = (r: ReminderItem): ReminderItem[] => (r.parts.length > 0 ? r.parts : [r]);

/** The overdue vaccine doses in a row — the only thing that can be skipped.
 * A follow-up or an appointment that has passed is a different conversation
 * and is left alone. */
const skippableParts = (r: ReminderItem) =>
  partsOf(r).filter((p) => p.sourceKind === 'VaccineDue' && isOverdue(p.dueOn));

/** Names the one dose, or counts them: several doses overdue together is one
 * decision at the desk, and the question should read like that decision. */
const skipQuestion = (r: ReminderItem) => {
  const doses = skippableParts(r);
  const what = doses.length === 1 ? doses[0].description : `${doses.length} overdue doses`;
  return `Stop reminding ${r.patientName} about ${what}?`;
};

/** Sorted by the chosen column; a patient never seen goes last either way. */
function sortRows(rows: ReminderItem[], sort: Sort): ReminderItem[] {
  if (!sort) return rows;
  const value = (r: ReminderItem) => (sort.key === 'due' ? r.dueOn : r.lastVisitOn);
  return [...rows].sort((a, b) => {
    const x = value(a), y = value(b);
    if (!x || !y) return x ? -1 : y ? 1 : 0;
    const c = new Date(x).getTime() - new Date(y).getTime();
    return sort.desc ? -c : c;
  });
}

/**
 * The reminder call list, on its own in the menu: one row per patient, with
 * when they last came and when they were last reminded, and at the top how
 * many patients were reminded today and this week and the last reminder sent.
 */
export function RemindersPage() {
  const general = useGeneralSettings();

  const [leadDays, setLeadDays] = useState('3');
  const [filter, setFilter] = useState<ReminderFilter>('All');
  const [reminders, setReminders] = useState<ReminderItem[]>([]);
  const [summary, setSummary] = useState<ReminderSummary | null>(null);
  const [error, setError] = useState<string | null>(null);
  // Ticked rows, by `${sourceKind}-${sourceId}` — the same key the table uses,
  // so a reload that reorders the list keeps the right rows ticked.
  const [ticked, setTicked] = useState<Set<string>>(new Set());
  const [waStatus, setWaStatus] = useState<WhatsAppReminderStatus | null>(null);
  const [waBusy, setWaBusy] = useState(false);
  const [waResult, setWaResult] = useState<ReminderSendSummary | null>(null);
  // Null: the list's own order (still to remind first, earliest due first).
  const [sort, setSort] = useState<Sort>(null);
  /** The row whose overdue doses are being taken off the call list, once the
   * operator has said why. Null when the dialog is closed. */
  const [skipping, setSkipping] = useState<ReminderItem | null>(null);
  const sortBy = (key: SortKey) =>
    setSort((s) => (s?.key === key ? { key, desc: !s.desc } : { key, desc: key === 'lastVisit' }));
  const arrow = (key: SortKey) => (sort?.key === key ? (sort.desc ? ' ↓' : ' ↑') : '');

  const days = Math.max(0, Number(leadDays) || 0);

  const load = useCallback(async (lead: number, show: ReminderFilter) => {
    try {
      const day = await api.get<ReminderDay>(`/api/appointments/reminders/day?leadDays=${lead}&filter=${show}`);
      if (!day.items || !day.summary) { setError('Could not load reminders.'); return; }
      setReminders(day.items);
      setSummary(day.summary);
      setError(null);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not load reminders.');
    }
  }, []);

  const loadTheseReminders = useCallback(() => load(days, filter), [load, days, filter]);
  useLoad(loadTheseReminders);

  useEffect(() => {
    void api
      .remembered<WhatsAppReminderStatus>('/api/appointments/reminders/whatsapp')
      .then(setWaStatus)
      .catch(() => setWaStatus(null));
  }, []);

  // Only ticks on rows still on the list count: a row that has left it
  // (window narrowed, filter changed, appointment cancelled) must not stay
  // ticked out of sight and be sent with the next press.
  const picked = useMemo(() => {
    const onScreen = new Set(reminders.map((r) => `${r.sourceKind}-${r.sourceId}`));
    return new Set([...ticked].filter((k) => onScreen.has(k)));
  }, [ticked, reminders]);

  const toggleReminder = async (r: ReminderItem) => {
    setError(null);
    try {
      await api.post('/api/appointments/reminders/toggle', {
        sourceKind: r.sourceKind,
        sourceId: r.sourceId,
        patientId: r.patientId,
        dueOn: r.dueOn,
        isReminded: r.isReminded,
        // One row per patient: the server marks every reminder the row showed.
        leadDays: days,
        filter,
      });
      await load(days, filter);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not update the reminder.');
    }
  };

  /**
   * Takes the row's overdue doses off the call list. Every overdue dose in
   * the row goes at once rather than one press each: a child who missed
   * three doses is one decision at the desk, not three, and clearing them
   * together is what leaves the next dose actually due showing in its place.
   */
  const skipOverdue = (r: ReminderItem) => {
    if (skippableParts(r).length === 0) return;
    setError(null);
    setSkipping(r);
  };

  /** The reason the operator gave, applied to every overdue dose in the row.
   * Errors are thrown on, not swallowed: ReasonDialog shows them on itself and
   * keeps the reason typed, so a refusal does not cost the operator their words. */
  const confirmSkip = async (reason: string) => {
    if (!skipping) return;
    for (const dose of skippableParts(skipping)) {
      await api.post('/api/appointments/reminders/skip', {
        sourceKind: dose.sourceKind,
        sourceId: dose.sourceId,
        patientId: dose.patientId,
        dueOn: dose.dueOn,
        reason,
      });
    }
    setSkipping(null);
    await load(days, filter);
  };

  const reminderKey = (r: ReminderItem) => `${r.sourceKind}-${r.sourceId}`;
  const sendable = reminders.filter((r) => !!r.patientPhone);
  const allPicked = sendable.length > 0 && sendable.every((r) => picked.has(reminderKey(r)));
  const outstanding = reminders.filter((r) => !r.isReminded).length;

  const togglePick = (r: ReminderItem) =>
    setTicked((current) => {
      const next = new Set(current);
      const key = reminderKey(r);
      if (next.has(key)) next.delete(key);
      else next.add(key);
      return next;
    });

  const pickAll = (on: boolean) => setTicked(on ? new Set(sendable.map(reminderKey)) : new Set());
  const pickNotReminded = () => setTicked(new Set(sendable.filter((r) => !r.isReminded).map(reminderKey)));

  const sendWhatsApp = async () => {
    const chosen = reminders.filter((r) => picked.has(reminderKey(r)));
    if (chosen.length === 0) return;
    if (!window.confirm(`Send the WhatsApp reminder to ${chosen.length} patient(s)?`)) return;

    setError(null);
    setWaResult(null);
    setWaBusy(true);
    try {
      const result = await api.post<ReminderSendSummary>('/api/appointments/reminders/whatsapp', {
        items: chosen.map((r) => ({ sourceKind: r.sourceKind, sourceId: r.sourceId })),
        leadDays: days,
        filter,
      });
      setWaResult(result);
      // Sent rows are done; failed ones stay ticked so they can be tried again.
      const sent = new Set(result.results.filter((x) => x.outcome === 'sent' || x.outcome === 'alreadySent')
        .map((x) => `${x.sourceKind}-${x.sourceId}`));
      setTicked((current) => new Set([...current].filter((k) => !sent.has(k))));
      await load(days, filter);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not send the WhatsApp reminders.');
    } finally {
      setWaBusy(false);
    }
  };

  const peak = Math.max(1, ...(summary?.lastSevenDays.map((d) => d.count) ?? [0]));

  return (
    <div className="page">
      <div className="page-head">
        <div>
          <h1>Reminders</h1>
          <p className="hint">
            One row per patient: the doctor&apos;s follow-ups, vaccinations due and appointments
            {reminders.length > 0 && ` · ${outstanding} of ${reminders.length} still to remind`}
          </p>
        </div>
      </div>

      {summary && (
        <div className="kpi-row reminder-kpis">
          <div className="kpi">
            <span className="kpi-label">Reminded today</span>
            <span className="kpi-value">{summary.today}</span>
            <span className="kpi-delta">{summary.todayWhatsApp} on WhatsApp</span>
          </div>
          <div className="kpi">
            <span className="kpi-label">This week</span>
            <span className="kpi-value">{summary.thisWeek}</span>
            <span className="kpi-delta">since {shortDate(summary.weekStartsOn)} · {summary.thisWeekWhatsApp} on WhatsApp</span>
          </div>
          <div className="kpi">
            <span className="kpi-label">Last 7 days</span>
            <div className="reminder-days" role="list" aria-label="Patients reminded each day">
              {summary.lastSevenDays.map((d) => (
                <div key={d.date} role="listitem" className="reminder-day"
                     title={`${shortDate(d.date)}: ${d.count} reminded, ${d.whatsApp} on WhatsApp`}>
                  <span className="reminder-day-count">{d.count}</span>
                  <span className="reminder-day-bar" style={{ height: `${Math.round((d.count / peak) * 28) + 2}px` }} />
                  <span className="reminder-day-label">{new Date(d.date).toLocaleDateString([], { weekday: 'narrow' })}</span>
                </div>
              ))}
            </div>
          </div>
          <div className="kpi">
            <span className="kpi-label">Last reminder sent</span>
            {summary.lastSent ? (
              <>
                <span className="kpi-value reminder-last">{dateTime(summary.lastSent.on)}</span>
                <span className="kpi-delta">
                  {summary.lastSent.patientName} · {KIND_LABEL[summary.lastSent.kind]} · {viaLabel(summary.lastSent.channel)}
                  {summary.lastSent.by && ` by ${summary.lastSent.by}`}
                </span>
              </>
            ) : (
              <span className="kpi-delta">None yet</span>
            )}
          </div>
        </div>
      )}

      <div className="inline-form">
        <label>Due within</label>
        <input type="number" min={0} value={leadDays} onChange={(e) => setLeadDays(e.target.value)} style={{ width: '5rem' }} />
        <span className="hint">days</span>
        <div className="chips">
          {LEAD_DAY_OPTIONS.map((n) => (
            <button key={n} type="button" className={String(n) === leadDays ? 'tab active' : 'tab'} onClick={() => setLeadDays(String(n))}>
              {n}
            </button>
          ))}
        </div>
      </div>

      <div className="inline-form">
        <label>Show</label>
        <div className="chips" role="group" aria-label="Show reminders of">
          {REMINDER_FILTERS.filter((f) => (f.value !== 'Vaccination' || general?.pediatricsEnabled)
                                       && (f.value !== 'Appointment' || general?.appointmentsEnabled)).map((f) => (
            <button
              key={f.value}
              type="button"
              title={f.title}
              aria-pressed={filter === f.value}
              className={filter === f.value ? 'tab active' : 'tab'}
              onClick={() => setFilter(f.value)}
            >
              {f.label}
            </button>
          ))}
        </div>
        <span className="hint">
          {filter === 'FollowUp'
            ? "The follow-up date the doctor set on the prescription"
            : filter === 'Vaccination' ? "Doses due by the child's age and the vaccination schedule" : ''}
        </span>
      </div>

      <div className="inline-form whatsapp-bar">
        <button
          type="button"
          className="primary"
          disabled={waBusy || picked.size === 0 || !waStatus?.available}
          onClick={() => void sendWhatsApp()}
          title={waStatus && !waStatus.available ? waStatus.reason ?? undefined : 'Sends the approved reminder template to every ticked patient'}
        >
          {waBusy ? 'Sending…' : `Send WhatsApp reminder${picked.size > 0 ? ` (${picked.size})` : ''}`}
        </button>
        <button type="button" className="ghost" disabled={waBusy || sendable.length === 0} onClick={pickNotReminded}>
          Tick all not reminded
        </button>
        {picked.size > 0 && (
          <button type="button" className="ghost" disabled={waBusy} onClick={() => pickAll(false)}>Clear ticks</button>
        )}
        {waStatus && !waStatus.available && <span className="hint">{waStatus.reason}</span>}
        {waStatus?.available && waStatus.logOnly && (
          <span className="hint">WhatsApp is not set up on the server yet: reminders are only written to its log.</span>
        )}
      </div>

      {error && <p className="auth-error">{error}</p>}

      {waResult && (
        <section className="card whatsapp-result">
          <strong>
            WhatsApp reminders: {waResult.sent} sent
            {waResult.skipped > 0 && ` · ${waResult.skipped} skipped`}
            {waResult.failed > 0 && ` · ${waResult.failed} failed`}
          </strong>
          {waResult.results.some((x) => x.outcome !== 'sent') && (
            <ul>
              {waResult.results.filter((x) => x.outcome !== 'sent').map((x) => (
                <li key={`${x.sourceKind}-${x.sourceId}`} className={x.outcome === 'failed' ? 'failed' : undefined}>
                  {x.patientName || 'A reminder'}: {x.message}
                </li>
              ))}
            </ul>
          )}
          <button type="button" className="ghost" onClick={() => setWaResult(null)}>Done</button>
        </section>
      )}

      <section className="card">
        <table>
          <thead>
            <tr>
              <th>
                <input
                  type="checkbox"
                  checked={allPicked}
                  disabled={sendable.length === 0}
                  onChange={(e) => pickAll(e.target.checked)}
                  aria-label="Tick every reminder with a phone number"
                />
              </th>
              <th aria-sort={sort?.key === 'due' ? (sort.desc ? 'descending' : 'ascending') : 'none'}>
                <button type="button" className="th-sort" onClick={() => sortBy('due')} title="Sort by due date">Due{arrow('due')}</button>
              </th>
              <th>Patient</th>
              <th aria-sort={sort?.key === 'lastVisit' ? (sort.desc ? 'descending' : 'ascending') : 'none'}>
                <button type="button" className="th-sort" onClick={() => sortBy('lastVisit')} title="Sort by last visit">Last visit{arrow('lastVisit')}</button>
              </th>
              <th>What</th><th>Reminded</th><th></th>
            </tr>
          </thead>
          <tbody>
            {sortRows(reminders, sort).map((r) => {
              const overdue = isOverdue(r.dueOn);
              const canSkip = skippableParts(r).length > 0;
              return (
              <tr
                key={reminderKey(r)}
                className={[
                  picked.has(reminderKey(r)) ? 'selected-row' : '',
                  // Which way the date falls decides how hard the row reads:
                  // something already missed is a different job from
                  // something coming up, and the desk sorts by eye first.
                  overdue ? 'reminder-overdue' : 'reminder-upcoming',
                ].filter(Boolean).join(' ')}
              >
                <td>
                  <input
                    type="checkbox"
                    checked={picked.has(reminderKey(r))}
                    disabled={!r.patientPhone}
                    onChange={() => togglePick(r)}
                    aria-label={`Tick ${r.patientName}`}
                    title={r.patientPhone ? undefined : 'No phone number on file'}
                  />
                </td>
                <td className="nowrap">
                  {shortDate(r.dueOn)}
                  <div className="hint">{overdue ? 'Overdue' : 'Upcoming'}</div>
                </td>
                <td>
                  <strong>{r.patientName}</strong>
                  <div className="hint">{[r.patientAge, r.patientPhone || 'No phone', r.patientAlternatePhone && `alt ${r.patientAlternatePhone}`].filter(Boolean).join(' · ')}</div>
                </td>
                <td className="nowrap">{r.lastVisitOn ? shortDate(r.lastVisitOn) : <span className="hint">Not seen yet</span>}</td>
                <td className="reminder-what">
                  {/* A combined row lists each reason on its own line. */}
                  {r.parts.length > 1
                    ? r.description.split(' · ').map((line) => <div key={line}>{line}</div>)
                    : r.description}
                </td>
                <td>
                  <span className={r.remindedVia === 'Whatsapp' && r.isReminded ? 'badge whatsapp' : 'badge'}>{r.statusLabel}</span>
                  {/* The last reminder of anything for this patient, by either channel. */}
                  <div className="hint">
                    {r.lastRemindedOn ? `Last: ${dateTime(r.lastRemindedOn)} · ${viaLabel(r.lastRemindedVia)}` : 'Never reminded'}
                  </div>
                </td>
                <td className="row-actions">
                  <button type="button" onClick={() => void toggleReminder(r)}>
                    {r.isReminded ? 'Mark not reminded' : 'Mark reminded'}
                  </button>
                  {canSkip && (
                    <button
                      type="button"
                      className="ghost"
                      title="Take the overdue dose(s) off the call list; the next dose takes their place"
                      onClick={() => skipOverdue(r)}
                    >
                      Skip overdue
                    </button>
                  )}
                </td>
              </tr>
              );
            })}
            {reminders.length === 0 && <tr><td colSpan={7}>Nothing due in this window.</td></tr>}
          </tbody>
        </table>
      </section>

      {skipping && (
        <ReasonDialog
          title="Stop chasing these doses"
          question={skipQuestion(skipping)}
          confirmLabel="Skip them"
          placeholder="Why is this dose no longer being chased?"
          onConfirm={confirmSkip}
          onClose={() => setSkipping(null)}
        >
          <p className="hint">
            They come off the call list for good. The patient&rsquo;s next dose takes their place.
          </p>
        </ReasonDialog>
      )}
    </div>
  );
}
