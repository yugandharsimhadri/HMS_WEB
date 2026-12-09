import { useGeneralSettings } from '../settings/SettingsContext';
import { useCallback, useEffect, useMemo, useState } from 'react';
import { NavLink, Outlet, useNavigate } from 'react-router-dom';
import { useAuth } from '../auth/AuthContext';
import { CommandPalette, type Destination, type PaletteAction } from '../shell/CommandPalette';
import { ShortcutSheet } from '../shell/ShortcutSheet';
import { ANYWHERE, describeCombo, useHotkey } from '../shell/hotkeys';
import {
  IconBell, IconCalendar, IconDashboard, IconDensity, IconDentist, IconDiagnostics, IconHelp,
  IconInventory, IconKey, IconLab, IconBed, IconMedicines, IconMoon, IconPatients, IconPediatrics, IconGynecology,
  IconMasters, IconPharmacy, IconQueue, IconReports, IconSearch, IconSettings, IconSignOut,
  IconSidebar, IconSun,
} from '../shell/icons';

/** Where the local overrides live. The clinic's own default still comes from
 *  Settings; these two only record what this person chose on this machine. */
const THEME_KEY = 'sivayaanhms:theme';
const DENSITY_KEY = 'sivayaanhms:density';
const NAV_KEY = 'sivayaanhms:nav';

type Theme = 'light' | 'dark';
type Density = 'dense' | 'comfortable';

/** Open shows each menu item's name beside its icon; closed is the icon rail. What this person
 *  chose on this machine wins; before any choice, wide screens start open so new staff can learn
 *  the icons, and tablets and narrow windows start closed to keep the room for the screen. */
function initialNavOpen(): boolean {
  const saved = localStorage.getItem(NAV_KEY);
  if (saved === 'open') return true;
  if (saved === 'closed') return false;
  return window.innerWidth >= 1024;
}

function applyTheme(theme: Theme) {
  document.documentElement.dataset.theme = theme;
}

function applyDensity(density: Density) {
  document.documentElement.dataset.density = density;
}

export function AppShell() {
  const { session, logout } = useAuth();
  const navigate = useNavigate();
  // From the shared provider, which also owns re-reading it when Features
  // is saved — the rail, the palette and the shortcut sheet all read this
  // one value, so they cannot disagree about which modules exist.
  const general = useGeneralSettings();

  const [paletteOpen, setPaletteOpen] = useState(false);
  const [sheetOpen, setSheetOpen] = useState(false);

  // Dense is the default because this is a counter tool. Anyone who wants
  // room can take it, and the choice sticks.
  const [density, setDensity] = useState<Density>(
    () => (localStorage.getItem(DENSITY_KEY) as Density | null) ?? 'dense',
  );
  const [navOpen, setNavOpen] = useState(initialNavOpen);
  const [theme, setTheme] = useState<Theme | null>(
    () => localStorage.getItem(THEME_KEY) as Theme | null,
  );

  // The clinic's stored theme is the starting point; a local toggle overrides
  // it. `GeneralSettings.Theme` was carried across in the port and then read
  // by nothing at all, which is why the setting appeared to do nothing.
  const effectiveTheme: Theme = theme ?? (general?.theme === 'Dark' ? 'dark' : 'light');

  useEffect(() => { applyTheme(effectiveTheme); }, [effectiveTheme]);
  useEffect(() => { applyDensity(density); }, [density]);

  const toggleTheme = useCallback(() => {
    setTheme((current) => {
      const base = current ?? (general?.theme === 'Dark' ? 'dark' : 'light');
      const next: Theme = base === 'dark' ? 'light' : 'dark';
      localStorage.setItem(THEME_KEY, next);
      return next;
    });
  }, [general?.theme]);

  const toggleDensity = useCallback(() => {
    setDensity((current) => {
      const next: Density = current === 'dense' ? 'comfortable' : 'dense';
      localStorage.setItem(DENSITY_KEY, next);
      return next;
    });
  }, []);

  const toggleNav = useCallback(() => {
    setNavOpen((open) => {
      localStorage.setItem(NAV_KEY, open ? 'closed' : 'open');
      return !open;
    });
  }, []);

  const onLogout = useCallback(() => {
    logout();
    navigate('/login');
  }, [logout, navigate]);

  // Which modules are on. Everything below reads this one list so the rail,
  // the palette and the shortcut sheet can never disagree about what exists.
  const items = useMemo(() => {
    const on = (flag: boolean | undefined, fallback = false) => flag ?? fallback;
    return [
      { to: '/dashboard', label: 'Dashboard', group: 'Go to', icon: IconDashboard, show: true, end: false },
      { to: '/', label: 'OPD Queue', group: 'Go to', icon: IconQueue, show: general?.opdEnabled !== false, end: true, keywords: 'queue token visit' },
      { to: '/patients', label: 'Patients', group: 'Go to', icon: IconPatients, show: true, end: false, keywords: 'register uhid' },
      { to: '/appointments', label: 'Appointments', group: 'Go to', icon: IconCalendar, show: on(general?.appointmentsEnabled), end: false, keywords: 'booking' },
      // Its own item: follow-ups come from OPD, vaccinations from
      // Pediatrics, so it is there whenever any of those three is on.
      { to: '/reminders', label: 'Reminders', group: 'Go to', icon: IconBell,
        show: general?.opdEnabled !== false || on(general?.pediatricsEnabled) || on(general?.appointmentsEnabled),
        end: false, keywords: 'follow-up vaccination due whatsapp call' },
      { sep: true as const, show: true },
      { to: '/diagnostics', label: 'Diagnostics', group: 'Go to', icon: IconDiagnostics, show: on(general?.diagnosticsEnabled), end: false, keywords: 'test bill' },
      { to: '/pediatrics', label: 'Pediatrics', group: 'Go to', icon: IconPediatrics, show: on(general?.pediatricsEnabled), end: false, keywords: 'growth vaccination child' },
      // Every login; the server leaves the confidential details out for anyone but Doctor and Admin.
      { to: '/gynecology', label: 'Gynecology', group: 'Go to', icon: IconGynecology, show: on(general?.gynecologyEnabled), end: false, keywords: 'antenatal pregnancy anc obstetric' },
      { to: '/dentist', label: 'Dentist', group: 'Go to', icon: IconDentist, show: on(general?.dentistEnabled), end: false, keywords: 'dental sitting' },
      { to: '/lab', label: 'Pathology Lab', group: 'Go to', icon: IconLab, show: on(general?.pathologyLabEnabled), end: false, keywords: 'analyte report order' },
      { to: '/ip', label: 'In-patients', group: 'Go to', icon: IconBed, show: on(general?.inpatientEnabled), end: false, keywords: 'admission bed ward ipd discharge' },
      { sep: true as const, show: general?.pharmacyEnabled !== false },
      { to: '/pharmacy', label: 'Pharmacy', group: 'Go to', icon: IconPharmacy, show: general?.pharmacyEnabled !== false, end: false, keywords: 'counter sale bill' },
      { to: '/medicines', label: 'Medicines', group: 'Go to', icon: IconMedicines, show: general?.pharmacyEnabled !== false, end: false, keywords: 'product drug' },
      { to: '/inventory', label: 'Inventory', group: 'Go to', icon: IconInventory, show: general?.pharmacyEnabled !== false, end: false, keywords: 'stock batch expiry' },
      { sep: true as const, show: true },
      { to: '/reports', label: 'Reports', group: 'Go to', icon: IconReports, show: true, end: false, keywords: 'gst export excel' },
      // Next to Settings rather than inside it: masters are set up in one
      // sitting, then edited occasionally for years, which is a different
      // job from configuring the clinic once.
      { to: '/masters', label: 'Masters', group: 'Go to', icon: IconMasters, show: true, end: false, keywords: 'vaccine procedure package analyte anaesthesia replacement' },
      { to: '/settings', label: 'Settings', group: 'Go to', icon: IconSettings, show: true, end: false, keywords: 'features doctors clinic' },
    ];
  }, [general]);

  const destinations = useMemo<Destination[]>(
    () =>
      items
        .filter((i): i is Extract<typeof i, { to: string }> => 'to' in i && i.show)
        .map((i) => ({ label: i.label, to: i.to, group: i.group, keywords: i.keywords })),
    [items],
  );

  const paletteActions = useMemo<PaletteAction[]>(
    () => [
      { label: effectiveTheme === 'dark' ? 'Switch to light theme' : 'Switch to dark theme', group: 'Actions', run: toggleTheme, combo: 'mod+j' },
      { label: density === 'dense' ? 'Use comfortable rows' : 'Use dense rows', group: 'Actions', run: toggleDensity, combo: 'mod+shift+d' },
      { label: navOpen ? 'Collapse the menu to icons' : 'Show menu names', group: 'Actions', run: toggleNav, combo: 'mod+b' },
      { label: 'Change password', group: 'Actions', run: () => navigate('/change-password') },
      { label: 'Keyboard shortcuts', group: 'Actions', run: () => setSheetOpen(true), combo: '?' },
      { label: 'Sign out', group: 'Actions', run: onLogout },
    ],
    [effectiveTheme, density, navOpen, toggleTheme, toggleDensity, toggleNav, navigate, onLogout],
  );

  const openPalette = useCallback(() => setPaletteOpen(true), []);
  const showSheet = useCallback(() => setSheetOpen(true), []);
  const closeAll = useCallback(() => {
    setPaletteOpen(false);
    setSheetOpen(false);
  }, []);

  // The palette has to answer even from inside a field — that is the whole
  // point of it — so it is one of the two bindings marked whileTyping.
  useHotkey('mod+k', 'Search and jump', ANYWHERE, openPalette, { whileTyping: true });
  useHotkey('?', 'Keyboard shortcuts', ANYWHERE, showSheet);
  useHotkey('escape', 'Close this', ANYWHERE, closeAll, { whileTyping: true });
  useHotkey('mod+j', 'Light or dark theme', ANYWHERE, toggleTheme, { whileTyping: true });
  useHotkey('mod+shift+d', 'Dense or comfortable rows', ANYWHERE, toggleDensity, { whileTyping: true });
  useHotkey('mod+b', 'Menu with names or icons only', ANYWHERE, toggleNav, { whileTyping: true });

  const initial = (session?.clinicName ?? 'Sivayaan').trim().charAt(0).toUpperCase();

  return (
    <div className={navOpen ? 'shell nav-open' : 'shell'}>
      <aside className="shell-nav">
        {/* Which clinic this session belongs to. A person who works at two
            of them has two usernames and two sessions, and needs to be able
            to tell at a glance which one they are looking at. */}
        <div className="shell-brand-row" title={session?.clinicName ?? 'Sivayaan HMS'}>
          <div className="shell-brand">{initial}</div>
          {navOpen && <div className="shell-clinic-name">{session?.clinicName ?? 'Sivayaan HMS'}</div>}
        </div>

        <nav>
          {items.map((item, i) => {
            if (!item.show) return null;
            if ('sep' in item) return <div className="nav-sep" key={`sep-${i}`} />;
            const Icon = item.icon;
            return (
              <NavLink to={item.to} end={item.end} key={item.to} aria-label={item.label}>
                <Icon />
                <span className="nav-label">{item.label}</span>
              </NavLink>
            );
          })}
        </nav>

        <div className="shell-user">
          <span>{session?.username}</span>
          {/* Somewhere to change your password without needing to be locked
              out and phone support first. */}
          <NavLink to="/change-password" className="shell-user-link" aria-label="Change password">
            <IconKey />
            <span className="nav-label">Change password</span>
          </NavLink>
          <button type="button" onClick={onLogout} aria-label="Sign out">
            <IconSignOut />
            <span className="nav-label">Sign out</span>
          </button>
          <button type="button" className="nav-toggle" onClick={toggleNav}
                  aria-label={navOpen ? 'Collapse menu' : 'Expand menu'} aria-expanded={navOpen}
                  title={`${navOpen ? 'Collapse menu' : 'Expand menu'} (${describeCombo('mod+b')})`}>
            <IconSidebar open={navOpen} />
            {navOpen && <span className="nav-label">Collapse menu</span>}
          </button>
        </div>
      </aside>

      <div className="shell-content">
        <header className="topbar">
          <div className="topbar-clinic">
            {session?.clinicName ?? 'Sivayaan HMS'}
            <small>{session?.username}</small>
          </div>

          {/* Deliberately a button, not a text field: it opens the palette.
              An input here would invite typing that goes nowhere. */}
          <button type="button" className="omnibox" onClick={openPalette}>
            <span style={{ display: 'inline-flex', alignItems: 'center', gap: 8 }}>
              <IconSearch />
              Search patients, or jump to a screen
            </span>
            <span className="kbd">{describeCombo('mod+k')}</span>
          </button>

          <div className="topbar-right">
            <button type="button" className="icon-btn" onClick={toggleDensity}
                    title={density === 'dense' ? 'Comfortable rows' : 'Dense rows'} aria-label="Row density">
              <IconDensity />
            </button>
            <button type="button" className="icon-btn" onClick={toggleTheme}
                    title={effectiveTheme === 'dark' ? 'Light theme' : 'Dark theme'} aria-label="Theme">
              {effectiveTheme === 'dark' ? <IconSun /> : <IconMoon />}
            </button>
            <button type="button" className="icon-btn" onClick={showSheet}
                    title="Keyboard shortcuts" aria-label="Keyboard shortcuts">
              <IconHelp />
            </button>
          </div>
        </header>

        <main className="shell-content">
          <Outlet />
        </main>
      </div>

      {/* Mounted only while open, like the shortcut sheet below: the palette
          then starts clean every time without having to reset itself. */}
      {paletteOpen && (
        <CommandPalette
          onClose={() => setPaletteOpen(false)}
          destinations={destinations}
          actions={paletteActions}
        />
      )}

      {sheetOpen && <ShortcutSheet onClose={() => setSheetOpen(false)} />}
    </div>
  );
}
