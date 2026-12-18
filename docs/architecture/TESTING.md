# Testing

How the web application is tested: five suites, from a calculation checked in milliseconds to a
clinic user's journey in a real browser, plus the frontend gate and the load test. Every test
class belongs to exactly one suite, and `.\dev\Run-AllTests.ps1` runs them all and reports them
side by side.

(The frozen desktop app `..\HMS_WPF` has its own tests - Pharma.Tests, FlaUI - described in
that repository.)

---

## The suites

| Suite | What it proves | Where | Tests (18 Dec 2026) | Time |
|---|---|---|---:|---|
| **Static** | TypeScript compiles; oxlint at zero warnings | `.\dev\Check-Frontend.ps1` | - | 20 s |
| **Dev** | One piece of logic with no database: a calculation (bed days, GST, age), a document's layout, a rule read off the code by reflection (who may call what, which module owns which table) | `backend/tests/SivayaanHMS.Tests` | 231 | 10 s |
| **QA** | One module's business rules - money, statuses, refusals - against a real PostgreSQL database of the test's own | `backend/tests/SivayaanHMS.Tests` | 319 | with Integration, ~8 min |
| **Integration** | Where parts meet: two modules (a Diagnostics bill and the lab, a package and a visit), controllers with services, migrations on real data, clinics kept apart, two people at once, a message gateway, the platform watch; and **the running API called over HTTP** (`ApiNegativeTests`) | both projects | 154 | (backend part with QA) |
| **UAT** | A clinic user's journey in a real browser against the real API, frontend and a seeded throwaway database, signed in through the login form | `backend/tests/SivayaanHMS.UatTests` | 17 | ~3 min with the API sweep |
| **Performance** | Many clinics at once: p95 under 800 ms and no errors | `.\dev\Run-LoadTest.ps1` | - | 2 min quick |

**Negative tests** are not a suite of their own: a refusal is tested where the rule lives. The
report counts them two ways - classes that are all refusals carry `[Trait("Kind", "Negative")]`
(the API sweep, the browser's negative journeys, the Reception door, clinics kept apart), and
tests whose names say a refusal (`..._is_refused`, `cannot`, `never`, `wrong`, `stale`, ...).
On 18 Dec 2026: about 240 of the 721.

### Which suite a new test class goes in

```csharp
[Trait("Category", TestCategory.QA)]          // Dev | QA | Integration (UatTests: Integration | UAT)
[Trait("Kind", TestCategory.Negative)]        // only if every test in it is a refusal
public sealed class MyRuleTests : IAsyncLifetime
```

- No database, no HTTP, no browser → **Dev**.
- Its own database, one module's service → **QA**.
- Two modules, a controller with its service, migrations applied to data, the HTTP pipeline,
  tenancy, concurrency, a gateway → **Integration**.
- A browser → **UAT**.

`TestCategoryTests` fails a class with no category, or two, or one on a method.

---

## Running them

| Do | Run |
|---|---|
| Everything, with a report | `.\dev\Run-AllTests.ps1` (`-Load` adds the quick load test, `-FullLoad` the full one, `-SkipBrowser` leaves the browser project out) |
| One backend suite | `.\dev\Run-Tests.ps1 -Suite Dev` (or `QA`, `Integration`, `Negative`) |
| One class | `.\dev\Run-Tests.ps1 -Filter "FullyQualifiedName~Dental"` |
| The browser journeys / the API sweep | `.\dev\Run-BrowserTests.ps1 -Suite UAT` / `-Suite Integration` |
| What each screen asks for | `.\dev\Run-BrowserTests.ps1 -Calls` |

`Run-AllTests.ps1` writes the TRX results, each step's log and `report.md` (a table by suite,
failures, and every class with its pass count) to `backend\artifacts\test-run-<time>\`, which git
ignores. It exits 1 if a test failed, a step failed, or a test class has no suite.

The backend tests run in Release, so the dev API (Debug) can stay up. Each test class makes its
own throwaway database on the local server (`TestDb`); none touches `sivayaanhms_localdev`, and
never a clinic's database.

---

## The API sweep - `ApiNegativeTests`

The running API (the browser suite's: published, on a throwaway database) called over HTTP with
no browser. The endpoint list is the API's own `/openapi/v1.json`, so **an endpoint added
tomorrow is swept tomorrow** without anyone listing it. Every path and query parameter is filled
with a value of its type (an id no clinic has, a date, the default).

| Test | Holds the API to |
|---|---|
| Every endpoint refuses a caller who has not signed in | 401 everywhere but the ten open operations listed in the test (sign-in, password reset, registration, the waiting board, health). A new anonymous route fails it until listed on purpose |
| No endpoint answers an empty or broken request with a server error | Every operation, as a clinic admin, with an unknown id and `{}`, with broken JSON, with an array for a body, and with `not-an-id` in the path: never a 500 |
| Platform support endpoints refuse a clinic admin | 403 on every `/api/platform/...` |
| Clinic endpoints refuse platform support | No clinic endpoint answers support's login |
| Reception gets the front desk and nothing else | Exactly `FrontDeskTests`' declared list, both ways: nothing beyond it, nothing on it shut |
| One clinic cannot reach another clinic's patient | Read, search and remove of another clinic's patient find nothing, and the patient is still there for its own clinic |
| A forged or altered token is refused | A changed signature or payload, no signature, `alg: none`, rubbish: 401 |
| Signing in wrongly is refused without saying which part was wrong | A wrong password and an unknown name read the same |
| The health board refuses a window or clinic it does not know | 400 with the reason |

The sweeps act as the admin of a clinic **registered for them alone**, with every module switched
on and a Reception login added: an empty request to every endpoint may change things, and the
browser journeys sharing the API must find the seeded clinic as the seed left it.

Platform support signs in with a password made up for each run
(`AutomationOptions.PlatformPassword`, handed to the API as `PlatformAdmin__Password`) - never
anyone's real one.

**What the first sweep found (18 Dec 2026), all fixed the same day:** three requests that ended in
a server error from a foreign key instead of a sentence - booking a visit with no or a stale
doctor or patient, marking a reminder with no patient (an empty `reminders/toggle`), and saving a
reference range for an analyte that does not exist. Everything else - 295 operations, as six kinds
of caller - refused what it should.

---

## The browser suite (UAT)

`backend/tests/SivayaanHMS.UatTests`, driven by `backend/tools/SivayaanHMS.Automation`
(Playwright): the fixture publishes the API, starts it on its own throwaway database and ports
(5410/5411), seeds a clinic through the API exactly as an owner would, and starts the frontend.
Each test opens its own browser, signs in through the login form and runs one workflow from
`WorkflowCatalog`, which narrates its steps - a failure names the business step that broke and
saves a screenshot to `backend\artifacts\uat\`. How it works, and how to add a workflow:
`backend/tools/SivayaanHMS.Automation/README.md`.

Journeys today: sign-in, dashboard, registering and editing a patient, the OPD queue, a search
that finds nobody, the medicine catalogue, reports, masters, switching modules (and refusing to
switch them all off), a taken clinic code, an expired session, a stale link, the phone version,
the calls each screen makes, and platform support's Health tab (no patient on it anywhere).

---

## Before a commit, before a release

- Every change: the backend tests and the frontend gate (CLAUDE.md "Definition of done"); the
  browser suite when a screen, its calls or its labels changed; the quick load test when queries,
  indexes, search, reports or the dashboard changed.
- Before a release: `.\dev\Run-AllTests.ps1 -FullLoad`, and keep its `report.md` with the release.
