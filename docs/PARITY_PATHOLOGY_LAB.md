# Pathology Lab — feature parity with HMS_WPF

Every behaviour the desktop has in this module, enumerated from the source
(not from memory), with its port status. This is the acceptance checklist:
HMS_WEB is not done until every ☑ below is genuinely ☑.

Derived from: `PathologyLabViewModel` (409 lines), `PathologyLabService`
(already ported), the `LabAnalyte` / `LabReport` / `LabPackageMaster` /
`LabOrder` / `LabOrderReport` / `LabResult` entities, and
`LabReportDocument`.

> **Spec source.** `PathologyLabViewModel.cs` exists only on
> `origin/Dentist_Pathology`:
>
> ```
> git show origin/Dentist_Pathology:src/Pharma.App/ViewModels/PathologyLabViewModel.cs
> ```

Status: ☑ done · ◻ not started · ◐ partial

**All 58 items are ☑ as of 22 Aug 2026**, each driven against the running
app in a browser — not just compiled. What testing caught is at the end.

---

## What this module deliberately does NOT include

The three lab masters — **analyte, report (panel) and package** — live on
their own destination, `PathologyLabMasterViewModel`, which is part of the
**Masters** module.

`PathologyLabSeeder` seeds analytes, their reference ranges and reports, so a
fresh tenant can order, enter results and get Low/High flags immediately —
164 analytes, 182 ranges and 88 reports today. Ranges are seeded per analyte
and may be banded by sex (ESR, haemoglobin, the apolipoproteins) or expressed
as a bound rather than an interval (`< 200`, `> 40`), which is what the report
prints. **Packages are still not seeded** — a clinic builds its own in
Masters. The read endpoints are here; the editors are Masters' job.

The seeded analytes and reports are still enough to make the whole
order → result → verify → print cycle usable out of the box, which is why
this module is worth porting before Masters — but the flag column stays
empty until ranges exist.

---

## 1 · Module gating and shape

| # | Feature | Why it exists | Status |
|---|---|---|---|
| 1.1 | Pathology Lab is **off by default** (`PathologyLabEnabled`) | Distinct from Diagnostics, which stays flat named-test billing | ☑ |
| 1.2 | Nav entry appears only when the module is on | ☑ |
| 1.3 | One patient chosen **in the header**, orders below | ☑ |

## 2 · The shared patient panel

| # | Feature | Why | Status |
|---|---|---|---|
| 2.1 | Search by name **or phone**, at most 20 matches | ☑ |
| 2.2 | Search runs as you type | ☑ |
| 2.3 | **A single match auto-selects** | ☑ |
| 2.4 | Choosing a patient clears the search box and loads their orders | ☑ |
| 2.5 | **Change patient** clears selection, search, matches, **the order list and the selected order** | ☑ |
| 2.6 | **New patient** inline, and the created patient becomes the selection | ☑ |
| 2.7 | Subtitle — `N order(s)`, or "No orders for this patient" | ☑ |

## 3 · Building an order

| # | Feature | Why | Status |
|---|---|---|---|
| 3.1 | Add a report (panel) from the catalogue, at its catalogue price | ☑ |
| 3.2 | Catalogue lists **active reports only** | ☑ |
| 3.3 | A report already on the order is refused — "{name} is already on this order." | ☑ |
| 3.4 | Remove a line | ☑ |
| 3.5 | **Apply a package** — expands into one line per constituent report | Each report's analytes still have to be known for result entry, so a package cannot be one opaque line | ☑ |
| 3.6 | Each expanded line keeps **its own catalogue price** | So the printed report still shows what each is individually worth | ☑ |
| 3.7 | The package price is applied **as a discount**, not by rewriting prices | `discount = sum(report prices) − package price` | ☑ |
| 3.8 | Discount from a package never goes below zero | ☑ |
| 3.9 | Applying a package **replaces** the current lines | ☑ |
| 3.10 | A package with no reports configured is refused — "This package has no reports configured." | ☑ |
| 3.11 | The order records which package it came from (`PackageId`) | ☑ |
| 3.12 | Referred by, optional | ☑ |
| 3.13 | Specimen id, optional | ☑ |
| 3.14 | Remarks, optional | ☑ |
| 3.15 | Payment mode — Cash / UPI / Card | ☑ |
| 3.16 | **Reference no. only for UPI and Card** | ☑ |
| 3.17 | Total and final recompute live; final never below zero | ☑ |
| 3.18 | Refuses without a patient — "Select a patient first." | ☑ |
| 3.19 | Refuses an empty order — "Add at least one report, or apply a package." | ☑ |
| 3.20 | Server **recomputes totals from the lines** | ☑ |
| 3.21 | Patient name and number **denormalised onto the order** | ☑ |
| 3.22 | A new order gets its own number and starts `Ordered` | ☑ |
| 3.23 | Outcome: `{orderNo} saved — ₹{final}.` | ☑ |
| 3.24 | The form resets and the new order becomes the selection | ☑ |

## 4 · The order lifecycle

| # | Feature | Why | Status |
|---|---|---|---|
| 4.1 | Five statuses — Ordered → SampleCollected → ResultEntered → Verified → Completed | Richer than a billing status: a result has to be entered and verified before it can print, which is a real lab norm | ☑ |
| 4.2 | **Mark sample collected** | ☑ |
| 4.3 | Saving results moves Ordered/SampleCollected → **ResultEntered** | ☑ |
| 4.4 | Saving results on an already-Verified order does **not** move it backwards | ☑ |
| 4.5 | **Verify** stamps every result with verifier and time, and moves the order to Verified | ☑ |
| 4.6 | Verify is **refused with no results entered** — "Enter at least one result before verifying this order." | Verifying nothing is the one action that would let an empty report print | ☑ |
| 4.7 | Editing an order is refused once it is past editing | ☑ enforced by the ported service; the screen does not offer editing a saved order |
| 4.8 | The order list shows number, date, status, total | ☑ |

## 5 · Result entry

| # | Feature | Why | Status |
|---|---|---|---|
| 5.1 | Every analyte of every ordered report, **flattened onto one list** | The whole panel is entered in one pass, not report by report | ☑ |
| 5.2 | Rows are **grouped visually by report** | ☑ |
| 5.3 | Each row shows analyte name and units | ☑ |
| 5.4 | Existing results are **pre-filled** when reopening an order | ☑ |
| 5.5 | Result type per analyte — Numeric / Text / Selection | ☑ Numeric and Text driven; Selection has no seeded analyte to exercise it |
| 5.6 | **Blank rows are skipped** on save — only entered values are written | A half-run panel is normal; blank must not be stored as a result | ☑ |
| 5.7 | Refuses when nothing at all is entered — "Enter at least one result before saving." | ☑ |
| 5.8 | Saving the same analyte again **updates** its result rather than adding a second | ☑ |
| 5.9 | **Reference range is matched server-side** by the patient's gender and age | The range for a 6-year-old girl is not the range for a grown man; the client must not choose it | ☑ |
| 5.10 | A text range is shown as-is | ☑ |
| 5.11 | A numeric range is shown as `low - high` (plain hyphen — see the post-mortem) | ☑ |
| 5.12 | **Flag is computed** for a numeric result — Low / Normal / High against the matched range | ☑ |
| 5.13 | A non-numeric result is never auto-flagged | ☑ a non-numeric result is never flagged — the service only computes a flag inside the numeric branch |
| 5.14 | Entered-by and entered-on are stamped from the signed-in user | ☑ |

## 6 · Printing

| # | Feature | Why | Status |
|---|---|---|---|
| 6.1 | **Lab report PDF** — port `LabReportDocument` | ☑ |
| 6.2 | Printing is **refused until the order is Verified** | An unverified result leaving the building is the thing this whole status chain exists to prevent | ☑ |
| 6.3 | Grouped by report, one row per analyte — value, units, reference range, flag | ☑ |
| 6.4 | Abnormal results are **marked**, not just listed | ☑ |
| 6.5 | Carries clinic header and document theme | ☑ |
| 6.6 | Shows who verified it and when | ☑ |
| 6.7 | Printing re-reads the order | ☑ |
| 6.8 | **Beyond the desktop:** print some of an order's tests — a window ticks which, all ticked to begin with; every test ticked is the old print, "not reported" list included, which a partial print leaves off | The desktop printed the whole order or nothing. A patient takes one test to one doctor and another elsewhere | ☑ |
| 6.9 | **Beyond the desktop:** each test on a new page, as a report of its own (patient boxes, signature, its own page count), in one PDF, in all three formats | Separate pages to hand out, without several PDFs the browser would block as pop-ups | ☑ |

---

## Deliberate differences from HMS_WPF

- **Popups → dialogs**, `Dialog.Show` → inline messages, as before.
- **The three lab masters are out of scope** — Masters owns them.
- **`CurrentUserService.DisplayName` → the signed-in username**, the same
  substitution already made for `Environment.UserName` elsewhere.
- **One Orders tab, with result entry inline** beneath the selected order,
  rather than the desktop's single-tab layout with a separate entry region —
  same information, laid out for a scrolling page.

---

## What browser testing caught

| Bug | How it showed up | Why it mattered |
|---|---|---|
| **The reference range printed as a replacement character** | `10.5 – 13.5` came out of the PDF as `10.5 <20> 13.5` — U+FFFD, still there when extracted as UTF-8, so genuinely absent from the document rather than a console artefact | The desktop drew this with WPF and the system font; the web edition renders into a PDF whose embedded font subset has no U+2013. Every other document here already writes "Rs." instead of the rupee sign for the same reason, which is what identified the cause. A clinical report showing garbage where the normal range should be is the kind of thing a lab gets asked about by a patient. Fixed at the source in `PathologyLabService`, and the regenerated report has zero replacement characters |

**The range matcher was the thing most worth checking, and it is right.**
Aarav Menon is a one-year-old boy. Three Hemoglobin ranges were configured —
*Child 0–5* (10.5–13.5, either sex), *Adult male* (13–17) and *Adult female*
(12–15). A result of 7.2 matched the **child** band and flagged **Low**. Had
it matched on gender first it would have picked Adult male and still said
Low, which is why the bands were deliberately built so that only correct
age-matching produces the correct printed range. An analyte with no
configured range came back with no range and no flag rather than a spurious
Normal.

**The status chain holds in both directions.** Verifying an order with no
results at all is refused — that is the one action that would let a blank
report print. Printing before verification is refused by the controller, not
just greyed out on the screen. And re-saving a corrected result on an
already-Verified order leaves it **Verified** rather than dragging it back to
ResultEntered, so fixing one figure does not silently un-verify the rest of
the panel.

**Package expansion is not a single opaque line**, and testing confirmed why
that matters: applying Master Health Check produced three lines at their own
catalogue prices (300 + 600 + 600 = 1500) and a discount of 300, landing on
exactly the ₹1200 package price. Each report keeps its identity, so its
analytes are still known for result entry — which is the whole reason the
desktop reaches the package price through `Discount` rather than by
rewriting prices.

---

## Verified against the view, 23 Aug 2026

Every item above was written from the **viewmodel**, which gives behaviour.
A later pass compared this module's **XAML view** — the thing that actually
defines the controls and columns on screen — because a column set is a fact
no viewmodel states.

**No gaps.** The order list and the result-entry grid both match, the latter exactly: REPORT / ANALYTE / RESULT / UNITS / RANGE / FLAG.

The comparison used:

```
git show origin/Dentist_Pathology:src/Pharma.App/Views/PathologyLabView.xaml
```

---

## Beyond the desktop (web only)

- **Requested by doctors** card (eb75a1d): orders placed from the Dentist screen
  (`RequestedByDoctorId` set) waiting for sample, results or verification. Orders on a dental case
  (`DentalCaseId`) are read-only at the lab counter, are paid on the dental bill, and are excluded
  from Collections takings and dashboard activity. Receipt reads "CHARGED TO DENTAL CASE".
- `GET /api/lab/orders/requested`.

- **Diagnostics → Pathology Lab** (Dec 2026, a clinic's request): with both modules on, a
  Diagnostics bill keeps one lab order in step with it (`LabOrder.DiagnosticBillId`/`No`,
  `DiagnosticsLabLink`). The card is now **Waiting for the lab**, with a *From* column
  (Diagnostics / Dentist / Doctor).
  - Which tests go: `DiagnosticTest.LabReportId` (set in the Diagnostics Test Master), else the
    active lab report of exactly the same name (case ignored); others stay at Diagnostics.
    Package tests go too. Two bill lines run as the same report go once.
  - Money: paid on the bill; the order mirrors the amounts (no discount, no concession) and is
    excluded from Collections and dashboard activity. Receipt: "PAID ON DIAGNOSTICS BILL DX…".
  - Bill edits follow while the lab has not started; a test with a sample collected or a result
    entered cannot come off the bill until the lab marks it not reported (that cancel logs ₹0 —
    the refund is the desk's bill edit). No lab test left → the order is soft-deleted. Deleting
    the bill is refused once the lab has started.
  - The lab cannot re-bill the order (`SaveOrderAsync` refuses). Lab progress moves the bill
    forward only: SampleCollected / ResultEntered → *Sample collected*, Verified / Completed →
    *Result received*; never to Completed.
  - `GET /api/diagnostics/bills/{id}/lab`. Tests: `DiagnosticsLabLinkTests`.

- **Cancelling a test the lab could not report** — no desktop equivalent; the WPF app had no way
  to do this either, which is how the gap survived the port. Found by replaying a real 28-page
  reference-lab report: 8 of its 30 tests were "Cancelled in Lab", and we had nowhere to put that,
  so those tests simply vanished from our printed report while staying on the receipt.
  - **Cancel test** per panel on the result-entry screen, while the order is not yet verified.
    Reason required (`ReasonDialog`), audited as `Pathology Lab / Lab test cancelled`.
  - The ordered line is kept, never soft-deleted: it prints in a **NOT REPORTED** block with the
    reason, so a patient holding the receipt can account for every test they paid for.
  - The charge comes off (`TotalAmount` less the line, `FinalAmount` recomputed); discount and
    concession stay as sold. The audit entry logs what actually came off.
  - Refused once results are entered (clear them first), once the order is Verified or Completed,
    and on a dentist's order — that one is still cancelled on the dental case.
  - An order no longer verifies while a test is neither reported nor cancelled. This is stricter
    than the desktop, deliberately: a released report that silently omits a billed test is the
    bug this whole section exists to close.
  - `POST /api/lab/orders/{id}/reports/{orderReportId}/cancel`.

- **A result the analyser could not read past** (Dec 2026, from the same reference-report run): a
  numeric analyte takes `< 148` and `> 1000`, not only a plain number. Stored verbatim and printed
  as given. `PathologyLabService.ParseNumeric` / `FlagFor`.
  - A bound flags only where the comparison is certain: `< 148` against 211 - 911 is Low whatever
    the true value is; `< 500` against the same range is left unflagged rather than guessed at.
  - The desktop had the same limitation and the same workaround (typing into a text analyte), so
    this extends it rather than diverging.
  - The result box is no longer an HTML number input, so the server refuses free text in a numeric
    analyte instead — the guard moved rather than went.

- **Reference ranges before the result is typed** (Dec 2026): `GET /api/lab/orders/{id}/result-rows`
  returns the whole entry screen in one call, each range matched to the patient's gender and age.
  The desktop showed the range as the technician typed; the web edition had regressed to showing
  it only after saving, so this restores parity rather than extending it.
  - A saved result keeps the range it was filed against; only an unsaved row reads the master.
  - Replaces a request per panel (27 on a big order) with four queries.

- **A staged counter flow, one test at a time** (Dec 2026, a clinic's request): find the work →
  the order → results, instead of every section on one page. Results are entered and saved a
  TEST at a time (`POST api/lab/orders/{id}/reports/{orderReportId}/results`), not the whole
  order; the bulk `POST api/lab/orders/{id}/results` is gone.
  - A blank value CLEARS a stored result. The bulk save dropped blanks, so a saved result could
    never be taken back and an entered test could never be cancelled — the desktop had no such
    dead end, so this restores parity as much as it extends it.
  - One transaction per test; a rejected value leaves the panel unwritten.
  - A value whose analyte is not on the test is refused, and a cancelled test takes none.

- **Standard phrases for a descriptive result** (Dec 2026, a laboratory's request): a peripheral
  smear is reported in set sentences, not numbers. `LabResultPhrases` holds them per analyte and
  the entry screen offers them behind a **Phrases** button; the seed ships the three smear groups
  in that laboratory's own wording and capitals. The desktop had nothing like this - it is an
  extension.
  - A phrase may name a **guide**: another analyte and a band of it. Enter the haemoglobin and the
    red-cell phrase for that band is marked as the likely one, which is how the laboratory's paper
    sheet pairs them. It is a suggestion only - never a default, never a filter, and it never
    writes anything. The result box stays free text, so an unusual finding is still reportable.
  - The guide is read from the ORDER being typed into, so one patient's numbers cannot mark
    another's phrases.
  - Bounds are inclusive and either may be left open. A phrase with a guide analyte but no bounds
    is never marked - otherwise naming an analyte and leaving the boxes empty would mark it for
    every patient who had that test.
  - `"< 4"` from an analyser reads as 4 for the purpose of picking a band: a haemoglobin below the
    detection limit is in the same band as one of 4.
  - Phrases are matched on their text when seeding, so a clinic that rewords one keeps its wording
    when the catalogue script is re-run.

- **Every ordered test is on the results screen** (Dec 2026, after a clinic's order of seven tests
  showed three). A report with no analytes reads "not set up" with what to do about it; saving an
  active one is refused; Masters marks those already there. A result whose analyte has since left
  the report stays on the screen and can be corrected.

- **Results outside the lab** (Dec 2026, not on the desktop): Patients, Pediatrics, Gynecology, the
  in-patient file, the Dentist and the consultation show a patient's results to Doctor and Admin
  (`GET /api/patients/{id}/lab-results`). Readings and summary only once Verified or Completed
  (`LabRelease`); before that, just how far the test has got.

- **A summary at the end of each test** (Dec 2026, a clinic's request; not on the desktop).
  Stored in `LabOrderReport.Notes`, saved with the test's results, printed as "Summary" by all
  three formats, optional at Verify.
  - Ready summaries (`LabReportSummaries`) belong to a test, phrases to one analyte. They are
    deleted softly and seeded by text, so a starter one a clinic removed does not come back.
  - Suggest states findings only, never a diagnosis, and never calls normal what is blank, has no
    range, or is a bounded reading that could fall either side.
  - On a verified report a changed summary is an amendment: reason and audit entry.

- **A verified report can still be corrected** (Dec 2026, a clinic's request): the screen
  locked on Verify, so a value typed into the wrong row could never be fixed - and that is
  the mistake a counter notices after the print. Editing is allowed again, but as an
  amendment to a released record: the save asks why and writes an `AuditEntry` naming what
  changed. The order stays Verified. Cancelling a test is still refused once the report is
  out (unchanged), so that button is hidden rather than left to fail.
- **Header** (Dec 2026): Settings > Document branding, and a per-print box on the lab's
  print bar. Off, neither the clinic's identity nor the report's footer prints, and the space
  for both is left blank for pre-printed letterhead paper (5.2cm or more at the top, 3.5cm at
  the foot, every page); the patient, sample and referrer always print. No format prints a
  "LABORATORY REPORT" title. The desktop had no such switch - an extension, not parity.
- **Lab report format** (Dec 2026): Settings > Document branding picks the layout a pathology
  report prints in. **Format A** is the original - boxed panels, red H/L marks, an abnormal
  summary (below the readings since Dec 2026, a clinic's request; it used to open the report). **Format B** reproduces a local diagnostic centre's own sheet: a band left clear for
  pre-printed letterhead, a Code 128 barcode and a QR code of the order number, each test under a
  `DEPARTMENT OF ...` heading, TEST / RESULT / UNIT / REFERENCE RANGE columns, the analyte's method
  under its name, and an out-of-range value marked by **weight alone** - no H/L letter and no
  colour. Sub-headings group a panel whose analytes span more than one category (a urine
  examination); a panel whose analytes share one prints flat. The desktop had one fixed layout -
  this is an extension, not parity.

  The heading comes from the test's own **Department** (Masters > Lab reports), falling back to
  the one its category implies and then to the category itself. Department and category are
  separate on purpose: a category is how the ordering screen is organised and is as detailed as a
  clinic wants (Thyroid, Vitamins, Cardiac), while a department is where the sample is worked.
  Reading the heading from the category is what printed "DEPARTMENT OF VITAMINS".

  **Format C** is a second outside layout, from a different laboratory: a ruled box of patient and
  billing details, one ruled column header, each test under a centred department and name, set in
  a serif face, closed with `****** END OF REPORT ******` and a technician/pathologist sign-off.
  It departs from its own samples in four places, all deliberate:

  - **The department heading comes from the test master, not from the sheet.** The samples
    disagree with each other - one reads `DEPARTMENT OF BIO CHEMISTRY` where the rest read
    `BIOCHEMISTRY`. That is what a free-text heading with no master behind it produces; here every
    sheet from one clinic agrees with every other.
  - **The `Note :` line is the report's own.** On the samples it is the same sentence typed onto
    every sheet ("Please Correlate Clinically if necessary kindly discuss."), so it tells a reader
    nothing. Here it prints only when the report has a note.
  - **A split panel repeats its department and test name.** The department and name are a table
    header, so a twenty-seven-analyte panel running onto a second page still says what the results
    are. No sample is long enough to split, so there was nothing to copy.
  - **A billed test the lab could not report is listed**, as in Formats A and B, rather than
    passed over in silence.

  The patient box repeats on continuation pages, which is the same decision taken for Format B's
  continuation strip and for the same reason: a sheet that comes apart from the first must still
  be matchable to a patient.

  Format B departs from the sheet it copies in exactly two places, both deliberate:

  - **Continuation pages identify the patient.** The sample's second page carries column headings,
    two results and a QR code - no name, no case number, no page number. A sheet that comes apart
    from the first then cannot be matched back to a patient. Format B repeats a one-line strip
    (patient name, case number) on pages after the first and numbers every page.
  - **A test the lab could not report still appears**, under NOT REPORTED with the reason, as on
    Format A. The samples had no such case to copy, but the receipt lists every billed test, so a
    test missing from the report reads as a lost page rather than an unreported result.
