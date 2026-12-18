# SivayaanHMS (HMS_WEB) — working notes for every developer and every Claude session

Multi-tenant hospital management SaaS: OPD, Pharmacy, Appointments, Diagnostics, Pathology Lab,
Pediatrics, Gynecology, Dentist, In-patients, Reports, Masters, Settings. Ported from the frozen
desktop app `..\HMS_WPF` (the behaviour spec — read its viewmodel, never guess).

Read next, only as needed:
- `docs/HANDOFF.md` — architecture, conventions, how modules were ported.
- `docs/CHANGELOG.md` — what changed, commit by commit, with the rules each change introduced.
- `docs/PARITY_<MODULE>.md` — per-module behaviour checklists.
- `docs/DATABASE_RELEASES.md` — how a release migrates the clinic's real database.
- `docs/PERFORMANCE.md` — many clinics on one server: rules, load test, tuning.
- `docs/SHARED_MASTERS.md` — lists kept once for every clinic, and how to add one.
- `docs/architecture/ENTERPRISE_ADMIN.md` — the platform's own module: phase 1 (watch) built, phases 2–3 a to-do list.
- `docs/architecture/MODULAR_API_PLAN.md` — fewer API calls, shared patient search and lab results, modules: phases 0–4 built, 5–6 (separate APIs) only if needed.
- `dev/README.md` — the scripts below in detail.

---

## Scripts — use these, don't hand-roll the commands

| Do | Run (PowerShell, from the repo root) |
|---|---|
| Run the API (http://localhost:5130, db `sivayaanhms_localdev`) | `.\dev\Start-DevApi.ps1` |
| Run the frontend (http://localhost:5173) | `cd frontend; npm run dev` |
| Everything, suite by suite, with a report (Static, Dev, QA, Integration, UAT; `-Load` adds the load test) | `.\dev\Run-AllTests.ps1` |
| Backend tests (Release; can run while the dev API is up) | `.\dev\Run-Tests.ps1`, `-Suite Dev\|QA\|Integration\|Negative` or `-Filter "FullyQualifiedName~Dental"` |
| Browser tests: real browser, API and throwaway database (~3 min); `-Suite UAT\|Integration`; `-Calls` counts each screen's API calls | `.\dev\Run-BrowserTests.ps1` |
| Frontend gate (tsc + oxlint at 0 warnings) | `.\dev\Check-Frontend.ps1` |
| Commit + push, with secret scan | `.\dev\Commit-Push.ps1 -Paths backend,frontend/src,docs -MessageFile msg.txt` |
| Release packages (API zip, frontend zip, migration SQL) | `.\dev\Build-Package.ps1` (or `-FrontendOnly`) |
| Rebuild `docs/USER_GUIDE.pdf` after editing the guide | `.\dev\Build-UserGuide.ps1` |
| Load test: 50 clinics, many users at once (fails on errors / p95 > 800 ms) | `.\dev\Run-LoadTest.ps1` (or `-Quick`, ~2 min) |
| Add a migration | `cd backend; dotnet ef migrations add <Name> --project src/SivayaanHMS.Data` |

- The local PostgreSQL login comes from `backend/src/SivayaanHMS.Api/appsettings.Local.json`
  (Database section) or `dev/dev.local.ps1` — both git-ignored. See `dev/dev.local.example.ps1`.
- **Stop the dev API before a Debug build** of the backend (it locks the DLLs). `dotnet ef
  migrations add` builds Debug, so stop the API first, then restart it — it migrates
  `sivayaanhms_localdev` on startup.
- `dotnet ef` uses `--project src/SivayaanHMS.Data` only (it has a design-time factory; the API
  project has no EF Design package).

## Definition of done for any change

1. `.\dev\Run-Tests.ps1` all pass (≈700 tests, ~8 min) — add tests for new rules, refusals included.
   Every test class carries its suite, `[Trait("Category", TestCategory.Dev|QA|Integration)]`
   (docs/architecture/TESTING.md says which); `TestCategoryTests` fails one without.
   A change to queries, indexes, search, reports or the dashboard also passes
   `.\dev\Run-LoadTest.ps1 -Quick` (the full run before a release) — `docs/PERFORMANCE.md`.
2. `.\dev\Check-Frontend.ps1` passes (tsc clean, oxlint **0** warnings).
3. Checked in the browser against the dev API + `npm run dev`; `.\dev\Run-BrowserTests.ps1` passes when
   a screen, its calls or its labels changed.
4. **Docs updated in the same commit** — see "Keep the docs current".
5. Commit only your own files via `dev\Commit-Push.ps1`; end Claude-made commits with the
   `Co-Authored-By:` trailer.
6. If the change adds a migration, the next package's `VERSION.txt` says DATABASE CHANGE
   (Build-Package does this) and the clinic migrates **before** starting the new API.

## Keep the docs current (every change, not "later")

- `docs/CHANGELOG.md` — add an entry at the top: commit subject, what users see, new rules /
  money rules, new endpoints, new migrations, files that matter.
- `CLAUDE.md` (this file) — when a convention, script, gotcha or module rule changes.
- The module's `docs/PARITY_*.md` — when behaviour diverges from or extends the desktop.
- `docs/USER_GUIDE.md` — when what a clinic user does changes; then `.\dev\Build-UserGuide.ps1`
  and commit the PDF with it. Describe only what is on screen now (check labels in the code or
  the running app); drop pictures that show an old layout rather than leave them wrong.

---

## Never

- **Never commit secrets**: `appsettings.Local.json`, `appsettings.Production.json`,
  `deploy/docker/.env`, `dev/dev.local.ps1`, `*.jwtkey` are git-ignored — keep it that way.
  `Commit-Push.ps1` refuses them and anything matching your local `$SecretPatterns`.
  Don't paste passwords, JWT keys or tokens into chat, docs, tests or commit messages.
- **Never point local dev or tests at a clinic's real database** (e.g. `sivayaanhms`). Local is
  `sivayaanhms_localdev`; tests make their own throwaway databases.
- **Never migrate production from the app.** Migrating is a release step (DATABASE_RELEASES.md),
  done by the clinic's admin with a backup first. SQL scripts must be BOM-free.
- Never bind an EF entity from a request body — DTO of the editable fields only.
- Never filter by TenantId yourself — the global query filter does it (TenancyIsolationTests).
- Never write a shared master row (`ISharedMaster`, TenantId = no clinic) from clinic code —
  only `SharedMasterService` / `PlatformTenantContext` may (docs/SHARED_MASTERS.md).
- Never `.toISOString()` a booking/date sent to the API — dates are naive clinic-local.
- Never hard-code a colour in CSS/TSX — use the `--c-*` tokens in `frontend/src/index.css`
  (`--c-ok/-weak`, `--c-warn/-weak`, `--c-crit/-weak`, `--c-info/-weak`, `--c-accent*`,
  `--c-text`, `--c-line`, `--c-surface`, `--c-canvas`). Dark mode depends on it.

---

## Backend conventions

- Layout: `SivayaanHMS.Core` (entities `Entities.cs`, enums `Enums.cs`) · `SivayaanHMS.Data`
  (one `*Service` per module, `AppDbContext`, migrations) · `SivayaanHMS.Printing` (QuestPDF
  documents, `ReportTable.cs` for every report) · `SivayaanHMS.Api` (controllers, `Program.cs`
  registers services) · `tests/SivayaanHMS.Tests` (xUnit, real PostgreSQL).
- `BaseEntity`: Id, TenantId, concurrency token, `IsDeleted` (soft delete; global filter hides it).
- Services take `IDbContextFactory<AppDbContext>` and `IClock` (use `clock.Now`, never
  `DateTime.Now`). Rule violations throw `InvalidOperationException("plain sentence")`;
  `RuleErrorFilter` turns that into `400` with the message, which the screen shows as-is. Don't
  catch it in a controller, unless the answer is something other than a 400.
- Money-changing operations run in a transaction.
- Enums are the API contract — check `Enums.cs` before writing TypeScript unions.
- Print = server-side PDF returned inline; the frontend fetches it as a blob (`openPdf`).
- Reports: add a `ReportKind` + title/file stem/range flag in `ReportTable.cs`, a builder in
  `ReportsController`, the kind in `frontend/src/api/types.ts`, a tab in `ReportsPage.tsx`.
  A report's range is at most a year (`[ReportRangeLimit]`, 366 days).

### Modules — one owner for each table

`ModuleBoundaryTests` says which module owns each table and which file belongs to which module. A
new table or a new file that reads the database must be added there. To use another module's data,
call its service or its piece in `Data/Modules` (`PatientDirectory`, `DoctorDirectory`, `Stock`,
`LabOrdering`, `PackageCover`, `AppointmentBook`) — they take the caller's context, so it stays one
transaction. The list of exceptions may only get shorter.

### One call per screen

- A screen asks **at most 2 things to open, 1 when a patient is chosen** (`ScreenCallsWorkflow`, run
  by `Run-BrowserTests.ps1 -Calls`). Add what a screen needs to its grouped endpoint
  (`/api/app/start`, `.../workspace`, `.../lists`, `/day`, `/counter`, `/consultation`, `/record`).
- Grouped endpoints call the existing services, never copy their rules, and read through
  `ScreenParts`: at most 3 at a time, and a part that fails is `null` and named in `notLoaded`. Each part
  keeps the role and module check of its own endpoint; `ScreenEndpointTests` compares the two.

### Lab values leave the laboratory only once verified

`LabRelease` (Verified or Completed) decides it on the server, for every screen. Show a patient's
results with `LabResultsService` / `clinical/LabResults.tsx`; a new way of reading `LabResults` outside
the lab must ask `LabRelease` too. Outside the lab they are for Doctor and Admin.

### Many clinics on one server — performance rules (`docs/PERFORMANCE.md`)

- **Every index on a clinic table starts with `TenantId`** (dates, names, statuses):
  `e.HasIndex(x => new { x.TenantId, x.BillDate })`. `ScaleTests` fails otherwise (only a
  link-led — `PatientId`... — or unique index may start differently).
- `LIKE '%term%'` search needs a `pg_trgm` GIN index led by the clinic
  (`("TenantId", lower(col) gin_trgm_ops)`, raw SQL in a migration like `ScaleIndexes`);
  patients and medicines have them. Phone search uses `PhoneDigitsReversed` (an index prefix).
- Never load a table into the API to filter it in C#; never `Include` lines you don't read
  (`GetSalesAsync(..., withItems: false)` for totals).
- Parallel queries hold one pooled connection each — cap them (dashboard: 3 at a time).
- Settings are cached 30 s per clinic (`SettingsCache`), dropped on any save through
  `AppDbContext`; never write `Settings` with raw SQL.
- The waiting board is cached 2 s per clinic (`WaitingBoardCache`), dropped by `AppDbContext`
  when a `Visit`, a `Doctor` or `Settings` is saved — an anonymous screen polls it. Each new board
  drops every stale one, so it never holds more than the last 2 s; a cache keyed by date needs that.
- The API's pool is capped (`Database:MaxPoolSize`, 50) even with a full connection string.
- Raw SQL on a context's connection opens it with `db.Database.OpenConnectionAsync()` and closes it
  with `CloseConnectionAsync()` in a `finally` (see `NumberService`), never `GetDbConnection().OpenAsync()`:
  EF does not close what it did not open, so the context holds a pooled connection until disposed.

### Cancellations — reason + audit log (mandatory for anything new)

Every cancellation requires a reason and writes an `AuditEntry` (table `AuditLog`):
```csharp
var why = AuditLog.RequireReason(reason, "the case is being cancelled"); // throws "Say why ..."
AuditLog.Cancelled(db, clock.Now, by, "Dentist", "Case cancelled", id, reference,
                   patientId, patientName, amountTakenOff, why);
```
`by` = `User.Identity?.Name`, passed from the controller. Covered today: appointments, OPD tokens,
IP admissions, IP bills, dental cases, dental procedures taken off, dental lab tests, dental lab
work, skipped vaccine reminders, **lab tests the lab could not report**. Viewed in Reports → Cancellations (`AuditService.GetAsync`).
It applies to anything irreversible, not only money: a skipped dose logs amount `0`. Log the
amount that actually
came off — when child items are cancelled first (e.g. a case's lab tests), log them separately and
log the parent after, so nothing is counted twice. Screens use `shell/ReasonDialog.tsx`.

### The Reception role — closed unless marked `[FrontDesk]`

A `Reception` login is the front desk only: OPD queue, Appointments, Patients. `FrontDeskFilter`
(every controller) answers it 403 on any endpoint without `[FrontDesk]` (class or action), so a
new endpoint is closed to it by default. Mark one only when a front-desk screen needs it, and add
it to the list in `FrontDeskTests`. The menu side is `frontend/src/auth/frontDesk.ts`; a grouped
endpoint leaves out the parts Reception may not see (`wanted: !User.IsReception()`).

### The waiting-room board — the one anonymous clinic-data route

`GET /api/display/board/public?key=...` (`DisplayController`) is the **only** `[AllowAnonymous]`
route in the application that returns a clinic's data. Anything added to it, or to the signed-in
`/api/display/board` beside it, lives under these rules:

- **The payload is token code, patient name, doctor name and counts.** No phone, date of birth,
  age, address, patient or visit id, fee or username — absent from the DTO, not hidden by CSS.
  `WaitingDisplayTests.The_board_sends_nothing_but_tokens_names_and_counts` asserts it on the
  serialized JSON, so adding a field to `DisplayToken`/`DisplayDoctor` fails the suite until the
  test is changed deliberately.
  Beside them the board carries the festive theme of the day (`festive`: kind and greeting only).
- **No date parameter on the public route**, ever: an address that can be walked backwards through
  the week is a list of who attended this clinic.
- The key is resolved with `IgnoreQueryFilters()` once, then all real work goes through
  `TenantScopedDbContextFactory` — the global query filter still keeps clinics apart
  (`A_key_never_opens_another_clinics_board`).
- `display.enabled` off means every key 404s. The signed-in route is unaffected.
- The TV screen must never show a login form: it calls through `api.getQuiet`, which skips
  `client.ts`'s 401 redirect, and shows a calm card instead.

### Diagnostics → Pathology lab (money rule)

With both modules on, a Diagnostics bill keeps one `LabOrder` in step (`DiagnosticBillId`);
the rules are all in `Data/DiagnosticsLabLink.cs`. Paid on the bill: the order is **excluded**
from Collections takings and dashboard activity, the lab cannot re-bill it, the receipt says "PAID
ON DIAGNOSTICS BILL". A test the lab has started cannot come off the bill until the lab marks it
not reported. Which tests go: `DiagnosticTest.LabReportId`, else the same-named lab report.
Anything new that sums lab orders must skip both `DentalCaseId` and `DiagnosticBillId` orders.

### A lab report must have analytes

A report with none has no boxes on the results screen, so its test can be billed but never
resulted or verified. `SaveReportAsync` refuses an active one. A test name added to
`DiagnosticTestSeeder` needs its analytes in `PathologyLabSeeder` (a report, or `OtherNames`);
`LabReportWithoutAnalytesTests` checks every one. Never leave an ordered test off a screen because
it has nothing to show - say why instead.

### Lab report formats print on the clinic's own letterhead

With the header off nothing of ours may print where the stationery does - no heading, title, rule
or footer. Any new format uses `LabReportPrinter.FirstBoxDrop` (top) and `StationeryFooter`
(bottom margin, every page). In QuestPDF a `MinHeight` on an empty row cell keeps no space: put it
on the row itself. A format also exposes `Compose` (the unrendered `IDocument`) and reads the tests
through `data.Reports`, never `Order.Reports`: a print of some tests sets `LabReportData.Only`, and
"each test on a new page" merges one composed document per test (`LabReportPrinter`).

### Dental ↔ Pathology lab (money rule)

A lab order made from the Dentist screen has `LabOrder.DentalCaseId`; its charge is a
`DentalCaseReplacement` line on the case (`DentalChargeLineId`), paid on the dental bill. So these
orders are **excluded** from Collections takings and dashboard activity (counted once, on the
case), the lab counter cannot edit them, and the receipt says "CHARGED TO DENTAL CASE". Results are
shown to the dentist only once Verified/Completed. Tests can be cancelled only while `Ordered`
(before sampling); cancelling a case cancels its unsampled tests; started tests stay charged.

---

## Frontend conventions

- React 19 + TypeScript + Vite. `src/pages/*Page.tsx` per screen; module folders (`dental/`,
  `opd/`, `pharmacy/`, `inpatient/`, `masters/`, ...); shared pieces in `src/shell/`; API types in
  `src/api/types.ts`; calls via `api.get/post` from `src/api/client.ts` (throws `ApiError` with
  the server's message).
- Load screen data with `useLoad(loader)` (`shell/useLoad.ts`) — a `useEffect` that sets state
  fails lint (`react/set-state-in-effect`). Memoise loaders with `useCallback`.
- `api.remembered(path)` for lists that hardly change (doctors, tests, packages, procedures, settings);
  `api.get` for everything else. Never remember stock, queue, bills, beds, results or a patient. A
  save drops what is remembered unless its path is a day's transaction in `api/store.ts`. Copy a
  remembered answer before changing it. `api.ask` is a POST that only reads.
- Patient boxes: `usePatientSearch`, or `findPatients` where the box is its own (counter, Book visit,
  Ctrl K). Pass `onSingleMatch` for "one exact match is chosen". `useCarriedPatient` keeps the patient
  when moving between departments — the id in the address, never a name or phone.
- Master editors: `shell/MasterEditorDialog` + `useMasterEditor`; write only the fields.
- Modals: `overlay` / `overlay-card` / `overlay-head` / `overlay-body` / `overlay-actions` markup
  with `useModalBehaviour(onClose)` (Esc, focus). Confirmations of cancels use `ReasonDialog`.
- **Never `window.confirm` / `alert` / `prompt`.** They ignore the theme, cannot carry a reason,
  and are suppressed by automated browsers — a guarded action then silently does nothing, which
  is how one shipped untested. Use `shell/ConfirmDialog.tsx` for a yes/no on something
  irreversible, `ReasonDialog` when a reason is due, or the modal markup above for anything
  larger. `ConfirmDialog` opens focused on its safe button, takes the explanation as children,
  and shows whatever `onConfirm` throws on itself rather than behind it. Call sites still
  carrying a `window.confirm` are an old debt, not a precedent.
- Forms: `settings-row` with a caption `<label>` then the control; `hint` for help text.
- Only-export-components rule: a `.tsx` exports components only; helpers go in a `.ts`.
- Settings flags: `useGeneralSettings()` (e.g. `pathologyLabEnabled` gates the dental Lab tests tab).
- Prescription row: kinds (`RxForm`), their Morning/Noon/Night options, defaults by age, quantity
  and the saved Dose/Frequency notation all live in `clinical/rxForms.ts` — change them there, not
  in `ConsultationPage`. A `Vaccine` line prints without frequency/days/qty (`GivenOnce`).
- Search boxes search as you type (debounced, latest answer wins); Enter still searches at once.

## Enterprise Admin watch (`Data/Enterprise/`, console **Health** tab)

How every clinic is doing, for platform support (`docs/architecture/ENTERPRISE_ADMIN.md`).
**Nothing on a clinic's request path but a counter in memory**: `EnterpriseWatchMiddleware` and
the login count into `EnterpriseWatch`; `EnterpriseWatchWorker` saves every minute and
`EnterpriseRollup` recounts records from `CreatedAt` / `CreatedByUserId` every 15 minutes. Never
keep a refusal's message (it can name a patient) or a typed name that matched no account. Its four
tables belong to the **Enterprise** module, are not `BaseEntity` and are read only by
`EnterpriseHealthService` (counts and times, never a row). Raw SQL times go through
`EnterpriseWatch.Timestamp(...)` - an untyped `DateTime` parameter is sent "with time zone" and
Npgsql refuses it. A new table that should count as activity goes in `EnterpriseRollup.Kinds`
with a `(TenantId, CreatedAt)` index.

## Festive themes (`frontend/src/festive/`, console **Themes** tab)

Support schedules Christmas / Sankranthi (`FestiveThemes`, module Enterprise, `FestiveThemeService`);
a clinic opts out in Settings (`ui.festive`), a person with Ctrl K. The rule they were built to:
**never over anything a screen does, never taking any of its room.**
- Only the accent tokens and the header bar change colour (`:root[data-festive]`, set by
  `useFestiveRoot`); never `--c-ok/-warn/-crit/-info`, never a size, never a print.
- The strip lives inside the header's own bottom 7px; the greeting is the first thing to shrink and
  goes below 1180px. The picture is drawn only in measured empty space under a screen
  (`FestiveSpareScene` / `useSpareSpace`), absolutely placed, `pointer-events: none`. A new place
  to decorate measures its space the same way; never reserve room for it.
- Every colour of the drawings is a `--c-fest-*` token with a dark value (index.css section 7).
- Anonymous routes (sign-in options, the public board) carry only `{ kind, greeting,
  greetingLocal }`. One theme a day: two that are on may not overlap.

## The phone version (`frontend/src/mobile/`)

A phone (narrow **and** touch) gets `MobileShell` in place of `AppShell` (`App.tsx`,
`mobile/phone.ts`). **Never change a desktop screen for the phone**: phone screens live in
`mobile/`, every rule in `mobile.css` starts with `.m-shell`, and the phone code stays a lazy
chunk the desktop never loads. Reuse the desktop's windows and hooks (`BookVisitDialog`,
`CollectFeeDialog`, `PatientEditorDialog`, `ReasonDialog`, `useConcession`) rather than copying
their rules; `mobile.css` only reframes them. A screen not on the phone shows "Built for a
computer". Force it on a computer with `localStorage["sivayaanhms:view"] = "phone"`.
`PhoneWorkflow` (browser tests) checks both sides.

## Editing gotchas

- Many files are CRLF; `index.css` and `Program.cs` are LF. Keep each file's line endings.
- Scripted edits: when replacing text that contains `\n` inside a C#/TS string, a JS template
  literal eats the backslash — use a plain editor/Edit for those lines.
- After `dotnet ef migrations add`, build before `dotnet run --no-build`, or the API dies with
  `PendingModelChangesWarning`.
- PowerShell 5.1 `Set-Content -Encoding utf8` writes a BOM: a C# file edited that way gains one.
  Edit with the Edit tool (or strip it). `docs/` already has files — read before writing one.
- Test databases are built from the model (`EnsureCreated`), so SQL written by hand in a
  migration (trigram indexes, data) is not in them; a test of it applies the real migrations
  (`IMigrator.MigrateAsync()`, see `ScaleTests`).
