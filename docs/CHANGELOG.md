# Changelog

Newest first. One entry per commit (or per release-worthy change): what users see, the rules it
introduced, endpoints, migrations, and the files to start from. **Add an entry with every change**
(see CLAUDE.md "Keep the docs current"). Older history: `git log` — commit messages are detailed.

Migrations are listed because every one of them must be applied to the clinic's database **before**
the new API starts (`dev\Build-Package.ps1` writes `apply-pending-migrations.sql` and flags it in
VERSION.txt; `docs/DATABASE_RELEASES.md`).

---

## Unreleased

### OPD queue: Waiting-room screen is a button

**Waiting-room screen ↗** on the OPD queue was drawn as a plain underlined link beside the date,
session and Book visit; it is now an ordinary button of the same height. Still a link underneath
(`a.link-button`, a new class in index.css that wears the button's look), so it still opens the board
in its own tab, ready to drag onto the television.

### Festive themes: Christmas and Sankranthi, scheduled from the support console

Platform support can now decorate every clinic's screens for a festival, or only chosen clinics:
**Christmas** (red and white, coloured lights, trees, presents, a snowman, Santa waving, a
reindeer) and **Sankranthi** (marigold, a mango-leaf thoranam, sugarcane, a kolam, the pongal pot
boiling over, a bullock cart and a decorated bull). The rule they were built to: nothing a screen
does is covered, and no screen loses any room.

- **What a clinic sees, while a theme is on:**
  - The header bar in the theme's colour (same 48px, same controls), with a line of lights
    inside its bottom 7px, below the controls.
  - The greeting beside the search box (`Merry Christmas from {clinic}`, an optional line in the
    local language). It shrinks first and is hidden below 1180px wide, before the search box or a
    button would give up any room.
  - The accent (buttons, the selected menu item) in the theme's colour. The ok / warning /
    critical / info colours never change, and nothing printed changes.
  - A picture in **empty space under a screen**, out of the flow and taking no clicks. It is drawn
    only when the space is there, measured as the screen changes, and goes the moment a list grows
    into it (`useSpareSpace`). It never sits over a card's empty lower part.
  - The waiting-room television: the lights inside the top of its header and the greeting in its
    footer; token sizes untouched. The sign-in page: the greeting in the card, the picture below
    it (only a theme for every clinic: nobody has said which clinic they are from yet).
  - Dark mode has its own sky, ground and accent. Animations (twinkling lights, Santa's wave,
    steam) stop for anyone whose device asks for less motion.
- **Switching it off.** A clinic: Settings → Features → **Festive decorations** (on by default,
  `ui.festive`). One person on one computer: Ctrl K → **Hide the festive decorations**
  (`localStorage["sivayaanhms:festive-hidden"]`). The phone version is not decorated.
- **Console → Themes** (support): per theme, On, the first and last day (at most 31 days),
  the greeting (at most 80 characters, `{clinic}` for the name), the local greeting, every
  clinic or a chosen list, **Next year**, and a live preview. After a save it says when clinics will
  see it ("It starts on 20 Dec 2026, in 2 days; until then clinics see nothing"), so a theme saved
  ahead of its first day is not mistaken for one that does not work. Refusals, as sentences: blank
  greeting, last day before first, over 31 days, no clinic chosen, a clinic no longer registered,
  and **two themes that are on may not overlap** ("Christmas is on from 20 Dec to 1 Jan 2027,
  which overlaps. ..."). Both ship **off**; the dates seeded are 20 Dec - 1 Jan and 13 - 17 Jan, and
  the Sankranthi theme greets "Happy Makara Sankranthi from {clinic}" with the Telugu line
  "మకర సంక్రాంతి శుభాకాంక్షలు" (support can change either).
- **Endpoints:** `GET /api/app/festive` (`[FrontDesk]`, also a part of `/api/app/start`, so the
  start-up stays one call); `GET /api/platform/themes`, `PUT /api/platform/themes/{kind}`
  (platform support). `GET /api/auth/options` and the waiting board (`DisplayBoard.festive`)
  carry `{ kind, greeting, greetingLocal }` and nothing else about the clinic.
- **Migration `FestiveThemes` (DATABASE CHANGE):** table `FestiveThemes` (no clinic column, one
  row per kind, `ClinicIds uuid[]`), two rows inserted, both off. Module **Enterprise**.
- **Reading it costs nothing per request:** the two rows are cached 30 s per server
  (`FestiveCalendar`), dropped when support saves.
- Files: `Data/Enterprise/FestiveThemeService.cs` (rules, `FestiveCalendar`), `AppController`,
  `EnterpriseController`, `AuthController`, `WaitingDisplayService`; `frontend/src/festive/`
  (`FestiveArt.tsx` drawings, `FestiveDecor.tsx` placement, `festive.ts` helpers and
  `useSpareSpace`), `pages/PlatformThemesPanel.tsx`, section 7 of `index.css` (`--c-fest-*`).
  Tests: `FestiveThemeTests` (QA); `FrontDeskTests` and `ApiNegativeTests` list the new route.

### Tests by suite, an API sweep, and three server errors turned into sentences

The whole system was tested and the tests sorted into suites: **Dev** (no database, 231), **QA**
(one module on a real database, 319), **Integration** (where parts meet, 154), **UAT** (a real
browser, 17), with the frontend gate and the load test beside them - 721 tests, all passing.

- Every test class carries `[Trait("Category", TestCategory.X)]`; classes that are all refusals
  also `[Trait("Kind", TestCategory.Negative)]`. `TestCategoryTests` fails a class without one.
- `dev\Run-AllTests.ps1` runs every suite (`-Load` / `-FullLoad` for the load test) and writes
  a table and `report.md` to `backend\artifacts\test-run-<time>\`. `Run-Tests.ps1 -Suite
  Dev|QA|Integration|Negative`, `Run-BrowserTests.ps1 -Suite UAT|Integration|Negative`.
- **`ApiNegativeTests`** (Integration, negative): the running API swept over HTTP from its own
  OpenAPI document - all 295 operations - without signing in, with empty, broken and unknown
  input, as a clinic admin on platform endpoints, as support on clinic endpoints, as Reception
  (held to `FrontDeskTests`' list both ways), across clinics, and with forged tokens.
- **`PlatformHealth`** browser journey: support signs in and uses the Health tab; no patient
  name or phone appears on it. The run's API gets a support password made up for the run
  (`SIVAYAANHMS_UAT_PLATFORM_PASSWORD` / `PlatformAdmin__Password`).
- **Fixed, found by the sweep** (each was a 500 from a foreign key, now a 400 with a sentence):
  marking a reminder with no or a stale patient - "Choose a reminder from the list." / "That
  patient no longer exists." (`AppointmentsService.SetReminderRowAsync`); saving a reference range
  for an analyte that is not there - "That analyte no longer exists."
  (`PathologyLabService.SaveReferenceRangeAsync`). Tests in `VaccineReminderWindowTests` and
  `LabResultRowTests`.
- `docs/architecture/TESTING.md` rewritten for the web (it described the desktop's tests).

### Document numbers hand their database connection straight back

`NumberService.NextAsync` (every bill, visit, receipt, lab order and admission number) opened the
context's connection by hand and never closed it. EF does not close a connection it did not open,
so the context kept a connection out of the pool until it was disposed, through the whole save
that followed. Now it opens through EF and closes in a `finally`. Inside a caller's transaction
EF's open count keeps the connection open for the commit, so the number still rolls back with the
document. Nothing changes on screen; under load, connections go back to the pool sooner.

- Tests: `NumberServiceConcurrencyTests.A_number_hands_its_connection_back_to_the_pool` and
  `Inside_a_transaction_the_connection_stays_and_the_number_rolls_back`.
- Rule (CLAUDE.md): raw SQL opens the connection through EF and closes it in a `finally`.

### The waiting board no longer keeps old boards in memory

`WaitingBoardCache` kept a board for every clinic and every date asked about, and dropped one only
when that clinic next saved a visit, a doctor or its settings. So the API's memory grew by a board
per clinic per day for as long as it ran, each one holding patients' names. Now every new board
drops all the stale ones first, so the cache holds only boards built in the last 2 seconds. Nothing
changes on screen.

- Test: `WaitingDisplayTests.The_cache_lets_go_of_a_board_once_it_is_stale`.
- File: `Data/WaitingDisplayService.cs` (`WaitingBoardCache.Keep`).

### A visit booked without a real patient or doctor is refused in words

Booking a visit (OPD walk-in, or an appointment checked in) with no patient or doctor, or one
that no longer exists in this clinic, used to fail with a server error from the database's foreign
key. `OpdService.BookVisitAsync` now refuses it first: "Pick a patient before booking.", "Pick a
doctor before booking.", "That patient no longer exists.", "That doctor no longer exists." (400,
shown as-is). The screens always send both, so this is the answer to a stale or bad request; nothing
changes for a normal booking. Test: `OpdPrescriptionAndPatientTests.A_booking_without_a_real_patient_or_doctor_is_refused_in_words`.

### Enterprise Admin, phase 1: how every clinic is doing (branch `modular-api`)

**DATABASE CHANGE: migration `EnterpriseWatch`** (four new tables, nine new indexes; no existing
column changes). Apply before starting the new API.

**What support sees** (console → **Health**, now the first tab)

- Every clinic worst first: *At risk*, *Slipping*, *Not started*, *Steady*, *Thriving*, *Switched
  off*, each with why ("No record in 3 days", "Records down 45% on last week", "Stuck at: first
  bill").
- A window of 4 hours, 24 hours, 7 days or 30 days: people using it, records and the change,
  a trend, refusals and server errors, failed sign-ins, last seen, licence, setting-up progress.
  **Need a call** filters to the clinics to phone.
- **Open** a clinic: records in bars and by kind, a six-step setting-up checklist, each user's
  row (device, last seen, sign-ins, records, refusals, a timeline), where people were stopped,
  and what happened.
- Clinic screens: no change.

**Rules**

- **Nothing on a clinic's request path but a counter in memory.** Saved every minute, records
  recounted every 15 minutes from each row's own `CreatedAt` / `CreatedByUserId`; a failure here
  is logged and never fails a clinic request. `Enterprise:WatchEnabled` (on) switches it off.
- **Counts and times, never a record.** A refusal's message is not kept (it can name a patient),
  only the endpoint; a name typed at sign-in only when it is a real account at that clinic.
- Health rules (`EnterpriseHealthService.Judge`): switched off; licence expired; never entered a
  record; no record 3+ days; records under 60% of last week's (with 10+ last week); records on 5
  of 7 days and 90% of last week's; otherwise steady.
- Kept 35 days (15-minute counts, presence, refusals); sign-ins 180 days.
- Phases 2 (staff accounts, audit log, plans, WhatsApp settings, notices) and 3 (registration)
  are written down as a to-do list in `docs/architecture/ENTERPRISE_ADMIN.md`.

**Endpoints** (platform support only): `GET /api/platform/health?window=`,
`GET /api/platform/clinics/{id}/watch?window=`.

**Files**: `Data/Enterprise/` (`EnterpriseWatch`, `EnterpriseRollup`, `EnterpriseHealthService`),
`Api/Enterprise/` (middleware, worker), `EnterpriseController`, `AuthController` (sign-ins),
`frontend/src/pages/PlatformHealthPanel.tsx`, `PlatformClinicWatch.tsx`, `platformWatch.ts`.
Tests: `EnterpriseWatchTests` (16). New module **Enterprise** in `ModuleBoundaryTests`.

### The front desk on a phone (branch `modular-api`, phase 1)

**No database change, no migration, no API change.**

**What users see**

- Opened on a phone (narrow **and** touch screen), the app shows its own phone version: tabs
  for **Queue**, **Patients**, **Appointments** and **More** along the bottom.
  - Queue: the day's tokens as a list; tap one for a sheet of actions (take fee, arrived,
    complete, reopen, receipt or slip, Rx pad, med bill, WhatsApp, cancel with a reason);
    **+ Book visit**.
  - Patients: search as you type, **+ New**, a patient's record on its own screen with folding
    sections; the phone's Back returns to the list.
  - Appointments: a day's list; a sheet with check in, slip, call, WhatsApp welcome,
    reschedule, cancel with a reason; booking as a screen of its own.
  - Any other screen: **Built for a computer**, with **Open desktop view**.
  - More: **Use desktop view** (kept on that phone; a **Phone view** button goes back), theme,
    change password, sign out.
- Computers and tablets: nothing changes.

**Rules**

- **The desktop is not changed for the phone.** The phone has its own shell and screens in
  `frontend/src/mobile/`; the only edit to existing code is the shell switch in `App.tsx`.
  The phone code and its CSS are a separate download a computer never fetches (checked in the
  production build: the entry file and `index.css` carry none of it).
- Every rule in `mobile.css` starts with `.m-shell`.
- Booking a visit, the fee (with its concession), the patient editor and the reason windows are
  the desktop's own components, shown full screen inside the phone shell: one set of rules.
- Same endpoints as the desktop screens, so roles, Reception's limits and one call per screen hold.
- A phone is `(max-width: 767px) and (pointer: coarse)`; `localStorage["sivayaanhms:view"]`
  (`desktop` / `phone`) overrides it on that device.

**Files**

- `frontend/src/mobile/`: `phone.ts` (which version), `MobileShell.tsx`, `MobileQueue.tsx`,
  `MobilePatients.tsx`, `MobileAppointments.tsx`, `rules.ts`, `mobile.css`.
- `frontend/src/App.tsx` (`ShellForDevice`).
- Browser test: `PhoneWorkflow` (`PhoneUatTests`): the desktop has no phone parts; the phone
  version opens; it goes back to the desktop.

### A Reception login: the front desk and nothing else (branch `modular-api`)

**No database change, no migration** (`UserRole.Reception = 5`; roles are stored as numbers).

**What users see**

- **Settings → Staff logins** offers a fifth role, **Reception**: "The front desk only: OPD
  queue, appointments and patients".
- A Reception login sees **OPD Queue**, **Appointments** and **Patients** in the menu and in
  Ctrl K, nothing else. Typing another screen's address goes back to the queue (Appointments or
  Patients when OPD is off).
- On the queue it books visits, marks arrived and completed, takes the fee and prints receipts,
  slips and the blank Rx pad; there is no **Consult**, **Edit Rx** or Enter-to-consult.
- On Patients it registers and edits, and sees a patient's visits, medicine bills and
  diagnostics bills; not vaccinations, growth, in-patient stays or lab results.
- Every other role is unchanged.

**Rules**

- The server refuses a Reception login **every endpoint not marked `[FrontDesk]`** with a 403,
  "A Reception login cannot open this. Ask an Admin." (`FrontDeskFilter`, registered for every
  controller). A new endpoint is closed to Reception until someone marks it on purpose.
- `FrontDeskTests` holds the exact list of the 44 endpoints open to it; marking one more fails
  the test until the list is changed. Consultations, clinical history, lab results, money other
  than the OPD fee, reports, the dashboard, masters and settings saves stay closed.
- WhatsApp: Reception sends only what it may print (OPD receipt, prescription, pharmacy and
  diagnostics bill).
- `GET /api/patients/{id}/record` leaves vaccinations, growth and stays out for Reception (lab
  results were already left out for any role but Doctor, Admin and Diagnosis).

**Files**

- `Api/Auth/FrontDesk.cs` (attribute, filter, document list), `Program.cs`, the `[FrontDesk]`
  marks in the Visits, Patients, Appointments, Doctors, Display, Settings, Print, WhatsApp,
  Pharmacy, Diagnostics, Auth and App controllers; `Core/Enums.cs`.
- `frontend/src/auth/frontDesk.ts` (which screens), `layout/AppShell.tsx` (menu, Ctrl K, address
  guard), `pages/OpdQueuePage.tsx`, `pages/PatientsPage.tsx`, `settings/StaffEditorDialog.tsx`.
- Tests: `FrontDeskTests.cs`; Reception cases in `ScreenEndpointTests.cs`.

### A concession every bill starts with (branch `modular-api`)

**No database change, no migration** (two settings keys per bill type, like the limits).

**What users see**

- **Settings → Features → Concession limits**: each kind of bill has **Limit** and, new,
  **Starts at** (%). A new OPD fee, pharmacy, diagnostics, lab, procedure or IP bill opens with
  that percentage already in **Concession** and the reason "Standard concession 10%"; the dental
  case shows it filled in until **Set concession**. The desk can change or clear it; **Clear**
  puts it back. A bill opened for editing keeps its own.

**Rules**

- Starts at ≤ Limit, refused on save ("The default concession on the pharmacy bill (10%) is more
  than its limit (5%)..."): a bill must never open already refused for a desk login.
- Worked out like the limit (`floor(bill × % ) / 100`), so the server's limit check always passes.
- Only a starting value on screen: the server applies nothing by itself, the bill saves what the
  desk sends, with its reason and who gave it, as before.

**Settings**

- `GeneralSettings.ConcessionDefault{Opd,Pharmacy,Diagnostics,Lab,Procedures,Dental,Inpatient}Percent`,
  keys `concession.default.*`; `ConcessionDefaultPercent(bill)`.

**Files**

- `frontend/src/shell/concessionLimit.ts` (`useConcession`: follows the default until typed), used by
  `CollectFeeDialog`, `PharmacyCounterPage`, `DiagnosticsPage`, `PathologyLabPage`, `PediatricsPage`,
  `AdmissionPage` (final bill), `DentistPage` (case concession); `SettingsPage` (the boxes).
- Tests: `ConcessionTests` (+2).

### Print some of an order's lab tests, or each on its own page (branch `modular-api`)

**No database change, no migration.** Print with nothing chosen prints exactly what it did.

**What users see**

- **Print report** (Pathology Lab), **Print** on a patient's Lab results (Patients, Pediatrics,
  Gynecology, in-patient file) and on the Dentist's Lab tests tab: an order with more than one
  test with results opens a window. Every test is ticked; untick some and the button reads
  **Print 2 of 3**. **Start each test on a new page** (off by default, needs two ticked) prints
  each test as a report of its own: patient boxes, signature and its own "Page 1 of 2". One PDF
  either way. An order with one test prints straight away, as before.

**Rules**

- Every test ticked is the whole order, the **Not reported** list included; a print of some
  tests leaves that list off, so it does not read as part of what was asked for.
- A test not on the order, or one with no results, is refused with a sentence (400), never
  quietly dropped (`LabReportPrinter.ChooseTests`).
- Verification is still per order: nothing prints before the order is verified.

**Endpoint**

- `GET /api/print/lab-report/{orderId}` takes two optional extras: `tests` (repeatable, the
  `LabOrderReport` ids) and `newPage=true`. Without them the answer is unchanged.

**Files**

- `Printing/LabReportPrinter.cs` (`ChooseTests`; each test composed as its own document and
  merged with `Document.Merge(...).UseOriginalPageNumbers()`), `LabReportData.Only` /
  `ListNotReported`; each format's `Generate` split into `Compose` + render.
- `frontend/src/clinical/LabPrintDialog.tsx`, `clinical/labPrint.ts`; used by
  `PathologyLabPage`, `clinical/LabResults`, `dental/LabTestsTab`.
- Tests: `LabReportSelectionTests` (11).

### Fewer calls, lab results in every department, one owner for each table (branch `modular-api`)

Phases 0-4 of `docs/architecture/MODULAR_API_PLAN.md`. **No database change, no migration.** Every
old endpoint still answers as before, so a browser tab left open keeps working through the release.

**What users see**

- **Lab results** for a Doctor or Admin on Patients, Pediatrics, Gynecology and the in-patient file,
  beside the Dentist's tab and the consultation history. One look: out of range in red, Print.
- **A lab value shows only once the lab has verified it.** The consultation history used to show
  values while they were still being typed, without saying so. They now read "Lab tests in progress".
- **The chosen patient goes with you** between Patients, Diagnostics, Pediatrics, Gynecology, Dentist
  and Pathology Lab. **Change patient** lets go of them.
- Screens open faster, above all the second time.
- Removing a row in a Masters window asks in the app's own box, not the browser's.
- Masters, analyte: every field shows and the window scrolls as one. Its top half used to be squeezed and cut off.
- Diagnostics, health package: Save, Clear and Cancel sit at the bottom right, as in every Masters window.

**Fixed**

- Dentist: typing a whole phone number into the patient box emptied it and chose nobody.
- Dentist: a test's values are listed in the order the report prints them.
- Dentist: the alerts strip and the open tab shared a React key, which could show a panel twice.

**Rules**

- Lab values leave the laboratory only when Verified or Completed - `LabRelease` is the one place.
- A screen asks at most 2 things to open, 1 to choose a patient: `dev\Run-BrowserTests.ps1 -Calls`.
- One module owns each table; `ModuleBoundaryTests` holds the known exceptions, which only shrink.
- A refusal our code throws becomes a 400 in `RuleErrorFilter`; controllers no longer catch it. The
  framework's own `InvalidOperationException` is now a 500, no longer shown to the desk as a message.
- Only slow lists are remembered in the browser (2 minutes, dropped by a save and at sign-in/out).
  Never stock, queue, bills, beds, results or a patient.

**New endpoints**: `GET /api/app/start`; `/api/patients/lookup`, `/{id}`, `/{id}/lab-results`,
`/{id}/record`; `/api/visits/day`, `/api/visits/{id}/consultation`; `/api/appointments/reminders/day`;
`/api/dentist/lists`, `/api/dentist/patients/{id}/workspace`; `/api/pediatrics/patients/{id}/workspace`;
`/api/diagnostics/lists`, `/workspace`, `/bills/{id}/full`; `/api/lab/lists`; `/api/pharmacy/counter`;
`POST /api/pharmacy/products/match`, `/allocate-many`. Answers are compressed, and a browser keeps its
cross-site permission for 2 hours, so most calls are no longer sent twice.

**Files**: backend `Data/Modules/*`, `Data/LabResultsService.cs`, `Core/LabRelease.cs`,
`Api/{RuleErrorFilter,ScreenParts,CounterBillAccess}.cs`, `Controllers/AppController.cs`; frontend
`api/{client,store}.ts`, `clinical/LabResults.tsx`, `shell/{findPatients,carriedPatient,useMasterEditor}.ts`,
`shell/MasterEditorDialog.tsx`. Tests: `ScreenEndpointTests` (each grouped answer equals the old ones),
`LabResultsServiceTests`, `RuleErrorFilterTests`, `ModuleBoundaryTests`, `ScreenCallsWorkflow`.
`ClinicalHistoryTests` was changed on purpose, for the verified-only rule.

### Lab report: room for a clinic's own letterhead, top and bottom

No database change. A clinic prints on paper that carries its name at the top and its address at
the foot; the report printed over both.

- **Header off now drops the footer too** (clinic line, page number, print time) in formats A, B
  and C, and keeps the bottom 3.5cm of every page clear (`LabReportPrinter.StationeryFooter`).
- **The first box starts five lines lower** in every format, header on or off
  (`LabReportPrinter.FirstBoxDrop`), so a long report may turn the page a few rows sooner.
- **Format A**: no "LABORATORY REPORT / Final report" title; boxes are now **Patient, Sample,
  Referred by**. With the header off its heading space used to close up - it is now really kept.
- Files: `Printing/LabReportPrinter.cs`, `LabReportDocument.cs`, `LabReportFormatB.cs`,
  `LabReportFormatC.cs`; tests in `LabReportFormatTests`.

### Lab: no ordered test goes missing from the results screen

A clinic billed seven tests and the results screen showed three. The other four were lab reports
made under the Diagnostics test names ("Typhi Dot", "Thyroid Profile T4") with no analytes, and a
test with nothing to type into was left off without a word; the order could not be verified either.

**No migration, but run `lab-catalogue.sql`** (now inside the API package) so clinics already live
have their empty reports filled. It ends by listing any report it could not fill.

- Catalogue: `OtherNames` gives an **empty** report under another usual name (HbA1c, LFT, CRP, Widal,
  Thyroid Profile T4 ...) its test's analytes, and one named like an analyte gets that analyte. A
  report that lists anything is left alone. New: **Typhi Dot** (IgM, IgG) and **Urine Culture**.
- An active lab report **cannot be saved without analytes**; Masters marks those that have none. The
  editor cannot save before the report's analytes have loaded (it would have wiped them).
- Results: every ordered test is listed. One without analytes says "not set up", what to do, and
  **Check again**. A list that fails to load now says so instead of looking empty.
- A result whose analyte was later taken off the report stays on the screen, correctable.
- Endpoint: `GET api/lab/reports/without-analytes`.
- Files: `Data/PathologyLabSeeder.cs`, `Data/PathologyLabService.cs`, `deploy/sql/lab-catalogue.sql`,
  `frontend/src/lab/resultProgress.ts`, `ResultEntry.tsx`, `masters/LabReportEditorDialog.tsx`,
  `dev/Build-Package.ps1`; tests `LabReportWithoutAnalytesTests`.

### Lab: a summary at the end of each test

**DATABASE CHANGE — migration `LabReportSummaries`** (one new table). Run the package's
`apply-pending-migrations.sql` (backup first) before starting the new API, then
`deploy/sql/lab-catalogue.sql` so clinics already live get the starter summaries (and, if it has
not been run since, the smear phrases).

- **Result entry** has a **Summary** box under each test's results, saved with them. Optional:
  Verify does not ask for one. `LabOrderReport.Notes` holds it; that column existed and printed,
  but no screen had ever written it.
- **Ready summaries**: each test's own list (`LabReportSummary`), picked at the counter, edited in
  Masters → Lab reports. Starter set for CBC, LFT, KFT, lipids, thyroid, urine, Widal, dengue,
  malaria, HbA1c and blood sugar - findings, not diagnoses; the lab reviews the wording.
- **Suggest** drafts one from the values on screen, saved or not (`DraftSummary`): what is outside
  this patient's range, then "All (other) parameters are within the reference range." It claims
  only what is known: with a result still blank, "The results reported ..."; a reading that could
  be either side ("< 148" against 10 - 100) is stated, not called normal. A smear reads "RBC: ...
  / WBC: ... / Platelets: ..." from the phrases picked.
- Picking and suggesting **add** to what is typed, never replace it. Only an untouched earlier
  suggestion is replaced by a new one.
- **Verified reports**: a changed summary needs a reason and is audited ("summary changed"), like a
  changed result. After any correction the screen stays on that test and says to print again.
- Prints as **Summary** in all three formats (was "Interpretation" / "Note"). The dentist's results
  and the doctor's patient history show it too.
- **Format A: the ABNORMAL RESULTS SUMMARY box moved below the readings** (a clinic's request). It
  used to open the report; it now follows the last test, before NOT REPORTED. B and C have no box.
- A summary never parts from its label or its test: it is the last row of the test's table in all
  three formats, and moves to the next page whole (`SummarySpace`) under the repeated test name.
  Format B's department and test name now repeat on a continuation page, as A's and C's did.
- Masters → Lab reports: the dialog scrolls as one; Delete asks in a dialog, not a browser box.
- Endpoints: `GET/POST api/lab/reports/{id}/summaries`, `POST api/lab/summaries/{id}/remove`,
  `POST api/lab/orders/{id}/reports/{lineId}/summary-draft`; the per-test save takes `summary`
  (null leaves it, blank clears it) and returns `summaryChanged`.
- Files: `Data/PathologyLabService.cs` (`SaveTestAsync`, `DraftSummary`),
  `Data/PathologyLabSeeder.cs` (`Summaries`), `frontend/src/lab/ResultEntry.tsx`,
  `SummaryPicker.tsx`, `testSummary.ts`, `masters/LabReportSummaries.tsx`; tests
  `LabTestSummaryTests` (17).

### A waiting-room television for the OPD queue

Reception has a big screen at the desk and patients standing in front of it asking the same
question all day. The only answer until now was the receptionist's own monitor, which cannot be
shown to a room: it carries phone numbers, dates of birth, fees and the name of whoever is signed
in. So the queue now has a screen of its own.

**What reception does.** OPD Queue -> **Waiting-room screen** opens the board in a second browser
tab. Drag that tab's window onto the television in extended-display mode, press **Full screen**,
and leave it. The desk's own tab is untouched and keeps working.

**What the room sees.** The clinic's name and the time, then a panel per doctor: **NOW SERVING**
with the token in very large type and the patient's name under it, **NEXT** with the five tokens
after it, and how many are waiting in all. One doctor fills the screen; several get a panel each.
Where more than one doctor is working, a discreet picker in the corner can hold the board to one
of them - the choice goes into the URL (`/tv?doctor=...`), so it survives a restart. The controls
fade when the mouse stops.

**What it never carries.** Token code and patient name, the doctor's name, counts. No phone, no
date of birth, no age, no patient or visit id, no fee, no address, no username - not hidden by
CSS, *absent from the response*. `WaitingDisplayTests` asserts that on the serialized JSON.

**Two ways in, and it must never show a login form.**

- Signed in, on the reception PC: `GET /api/display/board`. If that session expires, the board
  does **not** bounce to `/login` the way every other screen does - a password box on a waiting-room
  wall - it shows *Display paused* and keeps polling, and comes back by itself the moment reception
  signs in again. `api.getQuiet` in `api/client.ts` is that opt-out, and exists for this
  screen only.
- With a display key, for a television driven by its own stick: Settings -> Features ->
  **Waiting-room screen** (Admin only) switches it on, mints a 43-character key and shows the
  address to bookmark. `GET /api/display/board/public?key=...` is the only anonymous route in the
  application that returns clinic data. **New address** replaces the key, and every old address
  stops working at once. While the switch is off, every key answers 404; the signed-in route is
  unaffected, so the ordinary second-tab setup needs none of this.

**Rules this introduced**

- Now serving is the doctor's `InConsultation` token, and nobody in the room means `-`, never the
  next one. Cancelled and completed tokens are off the board. Yesterday's queue is not today's.
- Next is capped at five names while the waiting count is not: the sixth person's wait is not
  shortened by reading their name on a wall.
- The public route takes **no date** - an address that could be walked backwards through the week
  would be a list of who attended this clinic.
- The board is cached per clinic for 2 seconds, and that entry is dropped by `AppDbContext` on any
  save that touches a `Visit`, a `Doctor` or `Settings` - so a token called at the desk is on the
  wall at the very next poll, while repeated anonymous polls still cost one query.
- The board lists **every** working doctor, including one with nobody yet, so the operator's picker
  is complete first thing in the morning; the screen itself hides an empty panel unless that doctor
  has been picked.
- The key is stored in plain text on purpose: Settings has to show it so somebody can copy it, and
  it unlocks one thing - a board of token numbers the waiting room is already looking at. It is not
  a login and carries no session.

**Endpoints**: `GET /api/display/board`, `GET /api/display/board/public?key=...`,
`GET|POST /api/settings/waiting-display` (Admin).
**Migrations**: none - the two settings are ordinary key/value rows.
**Files**: `Data/WaitingDisplayService.cs`, `Api/Controllers/DisplayController.cs`,
`Data/SettingsService.cs`, `Data/AppDbContext.cs`, `tests/WaitingDisplayTests.cs` (20 tests),
`pages/TvBoardPage.tsx`, `tv/board.ts`, `pages/OpdQueuePage.tsx`, `pages/SettingsPage.tsx`,
`App.tsx`, `main.tsx`, `api/client.ts`, `index.css`, `dev/loadtest/probe.mjs`.

The load test now polls the board as a screen of its own (12 in the mix: a television
asks every five seconds and nobody ever walks away from it). 40 users over 10 clinics:
p50 3 ms, p95 36 ms, no errors.

Checked in the browser against the dev API with two doctors: the single-doctor layout, the
two-panel layout, the picker surviving a reload, a token called at the desk reaching the wall in
under five seconds with the TV tab untouched, the payload read off the network, the keyed address
working with no session in the browser at all, a replaced address going dead, and *Display paused*
healing by itself. 1920x1080 and 3840x2160.

### Deleting an analyte or a reference range asks in a dialog, not a browser box

The analyte master was still guarding its two deletes with `window.confirm`, which this project
forbids for three reasons that all bit here: the box ignores the theme, it can say only one line,
and an automated browser suppresses it - so the guarded delete silently did nothing and nobody
noticed, because nothing was ever driven through it.

Both now open **`shell/ConfirmDialog.tsx`**, a new shared dialog for something irreversible that
carries no reason (a cancellation that must be recorded still uses `ReasonDialog`). It differs
from the browser box in ways that matter:

- **Focus opens on "Keep it"**, not on the destructive button, so Enter on a dialog nobody read
  keeps the row. `autoFocus` was not enough - the dialog opened focused on "Delete it" - so the
  safe button is focused in a layout effect, which runs before `useModalBehaviour` claims focus.
- **It says what else goes.** Deleting an analyte takes its reference ranges and standard phrases
  with it, and an analyte used in a report definition or with results on file cannot be deleted at
  all - the dialog says so, and says to untick Active instead. Deleting a range says that results
  already reported keep the range printed on them.
- **A refusal lands on the dialog.** `onConfirm` throwing keeps it open with the server's own
  sentence on it ("This analyte is used in a report definition and cannot be deleted. Deactivate
  it instead."), where the eye already is, instead of behind the dialog at the top of the editor.
  Focus returns to "Keep it" afterwards, or Escape would no longer reach the dialog - the button
  that was clicked goes disabled mid-call, which drops focus to the document.

Verified against the dev API: the refusal path on a seeded analyte, and a real delete of a
throwaway reference range.

Files: `frontend/src/shell/ConfirmDialog.tsx` (new), `frontend/src/masters/LabAnalyteEditorDialog.tsx`
(the dialog is now a sibling of the editor's overlay, not nested inside it - hence the indentation
churn), `CLAUDE.md`. No API, enum or migration change. The twenty-odd other `window.confirm` call
sites are untouched; `ConfirmDialog` is what they should become.

### A descriptive lab result can be picked from the laboratory's own phrases

A peripheral smear is not a number. It is reported in set sentences a laboratory keeps on a sheet
beside the microscope - "NORMOCYTIC NORMOCHROMIC RBCS.", "NEUTROPHILIC LEUCOCYTOSIS",
"ADEQUATE." - and until now the counter typed each one out. Typing them is slow and, worse,
inconsistent: the same finding reaches two reports in two wordings, and a doctor comparing this
month's smear with last month's cannot tell whether anything actually changed.

**Result entry** now shows a **Phrases** button beside a descriptive analyte that has any, and
picking one fills the box. Nothing is constrained - the box is still free text, a finding nobody
wrote a phrase for is still reportable, and a picked phrase can be edited afterwards. The input is
also wider for a descriptive analyte: 8rem showed a tenth of a smear's sentence.

**A phrase can name a guide**: another analyte and a band of it. Enter the haemoglobin on an order
and the red-cell phrase that goes with it is marked **"Fits this patient"** - which is how the
laboratory's own sheet is laid out, each red-cell wording against the haemoglobin it belongs to.
It is only ever a suggestion, never a default and never a filter; the slide in front of the
counter decides. The guide is read from the order being typed into, so one patient's numbers never
mark another's phrases.

**Masters > Lab analytes** gains a **Standard phrases** section beside Reference ranges, with the
same shape: saved one at a time, on an analyte that already exists. A clinic can reword, reorder,
deactivate or delete any of them.

The seed ships the three smear groups from the laboratory that asked for this -
**RBC Morphology** (4 phrases, each guided by haemoglobin), **WBC Morphology** (6) and
**Platelets on Smear** (3) - in their wording, their capitals and their order. Phrases are matched
on their text, so re-running the seed never undoes a clinic's edits.

- **Migration `LabResultPhrases` - DATABASE CHANGE.** New table `LabResultPhrases`
  (AnalyteId, Text, GuideAnalyteId, GuideLow, GuideHigh, SequenceOrder, Active), FK cascading from
  `LabAnalytes`, indexed `(TenantId, AnalyteId, SequenceOrder)`.
- Endpoints: `GET  /api/lab/analytes/{id}/phrases?orderId=` (the order is what marks a phrase),
  `POST /api/lab/analytes/{id}/phrases`, `POST /api/lab/phrases/{id}/remove`. A phrase always
  belongs to the analyte in the route, never one named in the body.
- `GET /api/lab/orders/{id}/result-rows` gained `hasPhrases`, so the button appears only where it
  leads somewhere. It costs one more query for the whole order, not one a row.
- Files: `Core/Entities.cs`, `Data/AppDbContext.cs`, `Data/PathologyLabService.cs`,
  `Data/PathologyLabSeeder.cs`, `Api/Controllers/PathologyLabController.cs`,
  `frontend/src/lab/PhrasePicker.tsx` (new), `frontend/src/lab/ResultEntry.tsx`,
  `frontend/src/lab/resultProgress.ts`, `frontend/src/masters/LabAnalyteEditorDialog.tsx`,
  `frontend/src/api/types.ts`, `frontend/src/index.css`, `deploy/sql/lab-catalogue.sql`.
- Tests: `LabResultPhraseTests.cs` (25) - the bounds are inclusive and either may be left open, a
  phrase with no guide or no bounds is never marked, `"< 4"` reads as 4, an inactive phrase is not
  offered, and seeding twice adds nothing twice.

### A lab report can print in a third format, Format C

A second outside laboratory's sheets arrived (11 PDFs). Reading them first was worth it: **four of
them are already Format B** - the same layout the product reproduced from the first lab - and one
is a blank export. Five are a genuinely different layout, which is what this adds.

**Format C**, pickable in Settings > Document branding beside A and B:

- A **ruled box** at the top carrying patient and billing details in two columns -
  `PATIENT ID`, `NAME`, `GENDER / AGE`, `MOBILE NO`, `REF DR.` on the left;
  `BILL NO`, `BILL DATE`, `COLLECTED ON`, `REPORTED ON`, `PRINTED ON` on the right. Unlike
  Format B's sample, the box repeats on continuation pages, so no sheet is anonymous.
- One ruled column header - `Investigation` / `Result` / `Units` /
  `Biological Reference Range` - then each test under a centred department and name.
- Set in a **serif face** throughout. That is the sample's most obvious signature and the thing a
  lab notices first, so it is fixed rather than taken from the clinic's print font.
- Sub-headings inside a panel (`PT WITH INR`, `ACTIVATED PARTIAL THROMBOPLASTIN`), an
  out-of-range value in **bold** and nothing else marking it, then
  `****** END OF REPORT ******` and a technician/pathologist sign-off.

Three things it deliberately does not copy, all in `docs/PARITY_PATHOLOGY_LAB.md`:

- The sample's own department names disagree with each other - one sheet reads
  `DEPARTMENT OF BIO CHEMISTRY` where the rest read `BIOCHEMISTRY`. Here the heading comes from
  the test master's Department field, so every sheet from one clinic agrees.
- Its `Note :` line is the same sentence typed onto every report. Here it is the report's own
  note, printed only when there is one.
- A billed test the lab could not report is listed rather than passed over, as in A and B.

**The grouping rule now lives in one place.** Deciding when a panel earns sub-headings was private
to Format B; Format C needs the identical rule, so it moved to `LabReportDocument.Grouped` and both
formats call it. Two formats can no longer drift into disagreeing about what one panel looks like -
`A_sub_heading_is_grouped_exactly_as_format_B_groups_it` fails if that sharing is undone. Format
B's own 13 tests passed unchanged across the move.

- Files: `Printing/LabReportFormatC.cs` (new), `Printing/LabReportDocument.cs` (the shared
  `Grouped` / `AnalyteOf` helpers and the `LabGroupedLine` record), `Printing/LabReportFormatB.cs`
  (now calls the shared rule), `Printing/LabReportPrinter.cs`, `Core/Enums.cs`,
  `frontend/src/pages/SettingsPage.tsx`, `frontend/src/api/types.ts`.
- No migration: the setting is the same `docs.lab.format` key, which now also accepts `C`. A value
  a build does not recognise still falls back to Format A.
- Tests: `LabReportFormatCTests.cs` (15). The bold-is-abnormal check could not reuse Format B's
  font-resource trick - Format C prints every investigation name bold at the row size, so the
  counts come out equal either way - so it varies the flag alone and asserts the documents differ.

### A test master names its department, and the seeded ones come with proper names

Format B prints a `DEPARTMENT OF ...` heading above each test, and it was reading that from the
test's **category**. Categories are how a clinic finds a test when ordering, so they are as
fine-grained as the people using that screen want - which gave "DEPARTMENT OF URINE",
"DEPARTMENT OF VITAMINS" and "DEPARTMENT OF TUMOUR MARKERS". A department is where the sample is
actually worked and there are only ever a handful.

**Masters > Lab reports** gains a **Department** box with the usual list - Biochemistry, Clinical
Pathology, Cytology, Hematology, Histopathology, Hormones, Immunology, Microbiology, Molecular
Biology, Serology - and it takes any text, so a lab running something else can name it. Blank
falls back to the department the category implies, shown greyed in the box, so the field only has
to be touched where a clinic disagrees.

The mapping is taken from the diagnostic centre whose format this reproduces, not invented:
immunoassays (**thyroid, B12, tumour markers**) are reported from **Immunology** rather than
Biochemistry, bleeding and clotting times from **Hematology** rather than a coagulation department
of their own, and urine, stool and semen from **Clinical Pathology**. Worth knowing that one of
that lab's own reports says "DEPARTMENT OF BIO CHEMISTRY" while the rest say "BIOCHEMISTRY" -
which is what a free-text heading with no master behind it gets you, and the reason this is a
field with a list rather than another text box.

- Migration: `LabReportDepartment` - one nullable `Department` column on `LabReports`, **and a
  backfill** that fills it in from each test's existing category, so a clinic upgrading gets
  correct headings without opening eighty-nine test masters. **DATABASE CHANGE.**
- New clinics: `PathologyLabSeeder` writes the department for all 89 seeded reports, derived from
  the same mapping rather than 89 more literals - so a clinic seeded today and one upgraded
  yesterday print the same heading.
- `LabDepartments` (`Core/LabDepartments.cs`) holds the suggestion list and the mapping;
  `Resolve(department, category)` is the order of preference - the test's own, else the category's,
  else the category itself, so a category nobody mapped still prints something real.
- `LabReportSection` gained `Department`, resolved once in `LabReportDocument.Sections`, so no
  format works it out for itself.
- Files: `Core/LabDepartments.cs`, `Core/Entities.cs`, `Data/PathologyLabSeeder.cs`,
  `Data/PathologyLabService.cs`, `Api/Controllers/PathologyLabController.cs`,
  `Api/Controllers/PrintController.cs`, `Printing/LabReportDocument.cs`,
  `Printing/LabReportFormatB.cs`, `frontend/src/masters/LabReportEditorDialog.tsx`,
  `frontend/src/masters/labDepartments.ts`.
- Tests: `LabDepartmentsTests.cs` (9), including one that reads the migration's SQL back and
  asserts its `CASE` arms agree with `LabDepartments.ForCategory` - the duplication is only safe
  while the two say the same thing - and one that fails if any seeded report's category has no
  department. `LabReportFormatBTests` gained the three sources of a heading.

### Pathology lab reports can print in a second format, picked in Settings

A clinic coming off paper wants the report sheet its own doctors already read, and every
laboratory's looks different. The layout is now a setting rather than a decision taken in the
code: **Settings > Document branding > Lab report format**.

**Format A** is everything the product printed before this change - boxed REFERRED BY / PATIENT /
SAMPLE panels, a summary of every abnormal result at the top, and those results in red with an H or
an L. It is the default, so a clinic that never opens the setting sees no difference at all.

**Format B** reproduces the sheet a diagnostic centre sent us, which is the shape most reference
labs here use: a tall band at the top of every page left clear for pre-printed letterhead, a Code
128 barcode of the order number at its foot, the patient on one line and the four timestamps
(registered, collected, received, reported) on another, then each test under a centred
`DEPARTMENT OF HAEMATOLOGY` heading with TEST / RESULT / UNIT / REFERENCE RANGE columns that repeat
on every page the table runs onto, and a QR code of the order number under it. **An out-of-range
value is marked by weight alone** - no letter beside it and no colour, which is the only marking
that survives the mono laser these are printed on.

Both formats obey the Header switch, and both decide what is abnormal, which results print and
which tests went unreported through the same shared code - so that can never mean one thing on one
format and another on the other.

Two places where Format B deliberately does **not** copy the sample, both recorded in
`docs/PARITY_PATHOLOGY_LAB.md`:

- The sample's second page identifies nobody - no name, no case number, no page number. Format B
  repeats a one-line strip (`name` / `Case No`) on continuation pages and numbers every page.
- A billed test the lab could not report still appears, under NOT REPORTED, as it does on Format A.
  The receipt lists every test, so silence there reads as a lost page.

**Analytes gain a Method** (Masters > Tests): "Diazonium", "Dipstick/Peroxidase". It prints under
the analyte name on formats that show it and is left out entirely when blank, so no existing
report changes until a clinic fills it in. An accredited lab has to state its method, and two labs
measuring the same analyte different ways can report different numbers for the same sample.

- Migration: `LabAnalyteMethod` - one nullable `Method` column on `LabAnalytes`. **DATABASE CHANGE.**
- New setting: `docs.lab.format` (`A` by default). New enum `LabReportFormat` in `Enums.cs`.
- New package: **QRCoder** 1.9.0 (MIT, no dependencies) in `SivayaanHMS.Printing`, for the QR code.
  Code 128 is implemented here in `Code128.cs`.
- Files: `Printing/LabReportPrinter.cs` (picks the layout - the only thing callers touch),
  `Printing/LabReportFormatB.cs`, `Printing/Code128.cs`, `Printing/LabReportDocument.cs` (now
  Format A, and still the home of the projection both share), `Data/SettingsService.cs`,
  `Api/Controllers/PrintController.cs`, `frontend/src/pages/SettingsPage.tsx`,
  `frontend/src/masters/LabAnalyteEditorDialog.tsx`.
- Adding the next lab's format is one new document, one enum member and one line in
  `LabReportPrinter` - no edit to the formats already there.
- Tests: `LabReportFormatBTests.cs` (11), `LabReportFormatTests.cs` (5), `Code128Tests.cs` (9).
  `PdfContent` gained `Fonts`/`FontsAtSize` - how "abnormal is bold" is asserted without a text
  extractor - and `PageCount`. `Code128.TableIsWellFormed()` checks the 107-symbol pattern table
  against the symbology's own rules, because a wrong digit in it prints bars that look right and
  scan as nothing.

### A verified lab report can be corrected, and a Header switch for every document

No database change. New setting key `docs.print.letterhead`; new query parameter
`?header=` on `GET api/print/lab-report/{orderId}`; `POST api/lab/orders/{id}/reports/{orderReportId}/results`
now takes an optional `reason`.

**Correcting a verified report.** The results screen used to lock the moment an order was
verified, which left no way to fix a value typed into the wrong row - the mistake a counter
usually notices *after* the print, not before. It is editable again, with the one condition the
clinic already applies to anything irreversible: the save asks why, and writes an `AuditEntry`
naming what changed (`Hemoglobin = 11.2`, `ESR cleared`) with the user, the time and the reason.
Saving a verified test unchanged asks nothing and logs nothing. Before verification nothing
changes - entering results is just the job. The order stays Verified; an amendment does not drop
it back into the lab's queue. Cancelling a test is still refused once the report is out, so that
button now goes rather than failing on the click. Amendments appear in Reports > Cancellations,
which is the audit log ("Cancellations (audit log)") rather than a list of cancellations only.

**What a save reports.** The screen posts every analyte on the panel and most of them are blank,
and the counts came from what was *sent*: a save that corrected one value announced "6 saved, 16
cleared", and the first audit entry listed sixteen analytes as cleared that had never been filled
in. Both the count the screen reports and the audit entry now come from the rows that actually
moved - one changed value says "1 saved", pressing Save having typed nothing says "nothing
changed", and an analyte that was blank before and after is not reported at all. The message also
no longer reads "On to Complete Blood Picture (CBC)" while leaving you on that very test: when it
is the only one still wanting results it now says so.

**Header.** Settings > Document branding gains a **Header** checkbox: the clinic's name, address,
phone and logo at the top of every printed document. A clinic feeding its own pre-printed
letterhead stationery through the printer turns it off, or the identity prints twice. The space
it occupied is **left blank rather than closed up**, so everything below lands exactly where it
does on a plain sheet. The document's own title - "CASH RECEIPT", "LABORATORY REPORT" - keeps
printing either way, and so do the lab report's patient and sample panels: a report that does not
name its patient is not safe to hand over. Defaults to on, so a clinic that never opens the
setting prints exactly what it always did.

The Pathology Lab's print bar carries the same **Header** box for one print, starting from the
clinic's setting - for the copy that goes on different paper from the usual. Untouched, the
request carries no override and the server follows the clinic's setting, so the two cannot
disagree.

- Files: `Data/SettingsService.cs` (`DocumentTheme.PrintLetterhead`), `Printing/WpfBuilder.cs`
  (the shared letterhead, used by every desktop-ported document), `Printing/LabReportDocument.cs`,
  `Api/Controllers/PrintController.cs`, `Data/PathologyLabService.cs`,
  `Api/Controllers/PathologyLabController.cs`, `pages/SettingsPage.tsx`,
  `pages/PathologyLabPage.tsx`, `lab/ResultEntry.tsx`, `api/types.ts`.
- Tests: `LabVerifiedAmendmentTests.cs` (8), `DocumentLetterheadTests.cs` (5), and
  `LabPerTestSaveTests.The_counts_report_what_changed_not_what_was_sent`.

### Pathology Lab: the step bar and counter tidied

No database change. Frontend only.

- **Step bar:** each step is now a two-line card. The app's general button rule (one fixed height,
  centred, no wrap) had squeezed the second line out of the box and pushed the text off-centre.
  The current step is tinted, a finished one shows a tick and its patient / order number, and a
  step not reached yet is dashed. The empty captions ("—", "none chosen") now say what the step is
  for ("pick from the list, or search", "after the patient", "sample and results").
- **First step:** the patient search has a heading, **Or find a patient** (just **Find a
  patient** when nothing is waiting), so it no longer floats under the worklist unexplained. The
  worklist's From column reads on one line ("Diagnostics DX00001 · paid there · Dr. ...").
- **Chosen patient** is one line in its card, with **Change patient** on the right, not a box
  inside a box.
- **Results toolbar:** **Mark sample collected** shows only while the order is still *Ordered*, and
  **Verify** only until the order is verified, so neither reads as a step left to do. The "prints
  once verified" note sits on the toolbar line; a rule separates the toolbar from the test.
- Files: `frontend/src/pages/PathologyLabPage.tsx`, `frontend/src/lab/LabWorklist.tsx`,
  `frontend/src/index.css` (`.flow-steps`, `.lab-find`, `.lab-order-actions`).

### Pathology Lab: three steps, and a test saved on its own

No database change. **Removed endpoint**: `POST api/lab/orders/{id}/results`.

The screen stacked everything at once — patient picker, the whole new-order form, the worklist,
the orders table and every panel's analytes — whether or not any of it applied. On the 27-panel
order the module was tested against, result entry was one wall of 88 inputs under a single
**Save results**, with no way to tell what was done or what a click would write.

- **Three stages**, read off what has been chosen rather than held as state: find the work (the
  **Waiting for the lab** worklist leads, because a sample reaches the counter before a name is
  typed) → the patient's orders, or a new one → results. A stepper walks back.
- **One test at a time**, picked from a dropdown that says where each stands —
  `8 of 22`, `done`, `not reported`, `• unsaved`. **Save and continue** (F8) saves that test alone
  and moves to the next one still wanting results.
- **A blank now clears a stored result.** The old save dropped blank values before writing, so a
  saved result could never be taken back — which made "clear the results before cancelling this
  test", instructed by both the screen and the guide, impossible to carry out. The cancel path we
  shipped was unreachable the moment a result existed.
- A test's results are written in **one transaction**. They used to go an analyte at a time, each
  on its own connection, so a rejected row left the panel half-saved.
- A value is refused if its analyte is not on the test being saved, and a cancelled test takes no
  results at all.
- Leaving an order with typing not yet saved warns once before discarding it.
- `MatchRange` is now one shared matcher: the range on the entry screen, the range a save freezes
  onto a result and the range `SaveResultAsync` uses were three copies of the same rule.
- Files: `Data/PathologyLabService.cs`, `Api/Controllers/PathologyLabController.cs`,
  new `frontend/src/lab/` (`ResultEntry.tsx`, `LabWorklist.tsx`, `resultProgress.ts`),
  `pages/PathologyLabPage.tsx`, `index.css`, `tests/LabPerTestSaveTests.cs` (9 new tests).

### The lab counter sees each reference range before typing the result, not after

No database change.

The range and flag columns were filled only from a saved result, so a technician worked down a
panel with nothing to check each value against and learnt what was abnormal only on save. On the
27-panel order this module was tested with, that was 88 values entered blind.

- New `GET /api/lab/orders/{id}/result-rows` returns every row of the screen in one call, each
  with the reference range matched to **this patient's** gender and age — Hemoglobin reads
  13 - 17 for an adult man and 11 - 14 for a child, as it should.
- A saved result still shows the range it was **filed against**, not today's master. Editing a
  range must not rewrite a report that has already gone out; only an unsaved row asks the master
  what it says now.
- The screen used to fetch each panel's analytes separately — 27 round trips on that order, each
  holding a pooled connection. It is four queries now, whatever the order's size
  (`docs/PERFORMANCE.md`).
- `RangeDisplay` is one shared formatter now, so the range on screen and the range frozen onto a
  saved result cannot drift apart and change under the technician on save.
- Files: `Data/PathologyLabService.cs`, `Api/Controllers/PathologyLabController.cs`,
  `api/types.ts`, `pages/PathologyLabPage.tsx`, `tests/LabResultRowTests.cs` (7 new tests).

### A result the analyser could not read past: "< 148" and "> 1000"

No database change.

An analyser that cannot read below its detection limit reports `< 148`, and one past the top of
its linear range reports `> 1000`. The result box refused both, because a numeric analyte got an
HTML `type="number"` input and it will not hold the `<`. A reference lab's report carried nine
such values; ours could not record one of them.

- The box is a text input now, with `inputMode="decimal"` so a numeric analyte still brings up the
  number keypad on a tablet. Reaching `<` there needs the symbol key.
- `PathologyLabService.ParseNumeric` reads a plain number or a bounded one, taking `<`, `>`, `<=`,
  `>=` and the `≤` / `≥` a technician may paste. The value is stored verbatim and prints as the
  analyser gave it.
- `FlagFor` flags a bound only where the comparison is certain: `< 148` against 211 - 911 is Low
  whatever the true value is, so it flags; `< 500` against the same range could be either side, so
  it is left unflagged rather than guessed at. A flag has to be trustworthy.
- Dropping `type="number"` lost the browser's guard against free text, so the server now refuses it
  for a numeric analyte: *"LDH takes a number. Enter a value like 12.5, or "< 148" when the
  analyser could not read past its limit."* A blank still clears a result.
- A failed action on the lab screen no longer leaves the previous one's success line up. Saving a
  bad result used to show *"1 result(s) saved."* beside the error saying it was not, which reads as
  though the save half worked. Found while checking the refusal above in the browser; the stale
  line was always possible, but only reachable now that the box takes free text.
- Files: `Data/PathologyLabService.cs`, `pages/PathologyLabPage.tsx`,
  `tests/LabBoundedResultTests.cs` (10 new tests).

### Diagnostics → Pathology Lab: tests billed at the desk go to the lab, paid once

**DATABASE CHANGE** — migration `DiagnosticsLabLink`: `DiagnosticTests.LabReportId`,
`LabOrders.DiagnosticBillId` and `DiagnosticBillNo` (all nullable), two indexes, two foreign keys.

What users see (a clinic with both modules on):

- Saving a Diagnostics bill puts its lab tests on the Pathology Lab's worklist as one order —
  nothing typed twice. The *Bill saved* popup says what went. The lab card is now **Waiting for
  the lab**, with a *From* column (Diagnostics · DX… · paid there / Dentist / Doctor).
- **Test Master → Pathology Lab report**: which lab report a test runs as (*LFT* → *Liver Function
  Test (LFT)*). Left blank it goes to the same-named lab report, or stays at Diagnostics (X-ray, ECG).
- The Diagnostics bill shows how far the lab has got, and its status follows (*Sample collected*,
  *Result received*).

Rules:

- **Money counted once, on the Diagnostics bill**: the lab order mirrors the amounts but is left
  out of Collections and dashboard activity; its receipt reads "PAID ON DIAGNOSTICS BILL DX…";
  the lab counter cannot re-bill it.
- Bill changes follow while the lab has not started. A test with a sample collected or a result
  entered cannot come off the bill until the lab marks it not reported (that cancel takes ₹0 off —
  the refund is the desk's edit). Deleting the bill is refused once the lab has started.
- Lab progress moves the bill forward only, never to Completed (the bill may carry non-lab tests).
- With the lab switched off nothing new is sent; an order already made keeps following its bill.

Endpoints: `GET /api/diagnostics/bills/{id}/lab`. Changed: `POST /api/diagnostics/tests` takes
`labReportId`; lab orders carry `diagnosticBillId` / `diagnosticBillNo`; the lab worklist
(`GET /api/lab/orders/requested`) includes Diagnostics orders.

Files: `Data/DiagnosticsLabLink.cs` (all the rules), `Data/DiagnosticsService.cs`,
`Data/PathologyLabService.cs`, `Api/Controllers/DiagnosticsController.cs`, `ReportsController`
and `DashboardController` (takings), `Printing/LabReceiptDocument.cs`;
`diagnostics/TestEditorDialog.tsx`, `pages/DiagnosticsPage.tsx`, `pages/PathologyLabPage.tsx`.
Tests: `DiagnosticsLabLinkTests` (7).

### OPD: prescription types with defaults by age, Edit, vaccine print, Med bill, live search, alternate phone

**DATABASE CHANGE** — migration `RxFormAndAlternatePhone`: two nullable columns
(`PrescriptionItems.Form` int, `Patients.AlternatePhone` text). Old rows are untouched.

What users see (a clinic's seven requests, Dec 2026):

- **Prescription row (consultation):** the free-text Dose box is replaced by a **Type** list —
  Tablet, Capsule, Syrup / oral drops (ml), Drops, Tube / cream, Sachet, Injection, Vaccine,
  Inhaler, Other. The type comes from the medicine (its name — *Syp…*, *…cream*, vaccine names —
  then its dispensing unit), else the age (syrup under 12, tablet otherwise). **Morning / Noon /
  Night offer what the type needs** (tablet ¼…2, syrup 0.3…15 ml, drops / puffs by count, tube
  Apply) and are **filled in by age**: syrup 1 / 2 / 2.5 / 5 / 7.5 / 10 ml (under 6 m / 1 y / 3 / 6 /
  12 / older), tablet ½ under 12 else 1, morning and night. Days start at 3 (then the last line's),
  with a 1–30 list; **Qty is worked out** (tablets for the course; syrup bottles from the pack's
  ml when known, else 1; one tube / inhaler / drops; 1 vaccine) and stays editable. **Dose** is
  filled in from the boxes (`1 tab`, `5 ml`, `Apply`), editable. Instructions offer the usual
  phrases. Most lines: pick a medicine, press Add.
- **Edit** beside every prescription line puts it back in the row; **Update** writes it in place.
- **Vaccine lines print without Frequency, Days and Qty**; a slip of vaccines only has just
  Medicine and Dose columns.
- **OPD queue, completed tokens:** **Edit Rx** (opens the consultation; the token stays
  Completed) and **Med bill** (reprints the latest pharmacy bill raised against the token, with
  WhatsApp beside it) — the same small buttons as the others.
- **OPD tiles:** buttons no longer squeezed into two fixed rows (which cut "Back to waiting" to
  "Back to …" and "Receipt" to "Rec…"): each shows its full label and they wrap onto another row
  as needed. Every tile button has a tooltip saying what it does. The patient's name comes first
  with the token on the right; age · time · doctor runs end to end beneath; the fee badge sits at
  the right of the status line. **Back to waiting** moved off the tile into the
  consultation, beside Close (refused while there are unsaved changes).
- **Fix:** a consultation that already had medicines counted as "changed" the moment it opened (the
  baseline was taken before the saved prescription loaded), so Close asked "leave and lose them?"
  with nothing typed. The baseline is now taken after the whole load.
- **Search as you type** in Book visit (250 ms) and on Patients (300 ms). Enter still works; in
  Book visit only Enter / + New patient opens the new-patient form.
- **Alternate phone** on the patient form and the quick new-patient form; shown as *Alt* in the
  register and on Reminders. It is not searched (the main phone stays the key).

Rules:

- Saved notation: the same amount at every time → Dose `5 ml`, Frequency `1-0-1` (which
  times); different amounts → Dose `ml`, Frequency `2.5-0-5` (the amounts). A vaccine: Dose
  `1 dose`, no frequency, days 0. Edit reads this back (`readSlots`); an older line written
  `BD` / `SOS` opens with defaults and says so.
- `PrescriptionDocument.GivenOnce(item)` = `Form == Vaccine`; lines with no Form print as before.

Endpoints: `GET /api/pharmacy/visit-bills?date=` (completed bills against the day's visits:
visitId, saleId, billNo, netAmount). Changed: `POST /api/visits/{id}/consultation` lines take
`form`; `POST /api/patients` takes `alternatePhone`; reminder rows carry `patientAlternatePhone`.

Files: `frontend/src/clinical/rxForms.ts` (types, options, defaults, quantity, notation),
`pages/ConsultationPage.tsx`, `pages/OpdQueuePage.tsx`, `opd/BookVisitDialog.tsx`,
`opd/PatientEditorDialog.tsx`, `pages/PatientsPage.tsx`, `pages/RemindersPage.tsx`;
`Core/Enums.cs` (`RxForm`), `Printing/PrescriptionDocument.cs`, `Data/PharmacyService.cs`
(`GetVisitBillsAsync`), `Data/AppointmentsService.cs`. Tests: `OpdPrescriptionAndPatientTests`.
Load probe: the queue's med-bill lookup added (`dev/loadtest/probe.mjs`).

### Desktop → online tools: reload a clinic from its desktop file; onboard a paper register

No application change and no migration. Developer tools in `dev/desktop-import/` (README there).

- `build-reload-sql.mjs`: turns a desktop `ShivayaanHMS.db` into one psql script that replaces
  the clinic's patients, visits, bills, medicines, batches and stock entries online with the
  desktop's (ids kept, counters never lowered, doctors/users/settings/online-only medicines kept).
  It refuses and changes nothing if the clinic has data online the file lacks: other numbers,
  same number for another person/day/amount, other stock, or any other module's rows pointing at
  them (found from the foreign keys). It verifies every desktop row at the end; `-v dryrun=1` rolls back. `--diagnose` writes a read-only
  script listing what blocks it; `-v discard=<numbers>` lets named trial entries go (audit-logged as
  module "Migration"). Desktop ids are kept unless another clinic holds them (then remapped).
- `build-register-sql.mjs`: an Excel register (date, name, age, phone) becomes patients: one per
  phone + name, skipping ones the clinic already has, age carried forward to today, numbers from
  the clinic's counter, and a CSV report of doubtful rows. No visits.
- First use: Twinkle (desktop data to 12 Dec 2026 and the paper register). Rehearsed on localdev,
  where stock, sales and fee totals matched the desktop exactly and a repeat run of each was safe.

### An abnormal result prints its value in the Result column, like every other result

No database change.

On the lab report, an abnormal line used to move its value into the **Abnormal** column and leave
**Result** empty. Reading down Result — the column a clinician scans — gave a blank at exactly the
rows that mattered: on a real report, the cholesterol, vitamin D and apolipoprotein rows were the
gaps. Found while replaying a reference lab's report through the module.

- The value is now always in **Result**, abnormal or not. It is still bold and red when abnormal;
  that is what marks it, not which column it sits in.
- The third column now carries the mark alone (`H`, `L`, `A`) and is headed **Flag**, matching the
  result-entry screen and the legend already at the foot of the report.
- The rule is `LabReportDocument.Columns(line)` so it is pinned by a test rather than living
  inside the table-rendering lambda.
- Files: `Printing/LabReportDocument.cs`, `tests/LabReportDocumentTests.cs`.

### A lab test the lab could not report is cancelled with a reason, and the report says so

**DATABASE CHANGE** — migration `LabTestCancellation` adds `CancelledOn`, `CancelledBy` and
`CancelReason` to `LabOrderReports` (three nullable columns; nothing is rewritten).

Found by running a real 28-page reference-lab report through the module. Eight of its thirty
tests were "Cancelled in Lab" — a haemolysed sample, a failed run — and we had nowhere to put
that. The ordered tests with no results were simply left off the printed report, so a patient
holding the receipt could not account for five of the tests they had paid for.

- **Cancel test** on each panel in the lab's result-entry screen, while the order is not yet
  verified. `ReasonDialog` as everywhere else: the reason is required, and the server refuses a
  blank one.
- The ordered line is **kept, not deleted** — that is the point. It prints in a new
  **NOT REPORTED** block at the foot of the report, with the reason the lab gave, under the
  heading "Why it was not reported".
- **Money rule:** a test the lab did not run is not billed for. Its `Amount` comes off the
  order's `TotalAmount`, and `FinalAmount` is recomputed as `Total - Discount - Concession`;
  discount and concession stay as they were sold. The screen reports what came off. This is the
  same rule the Dentist screen already applies when it cancels a case's pending tests.
- **Audit:** `AuditLog.Cancelled(..., "Pathology Lab", "Lab test cancelled", ...)` in the same
  save, logging the amount that actually came off and referencing `LAB00001 · <test>`. Visible in
  Reports → Cancellations.
- **Refused** when: the reason is blank; the test already has results (clear them first); the
  test is already cancelled; the order is Verified or Completed (its report has been released);
  the order came from the Dentist screen (the dentist cancels it on the case).
- **New rule on verification:** an order is no longer verified while a test has neither results
  nor a cancellation — `"Enter results for X, or cancel it with a reason, before verifying this
  order."` Nothing may be left unaccounted for on a released report. This is a behaviour change:
  a part-run order that used to verify now names what is missing.
- New endpoint: `POST api/lab/orders/{id}/reports/{orderReportId}/cancel` → the amount that came
  off, or `400` with the sentence above.
- Files: `Core/Entities.cs` (`LabOrderReport`), `Data/PathologyLabService.cs`
  (`CancelOrderReportAsync`, the verify guard), `Api/Controllers/PathologyLabController.cs`,
  `Printing/LabReportDocument.cs` (`NotReported`, `LabReportOmission`),
  `frontend/src/pages/PathologyLabPage.tsx`, `frontend/src/api/types.ts`,
  `frontend/src/index.css` (`.sub-head`), `tests/LabTestCancellationTests.cs`,
  `tests/LabReportDocumentTests.cs`.

### Lab catalogue: cardiac-risk ratios, apolipoproteins and the red-cell indices a real report carries

No database change (seed data and `deploy/sql/lab-catalogue.sql` only).

The catalogue was checked line by line against a 28-page report from a national reference lab.
Almost everything on it was already here; these were the genuine gaps. **164 analytes with
reference ranges, 88 reports** (was 149 / 82).

- **Hematology:** `RDW-SD` (39-46 fL), `Mentzer Index` (< 13) and the five **absolute**
  differential counts (neutrophil, lymphocyte, monocyte, eosinophil, basophil). Added to the
  `Cbc` analyte list, so every CBC-based report carries them.
- **Lipids / cardiac risk:** `Triglyceride/HDL Ratio` (< 3.12) and `HDL/LDL Ratio` (> 0.40) join
  the Lipid Profile; `Lipoprotein (a) [Lp(a)]` (< 30), `Apolipoprotein A1`, `Apolipoprotein B`
  (both sex-banded) and `Apolipoprotein B/A1 Ratio` (< 0.9).
- **Serology:** `hs-CRP` (< 3 mg/L) and `Anti-CCP (ACCP)` (< 20 U/mL) — distinct from the
  existing CRP and RA Factor, not replacements.
- **New reports:** Iron Deficiency Profile (1400), hs-CRP (700), Anti-CCP (ACCP) (1400),
  Lipoprotein (a) [Lp(a)] (1200), Apolipoprotein Profile (1300).
- Regenerate the SQL with `$env:SIVAYAANHMS_WRITE_LAB_SQL='1'` then
  `.\dev\Run-Tests.ps1 -Filter "FullyQualifiedName~LabCatalogue"`; a clinic already live applies
  `deploy/sql/lab-catalogue.sql`, which is idempotent.
- Files: `Data/PathologyLabSeeder.cs`, `deploy/sql/lab-catalogue.sql`,
  `docs/PARITY_PATHOLOGY_LAB.md` (the "does not seed reference ranges" paragraph was stale —
  ranges have been seeded for some time, and the Low/High flag works).

### Patient phone printed on the OPD fee receipt and the pharmacy bill

No database change.

- **OPD fee receipt:** still two rows of four. Visit and Token No are now one cell,
  **Visit / Token No** (`New – A-14`), which frees a cell for **Phone**. Across: Receipt No ·
  Date & time · Visit / Token No · Doctor; then Patient · Age / Sex · Phone · Reg. No (the
  doctor's name and registration share the right-hand column). No phone on record → `—`.
- **Pharmacy bill:** Date and Time are one cell, **Date & time**, beside Bill No and D.L. No;
  the second row is Patient · **Phone** · Doctor. The phone comes from the linked patient
  record, so walk-ins (name only) leave it blank. The bill is no longer than before.
- Rule: a ten-digit number prints 5 + 5 (`98480 12345`); anything else prints as typed
  (`PhoneText.Format`, `Printing/PhoneText.cs`).
- `PharmacyService.GetSaleAsync(id, withPatient)` loads the patient for printing only; the
  `GET api/pharmacy/sales/{id}` response is unchanged.
- Files: `Printing/FeeReceiptDocument.cs`, `Printing/PharmacyInvoiceDocument.cs`,
  `Printing/PhoneText.cs`, `Api/Documents/ClinicDocuments.cs`; tests in
  `PharmacyInvoiceDocumentTests` and `ClinicalDocumentTests`.

### Shared masters, phase 1: supplier import formats kept once for every clinic

**DATABASE CHANGE — migration `SharedImportProfiles` (data only).** Run the package's
`apply-pending-migrations.sql` (backup first) before starting the new API. Each clinic's copy
of the two supplier formats becomes one shared set; the copies are removed (nothing refers to
them by id).

- New: **shared masters** — lists kept once, not copied into each clinic
  (docs/SHARED_MASTERS.md). A shared row belongs to no clinic (`SharedMasters.Owner`); every
  clinic reads it beside its own rows; only the platform's maintenance context
  (`PlatformTenantContext`) may add, change or delete one — a clinic, or a request with no
  clinic, gets "This is part of the shared master list kept by Sivayaan..." on save.
- **Supplier import formats** are the first: maintained in the platform console, new tab
  **Shared masters** (`PlatformMastersPanel.tsx`) — add a format for a new supplier, correct
  one, switch one off. Clinics' Import a bill lists only formats switched on.
- New endpoints (PlatformAdmin only): `GET/POST api/platform/masters/import-profiles`.
- A new clinic no longer gets its own copy; `ImportProfileSeeder` makes the shared set exist.
- Files: `Core/SharedMasters.cs`, `Data/SharedMasterService.cs`, `Data/AppDbContext.cs`
  (filter + guard), `Data/ICurrentTenantContext.cs`, `Api/Controllers/PlatformMastersController.cs`,
  `Migrations/20261211173924_SharedImportProfiles.cs`; tests `SharedMasterTests` (6).
- Next phases: vaccine schedule, medicine master, lab/diagnostic/dental masters.

### Ready for 50+ clinics on one server: indexes, pool cap, faster search, load test

**DATABASE CHANGE — migration `ScaleIndexes`.** Run the package's
`apply-pending-migrations.sql` (backup first) before starting the new API. It makes 38
indexes start with the clinic, adds the generated column `Patients.PhoneDigitsReversed` (filled for every patient
while migrating) and creates the `pg_trgm` and `btree_gin` extensions plus trigram search
indexes. If the server will not allow an extension, the migration still succeeds and prints a
notice; search then works, only slower (docs/PERFORMANCE.md § pg_trgm).

What users see: nothing new on screen. The dashboard no longer fails when many people open
it at once, and search stays quick as clinics grow. **Reports now cover at most a year**
(366 days, so a leap financial year fits). A longer range says "Choose a range of a year or
less (366 days at most) - run longer periods a year at a time."

- **Connection pool capped even with a full connection string.** `Database:MaxPoolSize`
  (50) was ignored when `Database:ConnectionString` was set, so the API could open 100
  connections, all of a default PostgreSQL server's, and a burst made the server refuse
  connections ("remaining connection slots are reserved"). Now applied unless the string
  sets its own pool size; the same for command timeout and application name
  (`DatabaseOptions`).
- **The dashboard runs its 13 queries at most 3 at a time** (`DashboardParallelism`),
  not all at once. Before: 40 dashboards opened together, 2 failed and the rest took up to 2.1 s.
- **Every index on a clinic table now starts with the clinic**: 18 date indexes (visits,
  bills, appointments, admissions, IP charges and payments, dental payments, lab orders, audit
  log...) and 15 name / status / invoice-number indexes (medicines, every master, admissions,
  dental lab work). A medicine search for "para" walked a name index across all clinics and
  threw away 62,557 other clinics' rows to find 50. The test
  `Clinic_table_indexes_start_with_the_clinic_or_a_link` fails on a new one.
- **Patient and medicine "anywhere in the name" search uses trigram (GIN) indexes led by the
  clinic** (`btree_gin`), not a scan of the table.
- **Phone search is an index lookup.** It used to load every patient of the clinic and
  compare digits in C#. The database now keeps each number's digits backwards
  (`PhoneDigitsReversed`), so "ends with what was typed" is a "starts with" on an index; the
  match rules are unchanged (the last digits either way, so a landline without its code still
  matches).
- **Settings are cached per clinic for 30 seconds** (`SettingsCache`) and forgotten the
  moment any setting is saved through `AppDbContext`. They were read from the database
  several times on every request.
- **Reports read only what they show.** Collections and the dashboard no longer load bill
  lines (`GetSalesAsync(..., withItems: false)`); the day book counts each bill's lines in the
  database (`GetSaleLineCountsAsync`) instead of reading a month's thousands of lines; the
  collections summary (totals only) no longer reads every patient for names it doesn't show.
- **New `dev\Run-LoadTest.ps1`** (and `-Quick`): a throwaway `sivayaanhms_loadtest` database, a
  Release API on :5131, 50 clinics filled with a year of data each, then 150 people on the busy
  screens. It fails on any error or a screen's p95 over 800 ms. `dev\loadtest\seed.sql`,
  `dev\loadtest\probe.mjs`. Full run (1M patients, 2.2M bill lines):
  280 requests/s, 0 errors; p95 under 60 ms for the queue, searches and dashboard, 607 ms
  for a month day book. Before: 97 requests/s, phone search p95 6.6 s (docs/PERFORMANCE.md).
- `Start-DevApi.ps1` takes `-Database` (must end `_localdev` / `_loadtest` / `_test`), `-Port`
  and `-Release`, and always runs with messaging (SivaCom) off. `Run-Tests.ps1` now prints
  each failing test's message and line.
- New rules: CLAUDE.md "Many clinics on one server"; full guide with PostgreSQL tuning per VM
  size, the connection formula and the growth path in `docs/PERFORMANCE.md`.
- Files: `Data/DatabaseOptions.cs`, `Data/AppDbContext.cs`, `Data/SettingsCache.cs`,
  `Data/SettingsService.cs`, `Data/OpdService.cs`, `Data/PharmacyService.cs`,
  `Api/Controllers/DashboardController.cs`, `Api/Controllers/ReportRangeLimitAttribute.cs`,
  `Migrations/20261211161809_ScaleIndexes.cs`; tests `ScaleTests` (13).

### Every doctor speciality in the master

**DATABASE CHANGE — migration `MoreSpecialities` (data only).** Run the package's
`apply-pending-migrations.sql` (backup first) before starting the new API.

- The speciality master goes from 12 to 57 built-in specialities: the 12 as before,
  then 45 more A–Z — Anesthesiology, Audiology & Speech Therapy, Ayurveda, Cardiothoracic & Vascular Surgery, Clinical Psychology, Critical Care Medicine, Diabetology, Dietetics & Nutrition, Emergency Medicine, Endocrinology, Endodontics, Family Medicine, Gastroenterology, Geriatrics, Hematology, Hepatology, Homeopathy, Infectious Diseases, Internal Medicine, Medical Oncology, Neonatology, Nephrology, Neurosurgery, Nuclear Medicine, Optometry, Oral & Maxillofacial Surgery, Orthodontics, Pain Medicine, Pathology, Pediatric Dentistry, Pediatric Surgery, Periodontics, Physical Medicine & Rehabilitation, Plastic & Reconstructive Surgery, Prosthodontics, Psychiatry, Pulmonology, Radiation Oncology, Radiology, Reproductive Medicine & IVF, Rheumatology, Sports Medicine, Surgical Gastroenterology, Surgical Oncology and Urology.
- Existing clinics get them from the migration; new clinics from `SpecialitySeeder` at signup.
  Both skip a code the clinic already has **and a name it already has** (case-insensitive —
  e.g. its own "Psychiatry"), and put the new ones **after** everything the clinic has, so its
  own order is kept. A clinic switches off the ones it does not need.
- Files: `Core/Specialities.cs` (`SpecialityCodes.BuiltIn`), `Data/SpecialitySeeder.cs`,
  `Migrations/20261211155600_MoreSpecialities.cs`; tests `MoreSpecialitiesTests`.
- Test fixtures must not use a built-in name as a clinic's own speciality (the custom-code
  test now uses "Sleep Medicine").

### OPD queue tiles: smaller, buttons in two rows, Rx as a button, WhatsApp as an icon

**No migration.** Frontend only.

- **Rx** and Slip / Receipt are drawn like the other buttons, not as plain text.
- **WhatsApp on a tile is a green WhatsApp mark** (`IconWhatsApp` in `shell/icons.tsx`) beside the
  button that prints the same paper — `[Receipt][mark]`, `[Rx][mark]` — the pair sharing one cell
  (`.with-wa`). Its name ("WhatsApp Rx" / "WhatsApp receipt") is the tooltip and accessible name.
  `WhatsAppSendButton` gained `iconOnly` and `onResult`; on a tile the sent / failed answer shows
  as one line under the tile's buttons. The table view keeps the labelled buttons.
- A tile's buttons always sit in **two even rows**: `--cols` = half the cells it shows, set by
  `OpdQueuePage` (`actions(visit, true)`); a WhatsApp mark shows only when WhatsApp sends that
  document (`useSettings().whatsApp`). Labels that don't fit end in an ellipsis.
- Smaller tiles: min width 228px (was 268), less padding and gap, 24px buttons; status and
  complaint share one line (`.tile-meta`); the age · time · doctor line stays on one line with
  the whole line as a tooltip. On a 1440px screen four waiting tiles show where two did.
- Touch screens keep their larger buttons (the coarse-pointer rule).

### The blank prescription slip: header, vitals and blank space only

**No migration.** Backend only.

At the clinic's request the slip printed before the consultation is now just:
- the letterhead and identity grid (unchanged);
- the **vitals down the left in this order: Weight, Height, BP, Pulse, SpO₂, Temp** — the value
  when the desk or a nurse took it, otherwise empty to write in (no ruled slot);
- **Rx** down the right with plain **blank space** under it — no ruled lines anywhere.

Chief complaints, past history, local examination, provisional diagnosis and investigations
are gone from the blank slip. The vitals line on a recorded prescription uses the same order
(Pulse instead of HR). "No medicines prescribed." keeps blank space under it, also unruled.
Files: `Printing/PrescriptionDocument.cs` (`AddBlankBody`, `Vitals`, `VitalFields`,
`WritingSpace`); test `Blank_slip_carries_the_vitals_already_taken_and_still_fits_one_page`.

### The prescription slip prints before the consultation, to be written on by hand

**No migration.** Backend + frontend.

A hospital asked to print the slip BEFORE the consultation and write on it
during - the doctor carries paper into the room, not a screen.

- **The "no prescription yet" refusal is gone.** `ClinicDocuments` threw
  `Token ... has no prescription yet.` when a visit had no medicines and no
  investigations, which the API turned into a 400. That one check was behind
  both complaints: the **Rx** button on the OPD queue card, and **Save & Print**
  (F8) in the consultation. Neither waits for the fee or for the consultation -
  the Rx button never had a condition on it, it just could not succeed.
- **An empty slip is now a form, not a sentence.** Printed before anything is
  recorded, it lays out after the OPD assessment forms the hospitals gave us:
  *Chief Complaints & Present Illness* across the top, the examination fields
  down the left (BP, Pulse, Temp, SpO₂, Weight, Height, then Past History, Local
  Examination, Provisional Diagnosis), **Rx** down the right, and
  *Investigations* across the foot - all ruled to write on.
- **The letterhead and identity grid above it are untouched**, deliberately: the
  written slip and the printed one are the same document above the rule, which
  is what lets a clinic file them together.
- Anything the desk already took is printed in its field rather than left blank,
  so a nurse's blood pressure is not written out twice. The complaint taken at
  booking prints above the complaint lines.
- A recorded consultation that prescribed nothing is unchanged in meaning: it
  still says "No medicines prescribed.", and now gets five lines under it so a
  drug can be added by hand.
- **The slip must fit one page** - a second sheet with four lines on it is not
  what was asked for. Tests assert the page count, and a page counter test
  proves the counter can see more than one page, so the assertion is not vacuous.
- Files: `SivayaanHMS.Printing/PrescriptionDocument.cs` (`IsBlankSlip`,
  `AddBlankBody`, `VitalFields`, `WritingLines`, `AddFooter`),
  `SivayaanHMS.Api/Documents/ClinicDocuments.cs` (guard removed),
  `pages/OpdQueuePage.tsx` (what the Rx button says it does),
  `tests/BlankPrescriptionSlipTests.cs` (new - a waiting, unpaid token with
  nothing recorded renders a PDF; a missing visit is still not found),
  `tests/ClinicalDocumentTests.cs`.

### The menu has a scrollbar again, and scrolls to the report you are reading

**No migration.** Frontend only.

- The nav hid its scrollbar outright (`scrollbar-width: none`). That was fine
  for seventeen icons and wrong for a list: with the report groups open the
  menu is taller than a laptop screen, so there was nothing to drag and nothing
  to say the menu continued below Settings. It is now a thin one in the rail's
  own colours, with a **visible track** - the complaint was that there was no
  scrollbar to find, and a transparent channel does not answer that - and
  `scrollbar-gutter: stable` so the labels do not shift when it appears.
- The menu now **scrolls the report being read into view** when it changes
  (`block: 'nearest'`, so a report already on screen does not make it jump).
  Deep-linking to `?tab=ip-dues` used to leave the menu at the top with the
  marked report below the fold.
- Files: `index.css` (`.shell-nav nav` scrollbar rules),
  `layout/AppShell.tsx` (`activeReportRef`).

### Every report group in the menu opens and shuts on its own

**No migration.** Frontend only.

- Each group under **Reports** now carries its own `+` / `−` and the number of
  reports in it, so a shut group still says what it holds. Above them,
  **"n of m shown"** and one **Expand all** / **Collapse all**.
- A shut group holding the report being read keeps a **blue dot**, so collapsing
  never loses your place.
- **What opens by default**, until this person opens or shuts one themselves:
  a clinic with **four groups or fewer** gets all of them open - collapsing
  fourteen reports is an extra click for nothing - and a clinic with more gets
  only the group holding the report on screen. Derived while rendering rather
  than seeded into state, so before a preference exists it follows the report
  being read, and it costs no effect.
- The choice is stored per person per machine as `sivayaanhms:nav-report-groups`
  (`{"money":true,…}`). Unreadable JSON there falls back to the default rather
  than taking the menu down.
- Files: `layout/AppShell.tsx` (`defaultOpenGroups`, `readOpenGroups`),
  `index.css` (`.nav-group` is now a button, plus `.nav-count`, `.nav-here`,
  `.nav-tally`).

### The Reports screen: no tab strip, the report's own name, and figures that belong to it

**No migration.** Frontend only.

- **The twenty-four-tab strip is gone.** It wrapped onto four rows in an order
  nobody could predict. The reports are now in the main menu under **Reports**
  (previous entry) and behind **Choose report** on the screen, for whoever keeps
  the menu collapsed to icons. The picker lists each report with a line about
  what it is for, and filters on both - *inspector* finds the Schedule H1
  register, *stock* finds both stock reports.
- **The report's own name is the heading**, with its group above it
  (`Reports > Money`). All twenty-four were headed "Reports", so every printout
  and screenshot looked alike.
- **Money rule, visible**: the four pharmacy cards (sales, cash, UPI, card) are
  drawn over the **Day book** and the **GST summary** only, and only when the
  Pharmacy module is on. They used to sit over every report, so a clinic reading
  Dental dues saw "Pharmacy sales ₹0.00" above it and a clinic with no pharmacy
  saw four cards of zeroes it could never fill. The day-book summary is no
  longer even fetched for the reports that do not show it.
- `reports/catalogue.ts` is now the **single list**: the menu and the screen
  read the same groups, ids, kinds and endpoint overrides, so a report can no
  longer exist in one and 404 in the other. `ReportsPage`'s three tab arrays are
  gone. The order within it is still fixed, and the three reports with no export
  of their own still hold their place with kind `None`.
- Deliberate divergences from the desktop are recorded in
  `docs/PARITY_REPORTS.md` under "Where this screen now departs from the
  desktop, on purpose" (D.1-D.3); items 1.1-1.3 stay ☑.
- Files: `reports/catalogue.ts`, `reports/ReportPicker.tsx` (new),
  `pages/ReportsPage.tsx`, `index.css` (`.crumbs`, `.report-picker`,
  `.report-group`, `.report-choice`), `docs/USER_GUIDE.md` §13.

### The report list moved into the main menu, under Reports

**No migration.** Frontend only.

- **Reports** in the left menu is now the one entry with something under it: a `+` beside it
  opens the clinic's reports, grouped by the module that owns them (Money, Clinic, Pharmacy,
  Diagnostics, Dentist, In-patients). The link itself still opens the screen. (Groups started
  as plain headings; the entry below gave each one a `+` of its own.)
- Open or shut is remembered per person per machine (`sivayaanhms:nav-reports`), like the menu
  width and the theme, because the pharmacist and the dentist want different menus out of one
  clinic. It starts shut, so nobody's first sign-in buries Masters and Settings.
- Only drawn while the menu shows names. In the icon rail there is no room for a list, and
  Reports stays a plain icon.
- **Module rule**: a module that is off takes its whole group away - heading and reports
  together - from the same settings the screen links already read. A group with no reports is
  never shown, so Pathology Lab, Pediatrics and Gynecology have no heading until they have
  reports of their own.
- **The Reports screen now reads its tab from the URL** instead of copying `?tab=` into state
  once. Picking a report in the menu changes the screen while it is already open, which the old
  seeded state ignored; the screen's own tabs now write `?tab=` back (replacing, not pushing),
  so the menu's highlight and the screen can never disagree.
- Files: `reports/catalogue.ts` (new - the groups, and which setting gates each),
  `layout/AppShell.tsx`, `pages/ReportsPage.tsx`, `index.css` (`.nav-branch`, `.nav-twisty`,
  `.nav-group`, `.nav-report`).
- The ids in `reports/catalogue.ts` must match the tab ids in `ReportsPage` until that screen
  reads the catalogue too - that is the next step, with the screen's own twenty-four-tab strip.

### Skipping a vaccine reminder asks why, and is audited

**No migration** — the reason goes to the existing `AuditLog` table.

- **Reminders → Skip overdue** now opens the normal `ReasonDialog` instead of a browser
  `window.confirm`. The reason is **required**, and each dose skipped writes an `AuditEntry`
  (module `Reminders`, action `Vaccine reminder skipped`, amount `0`, reference *Dose due
  &lt;date&gt;*), visible in **Reports → Cancellations** with who did it and why.
- Taking a dose off the call list is irreversible and clinical, so the cancellation rule in
  CLAUDE.md applies to it — the rule is about irreversibility, not only money.
- A dose **not yet due** still cannot be skipped; a blank reason is refused by the server as
  well as the dialog.
- Why it changed: a native `confirm()` is suppressed by automated browsers, so the guarded
  skip silently did nothing when driven — it could not be verified end to end. CLAUDE.md now
  forbids `window.confirm` / `alert` / `prompt` outright.
- Endpoint: `POST /api/appointments/reminders/skip` gains `reason` on `SkipReminderRequest`.
- Files: `AppointmentsService.SkipReminderAsync`, `AppointmentsController`,
  `pages/RemindersPage.tsx`, `shell/ReasonDialog.tsx` (unchanged, reused),
  `tests/VaccineReminderWindowTests.cs`.
- Also documented here for the first time (they shipped in `2a63665`, before the docs rule):
  vaccinations are chased only from the patient's **registration date**; overdue rows are red
  and upcoming rows green. See `docs/PARITY_APPOINTMENTS.md` §7.13–7.16 and the User Guide's
  Reminders section.

### Local dev points at the local database again

- `.claude/launch.json`'s **api** entry ran `dotnet run` directly, which takes its connection
  string from `appsettings.Local.json` — the clinic database `sivayaanhms`. It now runs
  `dev\Start-DevApi.ps1`, which targets `sivayaanhms_localdev`, creates it if missing and keeps
  a stable JWT key so a restart does not sign everyone out. See CLAUDE.md, "Never point local
  dev or tests at a clinic's real database".

### User guide brought up to date (docs/USER_GUIDE.md + PDF)
- Section 18 Dentist rewritten for the current screen: medical alerts with recent lab values,
  Cases (several procedures, Others, teeth picker), Chart, Plans, Treatment, Payments, X-rays,
  Lab tests, Dental lab work, cancelling with tests, the case sheet. The old annotated Dentist
  pictures showed the previous layout and were dropped.
- Side menu (collapse, Ctrl+B); Clear/Cancel on every form; OPD tokens per doctor (`DRAK-1`), the
  tile buttons as they are now, one consultation per doctor, cancel needs a reason; pharmacy
  counter search list with prices, batch question and F10, the bill-line window, Bill saved;
  Reports tab list (Collections, Concessions, Cancellations, IP and Dental tabs); appointment
  check-in as a dental sitting; Pathology "Requested by doctors";
  troubleshooting for "Failed to load module script"; tasks V and W.
- `dev\Build-UserGuide.ps1` rebuilds `docs/USER_GUIDE.pdf` (Markdown → HTML with
  `dev/userguide/md2html.js`, then Edge headless to A4 PDF). Run it whenever the guide changes.

### Fix: "Expected a JavaScript module script but the server responded with text/html"
- Cause 1 — packages: Windows PowerShell 5.1's `Compress-Archive` wrote zip entries as
  `assets\x.js`. Cloudflare Pages and non-Windows unzip tools treat that as a file *named*
  `assets\x.js`, so `/assets/x.js` is missing and the SPA fallback (`_redirects`) answers with
  index.html. `Build-Package.ps1` now zips through `New-Zip` (`dev/_common.ps1`) with
  forward-slash names. **Packages built before this fix have backslash names — don't upload them
  to Pages as a zip.**
- Cause 2 — open tabs after a deploy: a tab loaded before the deploy asks for old hashed screen
  files that no longer exist. `main.tsx` listens for `vite:preloadError` and reloads once
  (guarded for 30 s by `sessionStorage` so a truly missing file can't loop).
- Verified on a production build: removing a screen's chunk and opening it reloads the tab once,
  and the reloaded page works once the file is there.

### Developer scripts and shared notes
- `dev\` scripts replace hand-typed commands: `Start-DevApi`, `Run-Tests`, `Check-Frontend`,
  `Commit-Push` (with secret scan), `Build-Package` (writes VERSION.txt with the commits and new
  migrations since the last package). See `dev/README.md`.
- `CLAUDE.md` at the root: conventions, rules, scripts, definition of done. Loaded automatically
  by Claude Code for anyone working in this repo.
- This changelog.

---

## eb75a1d — 2026-12-09 — Dental lab tests through Pathology; every cancellation needs a reason and is audited

**Migrations: `20261209093745_DentalLabTests`, `20261209101752_CancellationAudit`.**

### Lab tests ordered from the Dentist screen (needs Pathology Lab switched on)
- Dentist → **Lab tests** tab (count of new results on the tab). "Order tests": choose the open
  case to bill on and the requesting doctor, add tests as **rows** (Add a test / Or a panel —
  panels are lab packages from Masters with their package price), note for the lab, Send to lab.
- The charge is a line on the **dental case** ("Lab tests LAB00003: …"), paid on the dental bill.
  The order is a normal `LabOrder` with `DentalCaseId`, `DentalChargeLineId`,
  `RequestedByDoctorId`, `ResultsSeenOn`.
- Pathology Lab screen: **"Requested by doctors"** card (orders with a requesting doctor still
  Ordered / SampleCollected / ResultEntered); the lab collects, enters and verifies as usual.
  Orders on a dental case show "On dental case" and **cannot be edited at the lab counter**.
- Results reach the dentist **only once Verified/Completed**; earlier the list shows status only.
  Out-of-range values in red; Print uses `/api/print/lab-report/{id}`. Opening the tab marks
  results seen.
- Medical alerts strip: "Recent lab:" — flagged key values from the last 90 days (INR, sugar,
  Hb, platelets, clotting first), and reminders: diabetic with no sugar test in 30 days; on blood
  thinners / bleeding disorder with no INR/clotting test in 7 days (`dental/labTests.ts`).
- Money rule: these orders are **excluded from Collections takings and dashboard activity**
  (the money is counted once, on the dental case). The lab receipt says "CHARGED TO DENTAL CASE".
- Cancel lab tests: only while **Ordered** (before sampling); the charge line comes off the case;
  the case must be open.
- Dental case sheet PDF prints a "Lab tests" table (verified results with flag and range).
- New report: Reports → Dental → **Lab tests by doctor** (`ReportKind.DentalLabTests`).
- The "Dental lab work" tab (crowns etc. sent to outside labs) is unchanged, renamed from "Lab".

### Cancelling a case / taking a procedure off with tests ordered
- `CancelWithTestsDialog` warns and lists the orders. Cancelling a **case** always cancels its
  unsampled tests (a cancelled case takes no payments); taking a **procedure** off offers a
  checkbox (off by default). Tests already sampled stay, with their charge, and the dialog says so.
- `/api/dentist/cases/{id}/status` returns `{ labTestsCancelled }`.

### Every cancellation needs a reason, and is audited
- Required reason (server refuses blank: "Say why …") and an `AuditEntry` for: appointments,
  OPD tokens, IP admissions, IP bills, dental cases, procedures taken off a case, dental lab
  tests, dental lab work.
- `AuditEntry` (table `AuditLog`): At, By (signed-in user), Module, Action, RecordId, Reference,
  PatientId, PatientName, Amount (taken off), Reason. `Data/AuditLog.cs` has `RequireReason`,
  `Cancelled(...)` and `AuditService.GetAsync(from, to)`.
- Dental case keeps `CancelReason` + `CancelledOn` (shown on the case; cleared on reopen — the
  log keeps it). `LabOrder.CancelReason`.
- When a case is cancelled its tests are cancelled **first**, each with its own entry, and the
  case is logged with what is left — nothing counted twice.
- **Reports → Cancellations**: When, Screen, What, Reference, Patient, Amount, Reason, By; totals
  count, amount taken off, count per user; Excel/PDF.
- Screens: `shell/ReasonDialog.tsx` (shared; required reason box) used by the OPD queue, dental
  lab tests, dental lab work; `dental/CancelWithTests.tsx` builds on it.

### API
- `GET  /api/dentist/patients/{patientId}/lab-tests` · `POST /api/dentist/lab-tests`
  `{patientId, caseId, doctorId?, reportIds[], packageId?, remarks}` ·
  `POST /api/dentist/patients/{patientId}/lab-tests/seen` ·
  `POST /api/dentist/lab-tests/{id}/cancel {reason}`
- `POST /api/dentist/cases/{id}/status {status, reason?}` (reason required for Cancelled)
- `POST /api/dentist/cases/{id}/procedures/{lineId}/remove {reason, cancelLabTests}` (body, was query)
- `POST /api/dentist/lab-work/{id}/status {status, reason?}`
- `POST /api/visits/{id}/status {status, reason?}` (reason required for Cancelled)
- `GET  /api/lab/orders/requested`
- Reports: `DentalLabTests`, `Cancellations` kinds.

### Files to start from
`Data/DentalRecordsService.cs` (OrderLabTestsAsync, CancelLabTestsAsync, GetLabTestsAsync),
`Data/DentistService.cs` (UpdateCaseStatusAsync, RemoveCaseProcedureAsync,
CancelPendingLabTestsAsync), `Data/AuditLog.cs`, `frontend/src/dental/LabTestsTab.tsx`,
`dental/CancelWithTests.tsx`, `shell/ReasonDialog.tsx`, `pages/PathologyLabPage.tsx`.
Tests: `DentalRecordsTests` (lab tests, cancels, audit, "Nothing_is_cancelled_without_a_reason").

---

## ebfa76f — 2026-12-09 — Collapsible side menu with names; tooth chart drawn as teeth
- Side menu shows names beside icons or collapses to icons (toggle at its foot or Ctrl+B; kept
  per computer; wide screens open, tablets collapsed).
- Tooth chart draws each tooth by type with the condition drawn on it (decay, filling, root
  canal, crown, implant, missing, fracture, to extract, watch) — chart, legend, tooth dialog and
  teeth picker share the drawings. No database change.

## 78c898f — 2026-12-08 — Dentist: several procedures per case, tooth chart, plans, lab work, X-rays; tokens per doctor
**Migrations: `DentalRecords`, `CaseProceduresDoctorTokens`.**
- A case holds several procedures (each with teeth and amount, plus "Others" with a custom
  amount), editable while open. Next sitting books a Dentist appointment.
- Tooth chart (FDI), medical alerts, treatment plans with printed estimate, dental lab work
  tracking, X-ray upload/view with optional charge. Dental reports: dues, sittings due, takings,
  lab work pending.
- A patient with an open dental case checks in as a dental sitting with no fee.
- Token numbers per doctor per day (`DRVL-1`); prefix on the doctor, from initials when empty.
- Patient search keeps the typed text; only a full phone/patient no. picks on its own.

## b9b5b86 — 2026-12-08 — Pharmacy counter: clear MRP, bill lines edited in a popup, prescription loads on choosing the patient
- MRP shown per pack and per unit; bill rows open `BillLineDialog` (qty −/+, Give full N,
  Update/Remove; Delete with 6-second Undo). Prescription lines show "6 prescribed · 4 taken".

## 09d52d0 — 2026-12-08 — Bill saved popup on every bill; counter search picks from a list; one row of Clear/Cancel/Close
- "Bill saved" popup (Pharmacy, Diagnostics, Lab, Pediatrics) with Print/New bill/WhatsApp.
- Medicine search list with full details; Clear/Cancel/Close on one row across dialogs.

## 2a63665 — 2026-12-08 — One consultation per doctor, batch prices before the bill, Clear and Cancel everywhere
**Migration: `ReminderSkip`.**
- A doctor can have only one visit In consultation (enforced in `OpdService`); "Back to waiting".
- Add to bill asks for the batch only when the shelf holds the medicine at more than one price.
- Shared Clear/Cancel component (`shell/ClearAndCancel.tsx`) on 19 dialogs and the main screens.
- Vaccination reminders start from the patient's registration date; overdue doses can be skipped.

## 9b313d6 / 90228e4 — 2026-12-07 — Lint gate to zero; `useLoad`
- Every screen loads through `shell/useLoad.ts`; `lint:ci` is `--max-warnings 0`.
- Hooks/contexts split out so Vite hot-reloads (`auth/AuthContext.ts`, `settings/SettingsContext.ts`).

## 5e7c76b — 2026-12-07 — Tests read the developer's DB login from appsettings.Local.json
- `TestDb.cs`: `SIVAYAANHMS_TEST_PG`, else the API's `appsettings.Local.json` Database section.

## 6a3e4b9 / a57d9b0 — 2026-12-07 — Pharmacy price/batch choice; near-duplicate medicines
**Migration: `MedicineNearKey`.**
- Price on every suggestion, "2 prices" marker, F10 batch chooser. `Product.NearKey` (not unique)
  drives a "resembles an existing medicine" question; Medicines → Possible duplicates + merge.

## 274b9c8 — 2026-12-06 — Collections cards by payment mode across all modules
- `GET /api/reports/collections/summary`; cards Total/Cash/UPI/Card(/Insurance).

## 13bb20a — 2026-12-06 — Installable web app (manifest, icons, offline-only service worker)

## e5bf16a — 2026-12-06 — Pharmacy counter patient box (today's OPD, phone search, walk-ins)
- `GET /api/pharmacy/counter-visits`.

## 565ac42 / dafdae0 — 2026-12-06 — Reminders menu; hms_* WhatsApp templates
No database change.
- One row per patient; follow-ups only from the doctor's date; vaccines by DOB and schedule.

## 9bb1a9d — 2026-12-05 — Entry screens redesign; one field layout; dialog keyboard fix

## 15d31f3 — 2026-12-05 — Concessions on every bill; type scale; case notes printed
**Migrations: `Concessions`, `CaseNotes`.**
- Concession in rupees with required reason on every bill type; limits per bill type in
  Settings (`ConcessionRules`); Reports → Concessions.

## d29aa80 — 2026-12-05 — Reference-lab style lab report; separate lab receipt
- `GET /api/print/lab-receipt/{id}`; signatory in Settings → Clinic.

Earlier: Gynecology, doctor specialities, health packages, WhatsApp, in-patients, OPD validity —
see `git log` and the PARITY docs.
