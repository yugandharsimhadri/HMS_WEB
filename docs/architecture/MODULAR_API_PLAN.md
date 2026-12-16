# Plan: fewer API calls, shared screens, and module-wise APIs

**Status: phases 0–4 are built** (branch `modular-api`, Dec 2026) — see "What was built" just below.
**Phases 5 and 6 are still only a plan**, to be taken up if section 8 gives a reason. Sections 2 to 7
are kept as written on 16 Dec 2026 against commit `37add12`: they are the "before", and the reasons.

## What was built

No table, column or data change. Old endpoints all still answer.

| Screen | Opening it: before → now | Opening it again | Choosing a patient: before → now |
|---|---|---|---|
| Sign-in (once) | 5 → 1, plus the first screen | – | – |
| OPD queue | 4 → 1 | 1 | – |
| Patients | 1 → 1 | 1 | 6 → 1 |
| Appointments | 2 → 1 | 1 | – |
| Reminders | 3 → 2 | 1 | – |
| Diagnostics | 5 → 2 | 1 | 0 |
| Pediatrics | 2 → 2 | 0 | 3 → 1 |
| Gynecology | 0 | 0 | 1 |
| Dentist | 5 → 1 | 0 | 5 → 1 |
| Pathology lab | 4 → 2 | 1 | 1 |
| Consultation | 4 → 2 | 1 | – |
| Pharmacy counter | 3 → 2 | 2 | a prescription: 1 + one per medicine → 3 in all |
| In-patients, Dashboard, Masters, Settings | 1 | 1 | – |
| Medicines, Inventory, Reports | 2 | 2 | – |

`dev\Run-BrowserTests.ps1 -Calls` counts these again and fails above 2 to open or 1 to choose.

| Phase | Where it is |
|---|---|
| 0 | `ScreenCallsWorkflow`; `ScreenEndpointTests` compare every grouped answer with the old ones; `LabRelease` |
| 1 | `Program.cs` (2-hour preflight, compression); `frontend/src/api/store.ts`; `GET /api/patients/{id}`; `products/match`, `allocate-many` |
| 2 | `findPatients` behind every patient box; `useCarriedPatient`; `LabResultsService` and `clinical/LabResults.tsx` |
| 3 | The grouped endpoints listed in `docs/CHANGELOG.md` |
| 4 | `Data/Modules/*`, `ModuleBoundaryTests`, `RuleErrorFilter`, `CounterBillAccess`, `MasterEditorDialog` |

**Decided** (section 11): 1 yes; 2 as recommended; 3 two screens, one module; 4 yes; 5 our own small
store; 6 not yet - ordering tests from every department is still to be done.

**Where it differs from the plan**

- **Own store, not TanStack Query.** About twenty lines were enough, and the library's "clear" stops
  reads that are on their way, which a save from one part of a screen would do to another.
- **Patient searches are not remembered for 30 seconds.** Somebody registered a moment ago would be
  missing from the same search typed again.
- **No new exception type.** `RuleErrorFilter` tells our refusals from the framework's by which
  program raised them, so no service had to change.
- **Static pieces, not interfaces**, in `Data/Modules`. They run inside the caller's transaction, and
  there is one of each; an interface is worth adding on the day a module leaves the program.
- **The pharmacy bill keeps its own opening.** It also sells to walk-ins; the other three share one.
- **The lab panel prints but does not send WhatsApp**; that stays on the lab's screen.
- **The exceptions list is not empty**: 28 lines, each with its reason. The largest is `OpdService`,
  which still keeps the patient register and the doctor list as well as the queue.
- **Built together on one branch**, not one screen per release. The old screens work on the new API,
  so putting back the previous frontend package is still the way back.

The questions it answers:

1. What has to be done to move to module-wise APIs or microservices one day?
2. How do we make fewer API calls and remove duplicate code?
3. How do we have one patient search in every department, and lab reports wherever they are needed?
4. How is all of it done without touching any clinic's records or working process?

---

## 1. The short answer

**Do not split into microservices now.** Tidy the one application into clear modules first. That
gives nearly all the benefit, and it is the first half of the microservice work anyway.

| | Now | Recommended (Phases 0–4) | Module-wise APIs (Phase 5) | True microservices (Phase 6) |
|---|---|---|---|---|
| Programs to deploy | 1 | 1 | 2–4, from the same code | 6 or more |
| Databases | 1 | 1 | 1 | one per module |
| API calls to open a screen and choose a patient | up to 10 | 1–2 | 1–2 | more, unless a gateway joins them |
| Bill + lab order saved together | yes | yes | yes | **no** – needs new machinery |
| Reports across departments | a query | a query | a query | copies of data kept in step |
| Risk to existing records | – | none (no table changes) | none | **high** – data is moved |
| When | – | start here | only if section 8 says so | only if section 8 says so |

Why not microservices now:

- **Speed is not the problem they would solve.** The load test (`docs/PERFORMANCE.md`) ran 50 clinics
  and 150 people on one laptop at 280 requests a second, with everyday screens answering 95% of requests
  within about 60 ms (a month's day book, about 600 ms). The server is quick; the screens ask too many questions.
- **They add calls.** One screen would need answers from several services.
- **The modules share money.** A Diagnostics bill creates a lab order; a dentist's test adds a line to
  a dental case; the IP bill reads four other modules. Today each is one database transaction.
- **They cost people.** Every service needs its own deployment, logs, backup and on-call care.

---

## 2. What we have today (measured)

### The shape

- 1 API, 26 controllers, about 270 endpoints. 1 PostgreSQL database, 79 tables in the model.
- 109 database links (foreign keys). **53 cross a module boundary**: 29 point to patients, doctors
  and the like, **24 join one department to another** (section 7).
- 31 places look a patient up by id with their own copy of the query; 17 do the same for doctors;
  69 places turn a rule message into a "400" by hand.

### Calls each screen makes

Counted in the running application with every module on. (The development build runs every loader
twice; these are the real numbers, halved.)

| Screen | Opening it | After choosing a patient | Notes |
|---|---|---|---|
| OPD queue | 4 | – | visits, pharmacy bills, doctors, clinic |
| Patients | 1 | **6** | one call per kind of record |
| Appointments | 2 | – | |
| Reminders | 3 | – | |
| Diagnostics | **5** | 0 | opening an old bill adds 3–4 |
| Pediatrics | 2 | 3 | |
| Gynecology | 0 | 1 | already the right shape |
| Dentist | **5** | **5** | 10 calls before the first click of work |
| Pathology lab | 4 | 1 | results and package checks follow |
| In-patients | 1 | – | already the right shape |
| Consultation, Admission | 3, 3 | – | read from the code, not counted live |
| Pharmacy counter | 3 | – | loading a prescription: **1 + one per medicine** |
| Medicines / Inventory | 2 / 2 | – | |
| Reports / Dashboard / Masters / Settings | 2 / 1 / 1 / 1 | – | |

Patient search adds one call for each pause in typing.

### Where the waste is

| # | Finding | Where |
|---|---|---|
| 1 | **Nearly every call is really two.** The site and the API are on different addresses, so the browser first asks permission (a "preflight"). The live API does not say how long the permission lasts, so browsers forget it after 5 seconds. Checked on the live API. | `Program.cs`, `AddCors` |
| 2 | **Lists that hardly change are fetched again on every visit.** `/api/doctors` is fetched from 9 places; lab reports (35 KB), packages, procedures and settings on every opening. Nothing is remembered between screens. | all pages |
| 3 | The API does not compress its answers. JSON here shrinks about 5–7 times (35 KB of lab reports becomes 6 KB). Cloudflare may compress the last stretch to the browser; the stretch out of the server is not. | `Program.cs` |
| 4 | Loading a prescription at the pharmacy asks for each medicine one after another. | `PharmacyCounterPage.tsx:519` |
| 5 | There is **no "get one patient" endpoint**. Three screens search by patient number and pick the match out of the results. | `DiagnosticsPage:466`, `PathologyLabPage:187`, `InpatientPage:70` |
| 6 | Answers carry whole database records. A patient search row has 23 fields, with address and allergies, for a list that shows five. | most `GET`s |

### Duplicate code

Copy-paste is low: 4.6% of frontend lines and 1.2% of backend lines sit in repeated blocks. The real
duplication is **the same job done in several ways**:

| Job | How many versions |
|---|---|
| Search for a patient | **5**: `usePatientSearch` (7 screens), `BookVisitDialog`, `CounterPatientBox`, `PatientsPage`, `CommandPalette` |
| Show a patient's lab results | **3**, with different rules (section 4) |
| Make a counter bill (patient, lines, discount, payment, IP charge) | **4**: pharmacy, diagnostics, lab, procedures |
| Package that includes a consultation | 2: diagnostics, lab |
| Master editor window (load, save, remove, errors) | 10 dialogs, each with its own copy of the same frame |
| Procedure list for the dentist | 2 endpoints: `/api/dentist/procedures`, `/api/pediatrics/procedures?department=Dentist` |

### One thing to decide first: unverified lab results

The consultation screen's history shows lab values **as soon as they are typed, before the lab has
verified them, and does not say so** (`ClinicalHistoryService` has no status check). The Dentist screen
hides them until verified, and the lab report refuses to print. A doctor could act on a value the lab
is about to correct. Recommended: one rule everywhere – unverified tests show as "in progress", with no
values. This is a small fix and need not wait for this plan.

---

## 3. One patient search for every department

**Today** seven screens share one control (Appointments, Diagnostics, Pathology lab, Pediatrics,
Gynecology, Dentist, Admit). Four others have their own.

**Target**

- **One search engine** (`usePatientSearch`) behind every box, the pharmacy counter included. The
  counter and Book visit keep their own *look* – today's tokens, walk-ins, "add as new" – and only
  the searching underneath is shared.
- **`GET /api/patients/lookup?term=&take=`** – id, number, name, age, gender, phone. Six fields, not 23.
- **`GET /api/patients/{id}`** – one patient in full, when one is chosen.
- Answers are remembered for about 30 seconds, so going back over the same letters asks nothing.
- **The chosen patient goes with you** (`/dentist?patient=<id>`): from Diagnostics to Pathology lab to
  Dentist without searching again. An id only – never a name or phone in an address.
- Same keys everywhere: F3, arrows, Enter, and "one exact phone or number match is chosen for you".

Keep as they are: the phone-number rules, the search indexes, and the family list behind one number.
The old `GET /api/patients` stays.

### Diagnostics and Pathology together

They already work as one job: billing at Diagnostics puts the tests on the lab's list
(`DiagnosticsLabLink`). Make them **one module in the code, "Investigations"**, with one patient
control and one view of a patient's tests. Keep the **two screens** – the desk takes money, the lab
enters results – and keep both sets of tables and both number series (DX, LAB) as they are.

---

## 4. Lab reports in every department

| Screen | Today | Target |
|---|---|---|
| Dentist | own tab; verified results only | the shared panel |
| OPD consultation | in the history; **unverified values too** | the shared panel, verified only |
| In-patients | a print link on bill lines | the shared panel |
| Pediatrics, Gynecology | nothing | the shared panel |
| Patients | visits and bills, **no lab section** | the shared panel |

**One endpoint:** `GET /api/patients/{id}/lab-results?from=&take=` gives orders newest first: number,
date, who asked, status, each test with values, flags, ranges and the lab's summary. Values are present
**only when Verified or Completed**; the server decides this, never the screen.

**One component:** `LabResultsPanel` – list, abnormal values marked, Print and WhatsApp (both exist
already: `/api/print/lab-report/{id}`), a "new results" badge (`LabOrder.ResultsSeenOn` exists). It
hides itself when the Pathology lab module is off.

**Who may see it** needs your decision (section 11). Today the consultation history is for Doctor and
Admin only, while the dentist's lab tab and the lab report print are open to any signed-in user.

Later, if wanted: a "Request tests" button on the same panel. It must keep the two money rules – a
dentist's tests are charged on the dental case, everyone else's at the counter that bills them.

---

## 5. Fewer calls

**a. Let the browser remember its permission.** `SetPreflightMaxAge(2 hours)` in the API's CORS setup.
Removes the extra trip for any address asked again. One line, no screen changes. To remove preflights
completely, serve the API under the site's own address (`healthone…/api/…`, a routing rule); a later
choice, not needed at first.

**b. Compress answers** from the API.

**c. Remember slow-changing lists in the browser.** Doctors, masters, packages, settings: load once,
share between screens, refresh after a few minutes or at once when someone saves one.

> **Never remembered:** stock, queue, bills, balances, lab results, bed board. These are always asked
> for fresh. The store is emptied on sign-out and kept per user, because counters share computers.

**d. One call per screen.** New endpoints that gather what a screen needs:

| New endpoint | Replaces | Calls |
|---|---|---|
| `GET /api/app/start` | settings, WhatsApp status, clinic, print theme, doctors | 5 → 1 per sign-in |
| `GET /api/patients/{id}/record` | the Patients page's six lists | 6 → 1 |
| `GET /api/dentist/patients/{id}/workspace` | cases, chart, lab tests, conditions, medical history | 5 → 1 |
| `GET /api/pediatrics/patients/{id}/workspace` | growth, vaccinations, card | 3 → 1 |
| `GET /api/diagnostics/workspace` | today's bills, waiting requests | 2 → 1 |
| `GET /api/diagnostics/bills/{id}?full=true` | bill, lab progress, package check, patient | 4 → 1 |
| `POST /api/pharmacy/products/match` | one call per medicine on a prescription (by id, or by name when written by hand) | n → 1 |

Rules for these: they **call the existing services**, never copy their rules; each part is switched
by its module flag; at most 3 queries at a time (the dashboard's rule); if one part fails, that part
says so and the rest still shows.

**Target:** opening a screen 1–2 calls, choosing a patient 1. Dentist goes from 10 calls to 2.

---

## 6. Tidy the backend into modules

Same program, same database, clear owners. This is what makes a later split possible at all.

| Module | Owns (tables) | Addresses today |
|---|---|---|
| **Platform** | Tenants, Users, password reset, Settings, Counters, AuditLog | auth, users, tenants, platform, settings, whatsapp |
| **Registry** | Patients, Doctors, specialities | patients, doctors |
| **Front desk** | Visits, prescriptions, test requests, Appointments, ReminderLogs | visits, appointments, display |
| **Pharmacy** | Products, Batches, stock entries and adjustments, Sales, H1 register, import profiles | pharmacy, import, data-health |
| **Investigations** | Diagnostic tests and bills, health packages, all Lab tables | diagnostics, lab |
| **Procedures** | Procedures, ProcedureBills | pediatrics/procedures, pediatrics/bills |
| **Pediatrics** | Vaccines, vaccinations, growth, profiles | pediatrics |
| **Gynecology** | Profiles, pregnancies, antenatal visits | gynecology |
| **Dentist** | 16 dental tables | dentist |
| **In-patients** | Rooms, beds, admissions, IP bills and payments | inpatient |
| **Reporting** | none – reads only | dashboard, reports, print |

**Rules**

1. A module **writes only its own tables**. To change another's, it calls that module.
2. A module reads another's data through a small published interface, not its tables:

   | Interface | Answers | Replaces |
   |---|---|---|
   | `IPatientDirectory` | find, get, exists | 31 lookups |
   | `IDoctorDirectory` | list, name | 17 lookups |
   | `ILabResults` | a patient's results, the "verified only" rule | 3 versions |
   | `ILabOrdering` | order, change, cancel from a bill or case | `DiagnosticsLabLink`, the dentist's own copy |
   | `IStock` | take a batch out, put it back | Pediatrics changing `Batches` itself |
   | `IIpCharging` | may this go on the IP bill? is it frozen? | `IpLink` |
   | `IPackageCover` | is this consultation already paid for by a package? | 2 versions |

3. Reporting may read everything, and never writes.
4. A **test enforces it**: it lists which service may touch which table. Today's exceptions go in a list
   that may only get shorter.

**Shared pieces to pull out**

- Rule messages: a `RuleException` and one handler, instead of 69 `catch` blocks. A new type on
  purpose: the framework throws `InvalidOperationException` too, and its text must never reach a user.
- One helper for the part all counter bills share: patient copy, totals, concession, payment, IP
  charge, number, audit. **The bill tables stay separate** – merging them would rewrite records.
- One `MasterEditorDialog` frame for the ten editors.
- Answers as purpose-made shapes, so a table can change without breaking a screen.

Move one module per release, smallest first: Gynecology, Pediatrics, Procedures, Investigations,
Dentist, In-patients, Pharmacy, Front desk.

---

## 7. What ties the modules together

This is the list that decides whether a module can ever be separated. Each is **one transaction or one
direct database check today**, and must stay all-or-nothing.

| # | What happens | Modules | If half of it happened |
|---|---|---|---|
| 1 | Saving a Diagnostics bill creates or changes its lab order | Diagnostics ↔ Lab | paid tests the lab never sees |
| 2 | Lab progress moves the bill's status | Lab → Diagnostics | desk says "not ready" for ready results |
| 3 | A dentist's test makes a lab order **and** a charge | Dentist ↔ Lab | free tests, or a charge without a test |
| 4 | Giving a vaccine takes stock from a batch | Pediatrics → Pharmacy | stock count wrong, or a dose with no batch behind it |
| 5 | A visit uses up a package's free consultation | Front desk → Diagnostics, Lab | the same package used twice |
| 6 | IP final bill reads and **freezes** four kinds of bill | In-patients ↔ Pharmacy, Diagnostics, Lab, Procedures | a bill changed after the final |
| 7 | Recording a birth registers the baby | Gynecology → Registry | pregnancy without its baby |
| 8 | Changing a name or phone updates appointments | Registry → Front desk | reminders to the old number |
| 9 | Bill and receipt numbers come from one counter table | all | gaps or repeats in bill numbers |

Also shared by all: the sign-in token, the clinic filter (`TenantId`), settings, and the audit log.

(Today, a procedure bill and its vaccinations are already saved one after the other; if a dose fails,
the bill stays and the desk is told. Keep that behaviour, or improve it on purpose – not by accident.)

**Because of 1, 2 and 3, Diagnostics and Lab must always stay together, and Dentist is the last
module to consider.** The easiest to separate would be Reporting, then messaging/reminders, then
Pharmacy.

---

## 8. Splitting later – only when there is a reason

### Phase 5: module-wise APIs, one database

The same code is started more than once, each copy answering for some modules:

```
browser ── one address ──┬── /api/reports, /api/dashboard ──► copy 2 (reports)
                         ├── /api/pharmacy, /api/import ────► copy 3 (pharmacy)
                         └── everything else ───────────────► copy 1 (main)
                                          all three ► the same PostgreSQL
```

**Do it when** one of these is true, measured over a normal week:

- month-end reports slow the counters down;
- processor use stays above about 60% in clinic hours after PostgreSQL has its own server;
- one module needs releasing far more often than the rest, or by a separate team.

**Needs:** routing by path in front (Cloudflare tunnel rules can do this); the same JWT key in every
copy; `MaxPoolSize × copies + 20 ≤ max_connections`, or PgBouncer; migrations run once, by one release
step, and written so that the old and the new program both work on them; screens unchanged, since the
addresses are. Settings saved on one copy reach the others within 30 seconds (the cache's life).

First try the cheaper step in `docs/PERFORMANCE.md`: a second copy of the *whole* API behind a load
balancer. It needs no split at all.

### Phase 6: separate databases

**Do it when** a module must be sold, hosted or secured on its own, or separate teams own modules.

**Needs, for every module taken out:** its foreign keys replaced by stored ids; each row of section 7
it touches rebuilt as messages with retry and undo (an outbox table); a copy of patient names kept in
step; a reporting store fed from all databases; backups that can be restored to the same moment; an
agreed answer to "what does the counter do while the other service is down?". Data is moved, so it
needs a rehearsal on a copy and a way back for each clinic.

Not recommended for this product at its present size.

---

## 9. Protecting live clinics

| Rule | How it is kept |
|---|---|
| **No record changes** | Phases 0–4 need no table, column or data change. A step that seems to need one stops and is discussed. |
| **Add, then switch, then remove** | New endpoints sit beside the old. A screen is switched. The old endpoint goes only after the request log shows no use for a full release – a browser tab left open still uses it. |
| **Same answer, proved** | A test runs old and new on the same data and compares them, before a screen is switched. Money and lab values compared exactly. |
| **One screen per release** | If it goes wrong, put back the previous frontend package. The API still serves the old screen. |
| **Every clinic stays separate** | New endpoints use the same clinic filter; `TenancyIsolationTests` gets a case for each. |
| **Rules stay where they are** | Verified-only results, concession limits, reasons for cancelling, IP freeze: existing tests must pass **unchanged**. A test that needs editing means behaviour changed. |
| **Nothing slower** | `dev\Run-LoadTest.ps1 -Quick` each release, the full run before going live. Add the new endpoints to it. |

---

## 10. The plan, in order

Size compares the phases with each other. Each phase is useful by itself; you can stop after any.

| Phase | What | Size | Database | Done when |
|---|---|---|---|---|
| **0. Safety net** | Count calls per screen in a repeatable script; old-against-new compare test; decide section 11; fix the unverified results | S | none | numbers in section 2 can be produced by one command |
| **1. Quick wins** | Preflight memory, compression, shared store for doctors/masters/settings, `GET /api/patients/{id}`, medicines matched in one call | S | none | reopening a screen fetches no lists; a prescription loads in 2 calls |
| **2. Shared pieces** | One patient search; patient carried between screens; `LabResultsPanel` on all six screens | M | none | one search engine, one lab-results rule |
| **3. One call per screen** | `app/start`, then Dentist, Patients, Diagnostics, Pediatrics, Lab, OPD | M | none | no screen needs more than 2 calls to open or 1 to choose a patient |
| **4. Modules** | Interfaces, boundary test, `RuleException`, shared billing helper, editor frame; one module per release | L | none | the exceptions list is empty or every line in it is explained |
| **5. Module-wise APIs** | Section 8 – only if a trigger is met | M | none | |
| **6. Own databases** | Section 8 – only if a trigger is met | XL | **yes** | |

**Start with Phase 1.** It is the smallest, helps every screen at once, and changes nothing a user sees
except speed.

For every step: the usual definition of done in `CLAUDE.md` (tests, frontend check, browser, docs).

---

## 11. Decisions needed before starting

| # | Question | Recommendation |
|---|---|---|
| 1 | Consultation history: hide lab values until verified? | **Yes** – show "in progress", as the Dentist screen does |
| 2 | Who may see lab results? | Doctor and Admin everywhere; the Diagnosis role in Diagnostics and Pathology lab; not the Pharmacy role. (These four are all the roles there are – a receptionist uses one of them.) |
| 3 | Diagnostics and Pathology: one screen or two? | Two screens, one module in the code, one patient view |
| 4 | Should the chosen patient follow you between departments? | Yes, with a clear "Change patient" button |
| 5 | Browser store: a library (TanStack Query) or our own small one? | The library – well proven, and it also stops double requests |
| 6 | Request tests from every department? | After Phase 2, as its own piece of work, because of the money rules |

---

## Appendix: how the numbers were taken

- Calls: local build, test clinic, all modules on, requests counted in the browser while opening each
  screen and choosing a patient. The test clinic holds little data, so sizes are for the seeded
  lists (91 lab reports = 35 KB, 168 analytes = 68 KB), not for a busy clinic's bills.
- Preflight: one permission request to the live API; the answer has no `Access-Control-Max-Age`.
- Links between tables: read from the EF model snapshot.
- Speed: the 11 Dec 2026 load test in `docs/PERFORMANCE.md`. It was not run again for this plan.
