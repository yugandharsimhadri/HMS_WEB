# Enterprise Admin — the platform's own module

Platform support (`EnterpriseAdmin`, docs/PLATFORM_ADMIN.md) grows from a support console into
the module the company runs the platform from: knowing how every clinic is doing, then
controlling what each may use, then taking in new clinics. Three phases. **Phase 1 is built**
(branch `modular-api`); phases 2 and 3 are parked below as a to-do list, in the order to build them.

The rule that holds across all three: **nothing here reads or shows a clinic's records.** No
patient, visit, bill, prescription or result: counts, times, names of screens, and the clinic's
own staff accounts. And nothing here changes how a clinic works unless a later phase says so on
purpose, with every clinic starting exactly where it is today.

---

## Phase 1 — Watch (built)

What support sees, in the console's **Health** tab:

- **Every clinic, worst first**, with one line saying why: *At risk* (no record for 3 days, or the
  licence expired), *Slipping* (records this week under 60% of last week's, when last week had at
  least 10), *Not started* (never entered a record — and the onboarding step it is stuck at),
  *Steady*, *Thriving* (records on 5 of the last 7 days, holding up on last week), *Switched off*.
  The rules are `EnterpriseHealthService.Judge`, tested one by one.
- **A window** of 4 hours, 24 hours, 7 days or 30 days for the counts: people who used it, records
  entered (and the change on the window before), a trend in 8 bars, refusals and server errors,
  failed sign-ins, last seen. Health itself always compares the last 7 days with the 7 before.
- **Setting up** — six steps per clinic: doctor set up (the starter doctor edited, or one added),
  first patient, first visit, first bill, staff added, used on 5 days.
- **One clinic, opened**: records over the window in bars, by kind; the setting-up checklist; each
  user's row — role, phone or computer, last seen, sign-ins (and refused ones), records, refusals,
  and a timeline strip (pale: using it; solid: entering records); where people were stopped
  (endpoint, refused or server error, how often, who); and a list of what happened.

### How it is counted — without touching a clinic's work

| What | Where it comes from | When it is saved |
|---|---|---|
| Who is using it (requests per user per 15 minutes, device, last request) | `EnterpriseWatchMiddleware`, after authorization, signed-in clinic users only; the waiting-room board is left out | In memory; saved every minute |
| Refusals (400) and server errors (500), per endpoint | the same middleware | In memory; saved every minute |
| Sign-ins and how they ended | `AuthController.Login` (`Watched(...)`) | In memory; saved every minute |
| Records entered per user, per kind, per 15 minutes | every row's own `CreatedAt` / `CreatedByUserId` | Recounted every 15 minutes by `EnterpriseRollup` |

- **Nothing new on a clinic's request path but a counter in memory.** `EnterpriseWatch` keeps the
  counts; `EnterpriseWatchWorker` (a hosted service) saves them once a minute, recounts records
  every 15 minutes, and removes old counts daily. Every step catches and logs its own failure: a
  database that is away costs some counts, never a clinic request. On shutdown it saves what is
  waiting. At most a minute of counts is lost if the API stops hard, and new counts are dropped,
  not hoarded, past 50,000 waiting.
- **Records are counted, not tracked.** The recount reads each clinic's new rows through a
  `(TenantId, CreatedAt)` index (added by the `EnterpriseWatch` migration to the nine counted tables
  that lacked it), one clinic at a time, from two hours before the newest slot it has. It deletes
  and re-inserts those slots, so a repeated or late run gives the same answer. Soft-deleted rows are
  left out, as the clinic leaves them out.
- **Privacy, by construction.** A refusal's *message* is not kept — it can name a patient; only the
  endpoint (`Pharmacy.Sell`). A name typed at sign-in is kept only when it is a real account at that
  clinic — people type passwords into name boxes. Tests serialize both views and assert no patient
  name or phone appears.
- **Kept for**: 15-minute counts, presence and refusals 35 days (the 30-day window); sign-ins 180
  days. Lifetime totals stay on the **Usage** tab, which counts the clinic tables directly.

### Where it lives

| Piece | File |
|---|---|
| Tables (module **Enterprise**, `ModuleBoundaryTests`) | `EnterpriseSignIns`, `EnterprisePresence`, `EnterpriseIssues`, `EnterpriseActivity` — not `BaseEntity`, no clinic filter, read only by the console |
| Counting in memory, saving | `Data/Enterprise/EnterpriseWatch.cs` |
| Recount and pruning | `Data/Enterprise/EnterpriseRollup.cs` |
| Health rules, both views (reads everything, writes nothing) | `Data/Enterprise/EnterpriseHealthService.cs` |
| Request counting | `Api/Enterprise/EnterpriseWatchMiddleware.cs` |
| The worker | `Api/Enterprise/EnterpriseWatchWorker.cs` |
| Endpoints (platform support only) | `Api/Controllers/EnterpriseController.cs`: `GET /api/platform/health?window=24h`, `GET /api/platform/clinics/{id}/watch?window=24h` |
| Screens | `frontend/src/pages/PlatformHealthPanel.tsx`, `PlatformClinicWatch.tsx`, `platformWatch.ts` |
| Tests | `EnterpriseWatchTests` |

`Enterprise:WatchEnabled` (on by default) off stops the counting and the worker; the console then
shows what was counted before.

### Before it ships

- **Clinic terms.** Staff activity is personal data about those staff. Say in the clinic agreement
  that the platform watches product usage (sign-ins, how much is used, errors) to support the
  clinic — never its patients. India's DPDP Act expects it.
- **Database change.** The package carries the `EnterpriseWatch` migration (four tables, nine
  indexes); the clinic's admin applies it before starting the new API (docs/DATABASE_RELEASES.md).

## Festive themes (built)

Support's **Themes** tab: Christmas and Sankranthi, each with its days, greeting and clinics (every
clinic or a list). Table `FestiveThemes` (module Enterprise, no clinic column, one row per kind,
seeded off); `FestiveThemeService` holds the rules, `FestiveCalendar` answers "which theme today"
for a clinic, cached 30 s. Read by `/api/app/start` (part `festive`), `/api/auth/options` and
the waiting board. Clinic opt-out `ui.festive`. A new festival is a `FestiveKind`, a seeded row
(migration), its drawings in `frontend/src/festive/FestiveArt.tsx` and its tokens in index.css.

---

## To do — parked

Not started. Build in this order: phase 2's first two items before any other control, because
once the console controls money and access for every clinic it should not be one shared password.

### Phase 2 — Control

1. **Named platform staff accounts.** A `PlatformUser` table (Owner, Support roles) in place of the
   single `EnterpriseAdmin` password from configuration; two-step sign-in; their own password reset.
   `PlatformAdminService` stays as the bootstrap account until the first Owner exists.
2. **Audit log of every console action** — who extended which licence, switched what, reset whose
   password — in a table, shown in the console, never edited. (Today these go to the server log
   only; docs/PLATFORM_ADMIN.md "Known gap".)
3. **Suspend / reactivate a clinic** from the console (`Tenant.IsActive` exists; sign-in already
   refuses a switched-off clinic). Requires a reason, logged as above.
4. **Plans and entitlements.** A plan per clinic: which modules it may use and how many users.
   Settings → Features in the clinic switches only what the plan allows; the console shows both
   (*allowed* and *the clinic has it on*). **The migration gives every existing clinic every module
   and no user limit**, so nothing changes on the day it ships. Enforced in `SettingsService` (a
   module outside the plan cannot be switched on) and in user creation (the limit).
5. **WhatsApp settings into the database.** The solution-wide switch and *new clinics get
   WhatsApp* move from appsettings (`Messaging`) to a platform settings table edited in the console,
   with appsettings kept as the fallback. Show messages sent per clinic per month (cost).
6. **A notice to every clinic** (a maintenance window, a new feature): set in the console, shown
   as a banner in the clinic app until dismissed.
7. **Beta switches per clinic** — the phone version, the Reception role — so a new feature can go
   to a few clinics first.
8. **Alerts**: a clinic turns *At risk* or *Slipping*, failed sign-ins spike, a licence is 14 days
   out — listed at the top of the console, and later sent to the support phone.
9. Optional: **notes per clinic** (calls made, what was promised), and an export of the health board.

### Phase 3 — Registration

1. **Sign-ups wait or start a trial.** Today `POST /api/tenants/register` creates a working clinic
   at once. Choose per platform setting: a 14-day trial licence automatically, or *waiting for
   approval* until support starts it. Waiting sign-ups listed in the console.
2. **Assisted onboarding.** Support creates the clinic (name, modules, plan) and sends the owner an
   invite link to set their own password — for clinics signed up by the sales team.
3. **Trial to paid**: extend the licence and set the plan in one step when a clinic pays.
4. The onboarding checklist from phase 1 drives a short *getting started* card inside a new clinic
   (its own next step), switched off once the clinic is set up.

### Decisions still to make

- How long to keep the 15-minute counts (35 days today) and whether to keep daily totals for good.
- Trial automatically or approval first (phase 3.1).
- The plans themselves: names, which modules, user limits, prices.
