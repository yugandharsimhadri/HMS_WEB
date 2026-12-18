import { useGeneralSettings, useSettings } from '../settings/SettingsContext';
import { FestiveGreeting, FestiveHeaderStrip, FestiveSpareScene } from '../festive/FestiveDecor';
import { festiveKind, greetingText, setFestiveHidden, useFestiveHidden, useFestiveRoot } from '../festive/festive';
import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { Link, Navigate, NavLink, Outlet, useLocation, useNavigate, useSearchParams } from 'react-router-dom';
import { useAuth } from '../auth/AuthContext';
import { frontDeskHome, isReception, opensScreen } from '../auth/frontDesk';
import { firstReportFor, groupOf, reportGroupsFor } from '../reports/catalogue';
import { CommandPalette, type Destination, type PaletteAction } from '../shell/CommandPalette';
import { withCarriedPatient } from '../shell/carriedPatient';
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
/** Whether the report list under Reports is open. Per person and per machine,
 *  like the two above: the pharmacist and the dentist want different menus out
 *  of the same clinic. */
const REPORTS_KEY = 'sivayaanhms:nav-reports';
/** Which groups under Reports are open, as `{ money: true, … }`. Null until
 *  this person has opened or shut one; see `defaultOpenGroups`. */
const GROUPS_KEY = 'sivayaanhms:nav-report-groups';

type Theme = 'light' | 'dark';
type OpenGroups = Record<string, boolean>;

/** What a person sees before they have chosen anything.
 *
 *  A small clinic - four groups or fewer, which is most of them - gets the
 *  whole list open: collapsing nine reports is an extra click for nothing. A
 *  clinic running everything gets just the group holding the report on screen,
 *  because twenty-nine reports under Masters and Settings buries them.
 *
 *  Derived while rendering rather than seeded into state, so it can follow the
 *  report being read until the moment this person expresses a preference - and
 *  so it costs no effect. */
function defaultOpenGroups(keys: string[], currentGroup: string | undefined): OpenGroups {
  const open: OpenGroups = {};
  const all = keys.length <= 4;
  for (const key of keys) open[key] = all || key === (currentGroup ?? keys[0]);
  return open;
}

function readOpenGroups(): OpenGroups | null {
  const saved = localStorage.getItem(GROUPS_KEY);
  if (!saved) return null;
  try {
    const parsed: unknown = JSON.parse(saved);
    return parsed && typeof parsed === 'object' ? (parsed as OpenGroups) : null;
  } catch {
    // Someone's localStorage, not ours to trust: fall back to the default
    // rather than taking the menu down with a parse error.
    return null;
  }
}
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
  const role = session?.role;
  const navigate = useNavigate();
  // From the shared provider, which also owns re-reading it when Features
  // is saved — the rail, the palette and the shortcut sheet all read this
  // one value, so they cannot disagree about which modules exist.
  const general = useGeneralSettings();
  const location = useLocation();
  const [searchParams] = useSearchParams();

  // The same catalogue the Reports screen opens from, filtered to the modules
  // this clinic has bought.
  const reportGroups = useMemo(() => reportGroupsFor(general), [general]);

  // Which report the menu should mark as the one being read. `ReportsPage`
  // falls back to the first report it can open when `?tab=` is missing, so the
  // menu does too - otherwise arriving on /reports leaves nothing marked.
  const currentReport = location.pathname === '/reports'
    ? (searchParams.get('tab') ?? firstReportFor(general).id)
    : null;
  const currentGroup = currentReport ? groupOf(currentReport)?.key : undefined;

  // The menu is taller than the window once the list is open, so the report
  // being read can be below the fold with nothing to say where it is. Brought
  // into view when it changes - `nearest`, so a report already on screen does
  // not make the menu jump.
  const activeReportRef = useRef<HTMLAnchorElement>(null);

  // The festive theme support scheduled, unless this clinic or this person switched it off.
  const { festive } = useSettings();
  const festiveHidden = useFestiveHidden();
  const festivity = festiveKind(festive, festiveHidden);
  useFestiveRoot(festivity);
  const screenRef = useRef<HTMLElement>(null);

  const [chosenGroups, setChosenGroups] = useState<OpenGroups | null>(readOpenGroups);
  const openGroups = useMemo(
    () => chosenGroups ?? defaultOpenGroups(reportGroups.map((g) => g.key), currentGroup),
    [chosenGroups, reportGroups, currentGroup],
  );

  const reportTotal = reportGroups.reduce((n, g) => n + g.reports.length, 0);
  const reportsShown = reportGroups.reduce(
    (n, g) => (openGroups[g.key] ? n + g.reports.length : n), 0,
  );
  const everyGroupOpen = reportGroups.every((g) => openGroups[g.key]);

  const setGroups = useCallback((next: OpenGroups) => {
    localStorage.setItem(GROUPS_KEY, JSON.stringify(next));
    setChosenGroups(next);
  }, []);

  const toggleGroup = useCallback((key: string) => {
    setGroups({ ...openGroups, [key]: !openGroups[key] });
  }, [openGroups, setGroups]);

  const toggleEveryGroup = useCallback(() => {
    const next: OpenGroups = {};
    for (const group of reportGroups) next[group.key] = !everyGroupOpen;
    setGroups(next);
  }, [reportGroups, everyGroupOpen, setGroups]);

  const [paletteOpen, setPaletteOpen] = useState(false);
  const [sheetOpen, setSheetOpen] = useState(false);

  // Dense is the default because this is a counter tool. Anyone who wants
  // room can take it, and the choice sticks.
  const [density, setDensity] = useState<Density>(
    () => (localStorage.getItem(DENSITY_KEY) as Density | null) ?? 'dense',
  );
  const [navOpen, setNavOpen] = useState(initialNavOpen);
  // Shut to begin with: a menu that opens on a list of two dozen reports the
  // first time someone signs in buries Masters and Settings before they have
  // found them.
  const [reportsOpen, setReportsOpen] = useState(
    () => localStorage.getItem(REPORTS_KEY) === 'open',
  );
  const [theme, setTheme] = useState<Theme | null>(
    () => localStorage.getItem(THEME_KEY) as Theme | null,
  );

  // The clinic's stored theme is the starting point; a local toggle overrides
  // it. `GeneralSettings.Theme` was carried across in the port and then read
  // by nothing at all, which is why the setting appeared to do nothing.
  const effectiveTheme: Theme = theme ?? (general?.theme === 'Dark' ? 'dark' : 'light');

  useEffect(() => {
    activeReportRef.current?.scrollIntoView({ block: 'nearest' });
  }, [currentReport, reportsOpen, openGroups]);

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

  const toggleReports = useCallback(() => {
    setReportsOpen((open) => {
      localStorage.setItem(REPORTS_KEY, open ? 'closed' : 'open');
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
    ].map((item) => (
      // A Reception login sees the front desk only, with no separators between three items.
      'sep' in item ? { ...item, show: item.show && !isReception(role) } : { ...item, show: item.show && opensScreen(role, item.to) }
    ));
  }, [general, role]);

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
      ...(festive?.kind
        ? [{ label: festiveHidden ? 'Show the festive decorations' : 'Hide the festive decorations', group: 'Actions',
             run: () => setFestiveHidden(!festiveHidden) }]
        : []),
      { label: 'Keyboard shortcuts', group: 'Actions', run: () => setSheetOpen(true), combo: '?' },
      { label: 'Sign out', group: 'Actions', run: onLogout },
    ],
    [effectiveTheme, density, navOpen, toggleTheme, toggleDensity, toggleNav, navigate, onLogout, festive?.kind, festiveHidden],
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

            // Reports is the one entry with something under it. The link still
            // opens the screen; the + beside it opens the list. In the icon
            // rail there is no room for a list, so it stays a plain icon and
            // the list belongs to the screen.
            if (item.to === '/reports' && navOpen) {
              return (
                <div className="nav-branch" key={item.to}>
                  <div className="nav-row">
                    <NavLink to={withCarriedPatient(item.to, searchParams)} end={item.end} aria-label={item.label}>
                      <Icon />
                      <span className="nav-label">{item.label}</span>
                    </NavLink>
                    <span className="nav-count">{reportTotal}</span>
                    <button
                      type="button"
                      className="nav-twisty"
                      onClick={toggleReports}
                      aria-expanded={reportsOpen}
                      aria-label={reportsOpen ? 'Hide the report list' : 'Show the report list'}
                      title={reportsOpen ? 'Hide the report list' : 'Show the report list'}
                    >
                      {reportsOpen ? '−' : '+'}
                    </button>
                  </div>

                  {reportsOpen && (
                    <div className="nav-tally">
                      <span>{reportsShown} of {reportTotal} shown</span>
                      <button type="button" className="nav-tally-action" onClick={toggleEveryGroup}>
                        {everyGroupOpen ? 'Collapse all' : 'Expand all'}
                      </button>
                    </div>
                  )}

                  {reportsOpen && reportGroups.map((group) => {
                    const groupOpen = openGroups[group.key] === true;
                    // A shut group holding the report being read keeps a mark,
                    // so collapsing never loses your place.
                    const holdsCurrent = !groupOpen && group.key === currentGroup;
                    return (
                      <div key={group.key}>
                        <button
                          type="button"
                          className="nav-group"
                          aria-expanded={groupOpen}
                          onClick={() => toggleGroup(group.key)}
                        >
                          <span className="nav-twisty nav-twisty-sm" aria-hidden="true">
                            {groupOpen ? '−' : '+'}
                          </span>
                          <span className="nav-group-name">{group.label}</span>
                          {holdsCurrent && (
                            <span className="nav-here" title="The report you are reading is in here" />
                          )}
                          <span className="nav-count">{group.reports.length}</span>
                        </button>

                        {groupOpen && group.reports.map((report) => (
                          <Link
                            to={`/reports?tab=${report.id}`}
                            key={report.id}
                            ref={currentReport === report.id ? activeReportRef : undefined}
                            className={currentReport === report.id ? 'nav-report active' : 'nav-report'}
                            aria-current={currentReport === report.id ? 'page' : undefined}
                          >
                            <span className="nav-label">{report.label}</span>
                          </Link>
                        ))}
                      </div>
                    );
                  })}
                </div>
              );
            }

            return (
              <NavLink to={withCarriedPatient(item.to, searchParams)} end={item.end} key={item.to} aria-label={item.label}>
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

      <div className={festivity ? 'shell-content festive-frame' : 'shell-content'}>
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

          <FestiveGreeting kind={festivity} text={greetingText(festive?.greeting, session?.clinicName)}
                           local={festive?.greetingLocal} />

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

          <FestiveHeaderStrip kind={festivity} />
        </header>

        {/* Before the screen in the document, so its own dropdowns and menus draw above it. */}
        <FestiveSpareScene kind={festivity} content={screenRef} />

        <main className="shell-content" ref={screenRef}>
          {opensScreen(role, location.pathname) ? <Outlet /> : <Navigate to={frontDeskHome(general)} replace />}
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
