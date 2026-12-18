import { useEffect, useState, type ReactNode } from 'react';
import { Link, Navigate, useLocation, useNavigate } from 'react-router-dom';
import { useAuth } from '../auth/AuthContext';
import { opensScreen } from '../auth/frontDesk';
import { useGeneralSettings } from '../settings/SettingsContext';
import { useModalBehaviour } from '../shell/useModalBehaviour';
import { MobileAppointments } from './MobileAppointments';
import { MobilePatients } from './MobilePatients';
import { MobileQueue } from './MobileQueue';
import { chooseView } from './phone';
import './mobile.css';

/** The desktop shell's theme key, so a phone and the desktop view agree. */
const THEME_KEY = 'sivayaanhms:theme';

/** Screens kept for a computer, by the start of their address. */
const DESKTOP_ONLY: [string, string][] = [
  ['/dashboard', 'The dashboard'],
  ['/reminders', 'Reminders'],
  ['/diagnostics', 'Diagnostics'],
  ['/pediatrics', 'Pediatrics'],
  ['/gynecology', 'Gynecology'],
  ['/dentist', 'The dentist screen'],
  ['/lab', 'The pathology lab'],
  ['/ip', 'In-patients'],
  ['/reports', 'Reports'],
  ['/pharmacy', 'The pharmacy counter'],
  ['/medicines', 'Medicines'],
  ['/inventory', 'Inventory'],
  ['/masters', 'Masters'],
  ['/settings', 'Settings'],
  ['/consultation', 'The consultation'],
];

const nameOf = (path: string) =>
  DESKTOP_ONLY.find(([to]) => path === to || path.startsWith(`${to}/`))?.[1] ?? 'This screen';

/**
 * The phone version of the clinic application: the front desk's three screens with a tab bar
 * along the bottom, and a card for every other screen offering the desktop view.
 *
 * Its own component, chosen in App.tsx in place of AppShell; nothing here changes the desktop.
 * The routes stay the desktop's (the same addresses work on both); this reads the address and
 * shows its own screen for it, never the desktop screen's Outlet.
 */
export function MobileShell() {
  const { session, logout } = useAuth();
  const role = session?.role;
  const general = useGeneralSettings();
  const location = useLocation();
  const navigate = useNavigate();
  const [moreOpen, setMoreOpen] = useState(false);

  // The same theme as the desktop view on this device: the clinic's, unless toggled here.
  const [theme, setTheme] = useState<string | null>(() => localStorage.getItem(THEME_KEY));
  const effectiveTheme = theme ?? (general?.theme === 'Dark' ? 'dark' : 'light');
  useEffect(() => { document.documentElement.dataset.theme = effectiveTheme; }, [effectiveTheme]);

  const opd = general?.opdEnabled !== false;
  const appointments = !!general?.appointmentsEnabled;
  const tabs: { to: string; label: string; icon: ReactNode; show: boolean }[] = [
    { to: '/', label: 'Queue', icon: <IconQueue />, show: opd },
    { to: '/patients', label: 'Patients', icon: <IconPeople />, show: true },
    { to: '/appointments', label: 'Appointments', icon: <IconCalendar />, show: appointments },
  ];
  const shown = tabs.filter((t) => t.show && opensScreen(role, t.to));
  const home = shown[0]?.to ?? '/patients';

  const path = location.pathname;
  let screen: ReactNode;
  if (path === '/') screen = opd ? <MobileQueue /> : <Navigate to={home} replace />;
  else if (path === '/patients') screen = <MobilePatients />;
  else if (path === '/appointments') screen = appointments ? <MobileAppointments /> : <Navigate to={home} replace />;
  else if (!opensScreen(role, path)) screen = <Navigate to={home} replace />;
  else screen = <NotOnPhone name={nameOf(path)} home={home} />;

  const toDesktop = () => {
    chooseView('desktop');
  };

  const toggleTheme = () => {
    const next = effectiveTheme === 'dark' ? 'light' : 'dark';
    localStorage.setItem(THEME_KEY, next);
    setTheme(next);
  };

  return (
    <div className="m-shell">
      <main className="m-main">{screen}</main>

      <nav className="m-tabs" aria-label="Screens">
        {shown.map((t) => (
          <Link key={t.to} to={t.to} className={path === t.to ? 'm-tab on' : 'm-tab'} aria-current={path === t.to ? 'page' : undefined}>
            {t.icon}
            <span>{t.label}</span>
          </Link>
        ))}
        <button type="button" className={moreOpen ? 'm-tab on' : 'm-tab'} onClick={() => setMoreOpen(true)}>
          <IconMenu />
          <span>More</span>
        </button>
      </nav>

      {moreOpen && (
        <MoreSheet
          clinic={session?.clinicName ?? 'Sivayaan HMS'}
          user={session?.username ?? ''}
          dark={effectiveTheme === 'dark'}
          onClose={() => setMoreOpen(false)}
          onTheme={toggleTheme}
          onDesktop={toDesktop}
          onPassword={() => { setMoreOpen(false); navigate('/change-password'); }}
          onSignOut={() => { logout(); navigate('/login'); }}
        />
      )}
    </div>
  );
}

function MoreSheet({ clinic, user, dark, onClose, onTheme, onDesktop, onPassword, onSignOut }: {
  clinic: string;
  user: string;
  dark: boolean;
  onClose: () => void;
  onTheme: () => void;
  onDesktop: () => void;
  onPassword: () => void;
  onSignOut: () => void;
}) {
  const cardRef = useModalBehaviour(onClose);
  return (
    <div className="m-sheet-backdrop" onClick={onClose}>
      <div className="m-sheet" ref={cardRef} role="dialog" aria-modal="true" aria-label="More" onClick={(e) => e.stopPropagation()}>
        <div className="m-sheet-grip" aria-hidden="true" />
        <div className="m-sheet-title">{clinic}</div>
        <p className="m-sheet-sub">Signed in as {user}</p>
        <button type="button" className="m-wide" onClick={onDesktop}>Use desktop view</button>
        <button type="button" className="m-wide" onClick={onTheme}>{dark ? 'Light theme' : 'Dark theme'}</button>
        <button type="button" className="m-wide" onClick={onPassword}>Change password</button>
        <button type="button" className="m-wide danger" onClick={onSignOut}>Sign out</button>
        <button type="button" className="m-wide ghost" onClick={onClose}>Close</button>
      </div>
    </div>
  );
}

/** A screen kept for a computer: said plainly, never a squeezed desktop layout. */
function NotOnPhone({ name, home }: { name: string; home: string }) {
  return (
    <div className="m-page m-not-here">
      <IconDesktop />
      <h1>Built for a computer</h1>
      <p>{name} needs a bigger screen. Open it on a computer or a tablet, or switch this phone to the desktop view.</p>
      <button type="button" className="m-wide" onClick={() => chooseView('desktop')}>Open desktop view</button>
      <Link to={home} className="button primary m-wide">Back to the front desk</Link>
    </div>
  );
}

/* Icons: the same 24px outline style as the desktop menu. */
const svg = (d: ReactNode) => (
  <svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">{d}</svg>
);
const IconQueue = () => svg(<><path d="M4 6h16M4 12h10M4 18h7" /><path d="M17 15l3 3-3 3" /></>);
const IconPeople = () => svg(<><circle cx="9" cy="8" r="3.5" /><path d="M2.5 20c.8-3.5 3.4-5.5 6.5-5.5s5.7 2 6.5 5.5" /><path d="M16 4.5a3.5 3.5 0 0 1 0 7M18 14.8c1.8.7 3 2.5 3.5 5.2" /></>);
const IconCalendar = () => svg(<><rect x="3.5" y="5" width="17" height="15" rx="2" /><path d="M3.5 10h17M8 3v4M16 3v4" /></>);
const IconMenu = () => svg(<path d="M4 7h16M4 12h16M4 17h16" />);
const IconDesktop = () => svg(<><rect x="3" y="4" width="18" height="12" rx="2" /><path d="M8 20h8M12 16v4" /></>);
