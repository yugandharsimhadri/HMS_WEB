import { useCallback, useEffect, useRef, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { api, ApiError } from '../api/client';
import type { DisplayBoard, DisplayDoctor } from '../api/types';
import { useLoad } from '../shell/useLoad';
import { FestiveHeaderStrip } from '../festive/FestiveDecor';
import { festiveKind, greetingText, useFestiveRoot } from '../festive/festive';
import {
  clockText, dateText, panelsToShow, pickableDoctors, sizeClass, troubleText, waitingText,
  type BoardTrouble,
} from '../tv/board';

/** How often the board asks. Fast enough that a token called at the desk is on
 *  the wall before the patient has stood up; slow enough to be nothing at all,
 *  even with fifty clinics on one server (the server keeps a built board for
 *  two seconds, so several televisions in one clinic cost one query). */
const POLL_MS = 5_000;

/** How long the corner controls stay up after the mouse stops. They are for the
 *  person setting the screen up, not for the waiting room. */
const IDLE_MS = 4_000;

/** Screen wake lock, named narrowly so this compiles whatever the DOM library
 *  of the day knows about. A television that blanks after ten minutes is not a
 *  waiting-room display. */
type WakeLockish = {
  request: (type: 'screen') => Promise<{ release: () => Promise<void> }>;
};

/**
 * The waiting-room television.
 *
 * Outside the application shell on purpose: no navigation, no clinic switcher,
 * and above all no sign-in name — this screen hangs where patients, families
 * and anyone walking past can read it. What the server sends it is a short list
 * of token codes and names and nothing else (WaitingDisplayService), so the
 * confidential half of a visit is not merely hidden here, it never arrives.
 *
 * Two ways in, both this same screen:
 *
 *   /tv            — the reception PC's second tab, on the session signed in there.
 *   /tv?key=...    — a television with no session at all, on the clinic's display key.
 *
 * and one rule that outranks the rest: **it never shows a login form**. The
 * ordinary 401 handling navigates to the sign-in page, which on a wall in a
 * waiting room would be both ugly and a little alarming, so this screen asks
 * with `api.getQuiet` and puts up a quiet card instead. It keeps polling, and
 * the moment somebody signs in at the desk the next poll succeeds and the board
 * comes back with nobody touching the television.
 */
export function TvBoardPage() {
  const [params, setParams] = useSearchParams();
  const displayKey = params.get('key');
  const chosen = params.get('doctor');

  const [board, setBoard] = useState<DisplayBoard | null>(null);
  const [trouble, setTrouble] = useState<BoardTrouble | null>(null);
  const [now, setNow] = useState(() => new Date());
  const [idle, setIdle] = useState(false);

  const path = displayKey
    ? `/api/display/board/public?key=${encodeURIComponent(displayKey)}`
    : '/api/display/board';

  const load = useCallback(async () => {
    try {
      setBoard(await api.getQuiet<DisplayBoard>(path));
      setTrouble(null);
    } catch (err) {
      const status = err instanceof ApiError ? err.status : 0;

      // A definite answer about who we are, rather than a network hiccup: stop
      // showing a queue that may be hours old. Anything else leaves the last
      // good board up with a quiet mark, because a television that blanks every
      // time a switch reboots is worse than one that is a few seconds behind.
      if (status === 401 || status === 403 || status === 404) {
        setBoard(null);
        setTrouble(displayKey ? 'closed' : 'paused');
      } else {
        setTrouble('offline');
      }
    }
  }, [path, displayKey]);

  useLoad(load);

  // Asking again, and the clock in the corner. The visibility handler is not
  // decoration: a browser throttles a background tab's timers to about once a
  // minute, so a screen brought back to the front has to catch up at once
  // rather than show a minute-old queue.
  useEffect(() => {
    const poll = setInterval(() => void load(), POLL_MS);
    const tick = setInterval(() => setNow(new Date()), 1_000);
    const onVisible = () => { if (document.visibilityState === 'visible') void load(); };
    document.addEventListener('visibilitychange', onVisible);
    return () => {
      clearInterval(poll);
      clearInterval(tick);
      document.removeEventListener('visibilitychange', onVisible);
    };
  }, [load]);

  // Dark while this screen is up, whatever the clinic's own theme is: a bright
  // white wall-sized panel in a waiting room glares, and the token has to be
  // the brightest thing on it. Restored on the way out, so going back to the
  // queue does not leave reception in the dark.
  useEffect(() => {
    const previous = document.documentElement.dataset.theme;
    document.documentElement.dataset.theme = 'dark';
    document.body.classList.add('tv-body');
    return () => {
      if (previous) document.documentElement.dataset.theme = previous;
      else delete document.documentElement.dataset.theme;
      document.body.classList.remove('tv-body');
    };
  }, []);

  // Keep the television awake. Ignored where the browser does not offer it, and
  // re-requested when the tab comes back: a wake lock is dropped on the way out
  // of view and is not given back by itself.
  useEffect(() => {
    const wakeLock = (navigator as Navigator & { wakeLock?: WakeLockish }).wakeLock;
    if (!wakeLock) return;

    let held: { release: () => Promise<void> } | null = null;
    let dropped = false;

    const hold = async () => {
      try {
        const lock = await wakeLock.request('screen');
        if (dropped) { void lock.release(); return; }
        held = lock;
      } catch {
        // Refused (not fullscreen, not permitted, battery saver). The screen
        // still works; it may sleep, which is the television's own setting.
      }
    };

    void hold();
    const again = () => { if (document.visibilityState === 'visible') void hold(); };
    document.addEventListener('visibilitychange', again);

    return () => {
      dropped = true;
      document.removeEventListener('visibilitychange', again);
      void held?.release();
    };
  }, []);

  // The corner controls fade out when nobody is touching the screen.
  const idleTimer = useRef<number | undefined>(undefined);
  useEffect(() => {
    const wake = () => {
      setIdle(false);
      window.clearTimeout(idleTimer.current);
      idleTimer.current = window.setTimeout(() => setIdle(true), IDLE_MS);
    };
    wake();
    window.addEventListener('pointermove', wake);
    window.addEventListener('keydown', wake);
    return () => {
      window.removeEventListener('pointermove', wake);
      window.removeEventListener('keydown', wake);
      window.clearTimeout(idleTimer.current);
    };
  }, []);

  const pickDoctor = (doctorId: string) => {
    const next = new URLSearchParams(params);
    if (doctorId) next.set('doctor', doctorId);
    else next.delete('doctor');
    // Into the address, not into component state: a television is set up once
    // and then bookmarked, restarted and left alone, and the screen has to come
    // back up pointed at the same doctor.
    setParams(next, { replace: true });
  };

  const fullScreen = () => {
    if (document.fullscreenElement) void document.exitFullscreen();
    else void document.documentElement.requestFullscreen().catch(() => { /* refused: F11 still works */ });
  };

  const panels = panelsToShow(board, chosen);
  // The festive theme rides on the board itself: no second request from the television.
  const festivity = festiveKind(board?.festive, false);
  useFestiveRoot(festivity);
  const doctors = pickableDoctors(board);

  return (
    <div className={`tv ${sizeClass(panels.length)}`}>
      <header className="tv-head">
        <span className="tv-clinic">{board?.clinicName ?? ''}</span>
        <span className="tv-when">
          {dateText(now)}
          <strong>{clockText(now)}</strong>
        </span>
        <FestiveHeaderStrip kind={festivity} />
      </header>

      <main className="tv-grid">
        {trouble && !board ? (
          <section className="tv-trouble">
            <h1>{troubleText(trouble).title}</h1>
            <p>{troubleText(trouble).detail}</p>
          </section>
        ) : panels.length === 0 ? (
          <section className="tv-trouble">
            <h1>No tokens yet</h1>
            <p>The queue for today has not started.</p>
          </section>
        ) : (
          panels.map((doctor) => <Panel key={doctor.doctorId} doctor={doctor} />)
        )}
      </main>

      <footer className="tv-foot">
        <span>Please wait for your token to be called.</span>
        {festivity && board?.festive && (
          <span className="tv-festive">
            {greetingText(board.festive.greeting, board.clinicName)}
            {board.festive.greetingLocal ? ` · ${board.festive.greetingLocal}` : ''}
          </span>
        )}
        {trouble === 'offline' && board && <span className="tv-stale">Reconnecting…</span>}
      </footer>

      <div className={`tv-controls${idle ? ' tv-controls-idle' : ''}`}>
        {doctors.length > 1 && (
          <select
            value={chosen ?? ''}
            onChange={(e) => pickDoctor(e.target.value)}
            aria-label="Which doctor this screen shows"
          >
            <option value="">All doctors</option>
            {doctors.map((d) => (
              <option key={d.doctorId} value={d.doctorId}>{d.doctorName}</option>
            ))}
          </select>
        )}
        <button type="button" className="ghost" onClick={fullScreen}>Full screen</button>
      </div>
    </div>
  );
}

/** One doctor's column: who is in, who is next, and how many are still to come. */
function Panel({ doctor }: { doctor: DisplayDoctor }) {
  return (
    <section className="tv-panel">
      <h2 className="tv-doctor">{doctor.doctorName}</h2>

      <p className="tv-label">Now serving</p>
      {doctor.nowServing ? (
        <>
          <p className="tv-token">{doctor.nowServing.tokenCode}</p>
          <p className="tv-name">{doctor.nowServing.patientName}</p>
        </>
      ) : (
        <p className="tv-token tv-token-none">—</p>
      )}

      {doctor.next.length > 0 && (
        <>
          <p className="tv-label">Next</p>
          <ul className="tv-next">
            {doctor.next.map((token) => (
              <li key={token.tokenCode}>
                <span className="tv-next-token">{token.tokenCode}</span>
                <span className="tv-next-name">{token.patientName}</span>
              </li>
            ))}
          </ul>
        </>
      )}

      <p className="tv-count">{waitingText(doctor.waiting)}</p>
    </section>
  );
}
