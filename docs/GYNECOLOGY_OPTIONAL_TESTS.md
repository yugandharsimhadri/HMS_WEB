# Optional antenatal tests — specification for Gynecology phase 2

Written 5 December 2026, against `d29aa80`, from a review of the Gynecology
module. For Yugandhar, who wrote it.

> Drafted against `39b183e` and revised onto `d29aa80`, which changed who may
> see this module: it is no longer behind `ClinicDoctorOrAdminPolicy` but open
> to every clinic login, with the confidential details stripped for anyone who
> is not a Doctor or Admin. §6.1 below places the new fields in that scheme,
> and it is the first thing to check if the two commits have diverged further
> by the time you read this.

The request: the antenatal checklist needs tests that apply to **one patient
only**, chosen by the doctor from that patient's history, and recorded even
when the family decides not to have them.

**The case that prompted it.** A pregnancy where a sibling on the mother's
side had a developmental condition. Genetic testing was not part of the
routine schedule and was not recommended by the treating doctors; the family
asked for it anyway, on the strength of that family history, and it went
ahead at their insistence. Today HMS_WEB can record none of that: not the
family history that justified it, not the test, not who asked for it, and
not — had they decided against it — that it was offered and refused.

---

## 1. What is missing today

`Obstetrics.Milestones` (`backend/src/SivayaanHMS.Core/Gynecology.cs:113`) is
a fixed list of eight items shared by every pregnancy in every clinic.
Completion is a comma-separated set of keys on
`Pregnancy.CompletedMilestones`, and `GynecologyService.View` derives each
item's state purely from its week window: not ticked and past the window
means **overdue**.

That design is right for the routine eight. It gives three gaps for anything
else:

**a. No per-patient item.** There is nowhere to put a test that applies to
this woman and not the next one. Adding it to `Milestones` would make it
appear — and eventually turn red — on every pregnancy in every clinic.

**b. No way to record a refusal.** A test that was never considered and a
test that was advised and declined are the same empty checkbox. This is the
gap that matters most: "advised, declined on cost" is a clinically real
outcome and the one a doctor most wants on the record afterwards.

**c. No way to record why.** An extra test is justified by something — a
history, a scan result, the family's own request. None of it has a home.

And behind all three: `GynecProfile` has `PastHistory` and `Notes`, but no
**family history** and no **consanguinity** field. The two facts that most
often drive an extra test cannot be recorded at all, so nothing can prompt
for one. In the case above, the single relevant fact had nowhere to live.

---

## 2. What this deliberately is not

**Not a financial-status flag on the patient.** The original request
suggested keying optional tests off the patient's ability to pay. Don't
store that. A label like "low income" on a patient record ages badly, is
visible to everyone with chart access forever, and quietly biases care —
the doctor who sees it may stop offering the expensive option at all. The
same need is met properly by two things this spec does include: an
indicative price on each optional item, so the conversation can happen with
real numbers, and **Declined — cost** as a recordable outcome, so what was
offered and what was chosen both survive. If this comes up again, this
paragraph is the reason it was not built.

**Not a change to the standard eight.** `Obstetrics.Milestones`,
`CompletedMilestones` and `SetMilestoneAsync` stay exactly as they are. The
new work sits beside them. No migration touches existing pregnancy rows.

**Not a foetal-sex field — and read §10 before touching this.** Several
tests in the catalogue below (NIPT, amniocentesis, CVS) *reveal* foetal sex
as a by-product. The PCPNDT compliance consequences are real and are set out
in §10. They are a reason to get the clinic's position in writing before
this ships, not a reason not to build it.

---

## 3. Data model

### 3.1 New entity

A table rather than more keys in `CompletedMilestones`: a CSV of keys cannot
carry a status, a reason, a date or a price, and widening it would put the
routine eight at risk for no gain.

```csharp
public enum AntenatalTestStatus { Advised = 1, Done, Declined, NotApplicable }

public enum DeclineReason { Cost = 1, PatientChoice, NotNeeded, Other }

/// <summary>A test added for one pregnancy, beside the routine checklist.</summary>
public class AntenatalTest : BaseEntity
{
    public Guid PregnancyId { get; set; }
    public Pregnancy Pregnancy { get; set; } = null!;

    /// <summary>Catalogue key (see Obstetrics.OptionalTests), or null when typed in by hand.</summary>
    public string? Key { get; set; }

    /// <summary>Held here as well as in the catalogue: a later edit to the catalogue
    /// must not rewrite what a doctor advised two years ago.</summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>The window, defaulted from the catalogue and overridable. Null for "any time".</summary>
    public int? FromWeek { get; set; }
    public int? ToWeek { get; set; }

    public AntenatalTestStatus Status { get; set; } = AntenatalTestStatus.Advised;
    public DateTime AdvisedOn { get; set; }
    public DateTime? DoneOn { get; set; }

    public DeclineReason? DeclineReason { get; set; }

    /// <summary>Why it was advised: the history, the scan finding, or that the family asked.</summary>
    public string? Reason { get; set; }
    public string? Notes { get; set; }

    /// <summary>The clinic's own catalogue entry, when the test is one it performs.</summary>
    public Guid? TestId { get; set; }
    /// <summary>What to quote the family. From DiagnosticTest.Price when TestId is set,
    /// typed in when the test is sent out.</summary>
    public decimal? IndicativePrice { get; set; }
}
```

`Pregnancy` gains `public ICollection<AntenatalTest> Tests { get; set; } = [];`

### 3.2 Profile additions

```csharp
/// <summary>Conditions in the family, either side: what most often justifies an extra test.</summary>
public string? FamilyHistory { get; set; }
/// <summary>Consanguineous marriage, when the patient chooses to say.</summary>
public bool? Consanguineous { get; set; }
```

### 3.3 AppDbContext

Alongside the existing Gynecology block (`AppDbContext.cs:454-479`):

```csharp
b.Entity<AntenatalTest>(e =>
{
    e.HasIndex(x => x.PregnancyId);
    e.Property(x => x.IndicativePrice).HasPrecision(10, 2);
    e.HasOne(x => x.Pregnancy).WithMany(p => p.Tests)
        .HasForeignKey(x => x.PregnancyId).OnDelete(DeleteBehavior.Cascade);
    e.HasOne<DiagnosticTest>().WithMany()
        .HasForeignKey(x => x.TestId).OnDelete(DeleteBehavior.SetNull);
});
```

and `public DbSet<AntenatalTest> AntenatalTests => Set<AntenatalTest>();`

Migration `AntenatalOptionalTests`: one new table, two new nullable columns
on `GynecProfiles`. Purely additive, no backfill — existing pregnancies come
back with an empty list.

---

## 4. The catalogue

Mirrors `Obstetrics.Milestones` in shape and spirit — a static list in
`Obstetrics`, a guide and not a rule:

```csharp
public sealed record OptionalTest(string Key, string Label, int? FromWeek, int? ToWeek, string TypicallyFor);

public static readonly IReadOnlyList<OptionalTest> OptionalTests = [ ... ];
```

| key | label | weeks | typically considered for |
|---|---|---|---|
| `genetic-counselling` | Genetic counselling | – | family history of a genetic or developmental condition, consanguinity, a previous affected child, recurrent loss |
| `thalassemia-screen` | Thalassemia screening (HPLC, both partners) | 6–12 | carrier rates are high in several Indian populations |
| `nipt` | NIPT (cell-free DNA) | 10– | age 35 or over, a high-risk screen, or the family's own request |
| `quadruple-marker` | Quadruple marker | 15–20 | the NT window was missed |
| `cvs` | Chorionic villus sampling | 11–14 | diagnostic, after a high-risk screen |
| `amniocentesis` | Amniocentesis | 15–20 | the same, in the later window |
| `fetal-echo` | Fetal echocardiography | 18–24 | diabetes, family history of congenital heart disease, an abnormal anomaly scan |
| `indirect-coombs` | Indirect Coombs test | 12–28 | Rh negative mother |
| `anti-d` | Anti-D prophylaxis | 28–30 | Rh negative mother |
| `early-ogtt` | Early glucose tolerance test | 6–12 | previous gestational diabetes, high BMI, strong family history |
| `repeat-ogtt` | Repeat glucose tolerance test | 32–34 | an earlier abnormal result |
| `cervical-length` | Cervical length scan | 16–24 | previous preterm birth |
| `gbs-swab` | Group B streptococcus swab | 35–37 | — |
| `doppler` | Doppler scan | 28–40 | growth restriction, hypertension |

Plus free text, for anything not listed.

> **This list needs a practising obstetrician's eye before it ships.** It is
> a reasonable starting point assembled from routine Indian antenatal
> practice, not clinical authority. The labels are what a doctor reads at
> the point of care; a wrong one is a safety problem, not a cosmetic one.
> Get it reviewed, then treat the reviewed version as the spec.

---

## 5. Suggestions

The part that answers the case in the opening. A pure function beside
`RiskFlags`, with the same discipline — it reports only on what was actually
recorded, and an empty field raises nothing:

```csharp
public static List<(string Key, string Why)> SuggestedTests(
    int patientAge, GynecProfile? profile, AntenatalVisit? latest, IReadOnlySet<string> alreadyOnChart)
```

| recorded | suggests |
|---|---|
| `FamilyHistory` not empty | `genetic-counselling` — **the 2013 case** |
| `Consanguineous == true` | `genetic-counselling`, `thalassemia-screen` |
| age ≥ 35 | `nipt`, `genetic-counselling` |
| `Abortions >= 2` | `genetic-counselling` (recurrent loss) |
| `RhNegative == true` | `indirect-coombs`, `anti-d` |
| latest BP ≥ 140/90 | `doppler` |

Anything already on the chart — in any status, including declined — is
excluded, so a suggestion never nags about a decision the doctor has made.

**A suggestion is a prompt to the doctor, never an instruction to the
patient, and nothing is ever added automatically.** Word it on screen as
*"Consider offering"*. The doctor adds it or ignores it, exactly as they
tick a milestone today.

---

## 6. API

Three additions to `GynecologyController`, all following the existing
`OnPregnancy` pattern — plain `[Authorize]` as the controller now carries,
the same feature switch, and each answering with the whole `GynecChart` as
every other change does. Every one of them must take `Confidential` and pass
it down, for the reason in §6.1:

```
POST   api/gynecology/pregnancies/{id}/tests              add
POST   api/gynecology/pregnancies/{id}/tests/{testId}     update status, reason, dates, notes
POST   api/gynecology/pregnancies/{id}/tests/{testId}/remove
```

```csharp
public record AddAntenatalTestRequest(string? Key, string? Label, int? FromWeek, int? ToWeek,
    string? Reason, Guid? TestId, decimal? IndicativePrice);

public record UpdateAntenatalTestRequest(AntenatalTestStatus Status, DateTime? DoneOn,
    DeclineReason? DeclineReason, string? Reason, string? Notes, int? FromWeek, int? ToWeek);
```

`PregnancyView` gains `IReadOnlyList<AntenatalTestView> Tests` and
`IReadOnlyList<SuggestionView> Suggestions`, both built in
`GynecologyService.View` where `milestones` is built now. `AntenatalTestView`
carries a computed `State` on the same vocabulary as `MilestoneView`
(`done` · `due` · `overdue` · `upcoming`) plus `declined`, so the screen can
reuse the badge classes.

Validation in the service, mirroring `SetMilestoneAsync`:

- a `Key` that is not in the catalogue is refused, as an unknown milestone key is now;
- a free-text item with no `Label` is refused;
- `Done` without `DoneOn` defaults to today rather than failing;
- `Declined` requires a `DeclineReason`; `Other` requires `Reason` text;
- weeks outside 0–45, or `ToWeek < FromWeek`, are refused;
- `IndicativePrice` is taken from `DiagnosticTest.Price` when `TestId` is set and no price was sent.

### 6.1 These fields are confidential

`d29aa80` opened the module to every clinic login and made the sensitive
fields doctor-only: `GynecologyService` takes a `confidential` flag, leaves
those fields **out** of the answer rather than hiding them, and leaves them
untouched on save. Everything this spec adds belongs on the confidential
side of that line, and more clearly than most of what is already there:

| field | why |
|---|---|
| `GynecProfile.FamilyHistory` | names a condition in a *third party* — a sibling, a parent — who is not the patient and never consented to anything |
| `GynecProfile.Consanguineous` | sensitive in itself, and easily misused |
| `AntenatalTest.Reason`, `.Notes` | carry the history that justified the test, in free text |
| `AntenatalTest.DeclineReason` | **Cost** is a statement about the family's finances; see §2 |
| the test list itself | that NIPT or amniocentesis was advised implies a genetic concern. The list is confidential as a whole, not field by field |

So for a non-doctor `GetChartAsync` returns `Tests` and `Suggestions` as
**empty lists**, `FamilyHistory` and `Consanguineous` as null, and the three
write endpoints refuse outright rather than silently saving nothing — a
receptionist has no reason to be recording a genetic test, and a quiet
no-op would be worse than an error. `Restricted` on `GynecChart` already
tells the screen to say so.

---

## 7. The screen

`frontend/src/pages/GynecologyPage.tsx`, directly below the existing
Checklist table:

```
Additional for this patient                        [+ Add test]
───────────────────────────────────────────────────────────────
  Genetic counselling          11-14    Done
      Brother with a developmental condition (maternal side)
  NIPT (cell-free DNA)         10-+     Declined — cost     ₹ 18,000
  Fetal echocardiography       18-24    Advised

Consider offering:  [+ Indirect Coombs]  [+ Anti-D]
                    from Rh negative
```

- Status is a `select`, not a checkbox — four states, not two. The decline
  reason appears only when **Declined** is chosen.
- Suggestions sit as one-click chips above the table, each showing what
  raised it. Clicking adds the item with that text pre-filled as the reason.
- The Background form gains **Family history** (wide, placeholder
  *"Conditions in the family, either side"*) and **Consanguineous
  marriage**, as the same three-option select used for Rh and cycles —
  *Not recorded* must stay the default, because it is genuinely different
  from "no" and the patient may not wish to say.
- Reuse `Field`, `act`, `gyn-grid` and the badge classes; add `gyn-advised`
  and `gyn-declined` to `index.css` beside the existing `gyn-*` states.

---

## 8. The antenatal card

A second table under Checklist in `AntenatalCardDocument`, "ADDITIONAL
TESTS", columns ITEM / DUE / STATUS, printing declines in full ("Declined —
cost"). The point of the card is that the patient carries the record; what
was offered and turned down belongs on it as much as what was done.

Two limits:

- The card already redacts for a non-doctor printer. The new table follows
  the same rule — §6.1 — which falls out for free if it is built from the
  `GynecChart` the service returns, and breaks the moment anything reads the
  entity directly. Build it from the view.
- Do not print the family-history free text at all. It can name a sibling or
  a parent who is not the patient and did not consent to a document being
  carried around a waiting room. It stays on screen.

---

## 9. Tests

Matching the style of `ObstetricsTests` and `GynecologyTests`:

- a family history alone raises genetic counselling, and nothing else;
- age 35 raises NIPT; Rh negative raises Coombs and anti-D;
- an empty profile raises nothing at all;
- a test already on the chart is never suggested again — including when declined;
- `Declined` keeps the item visible and does not count as done;
- an unknown catalogue key is refused;
- a free-text item with no label is refused;
- **regression**: the routine eight and `CompletedMilestones` behave exactly as before when a pregnancy has optional tests;
- **confidentiality**, the set that matters most here: a non-doctor chart comes back with `Tests` and `Suggestions` empty and the two new profile fields null; each of the three write endpoints is refused for a non-doctor; and a non-doctor card print carries no additional-tests table. Put these beside the existing confidentiality tests rather than in a new file;
- the reflection test at `GynecologyTests.cs:79` walks every declared action and asserts the controller carries no policy of its own (`Assert.Null(policy.Policy)`), so the new endpoints are covered the moment they exist — but it will fail if you reach for `[Authorize(Policy = ...)]` on them. Enforce the doctor check with `Confidential`, as the rest of the controller does.

---

## 10. PCPNDT — settle this before shipping

NIPT, amniocentesis and CVS all reveal foetal sex. The module's existing
rule ("deliberately no field for the sex of a foetus anywhere") is necessary
but no longer sufficient once the chart records that these procedures were
advised or done:

- Under the PCPNDT Act a facility conducting prenatal diagnostic procedures
  must be registered for them and must maintain the prescribed records
  (Form F). **Does the clinic hold that registration?**
- If it does not, these three should appear in the catalogue as *refer out* —
  recorded as advised, with the referral, and never as something the clinic
  performed.
- Whatever is decided: no free-text field on this feature — `Reason`,
  `Notes`, `FamilyHistory` — may be used to carry foetal sex, and the UI
  should say so where a doctor types. Worth a short validation pass and a
  line in the user guide.

This is a question for the clinic and its legal advisor, not a coding
decision. It does not block building §§3–9; it blocks switching the three
procedures on.

---

## 11. Order of work

1. Entity, profile fields, `AppDbContext`, migration `AntenatalOptionalTests`.
2. `Obstetrics.OptionalTests` and `SuggestedTests`, with their tests — pure, fast, and the part worth getting right first.
3. Service: build the views, the three write methods, validation.
4. Controller and `types.ts`.
5. The screen.
6. The card.
7. `USER_GUIDE.md` §23 and the PDF.

Steps 1–4 are independent of 5–6 and could run in parallel if you want to
split it.

## 12. Open questions

1. The catalogue in §4 — which tests, which windows, which labels. Needs the clinician.
2. §10, before NIPT/amnio/CVS are switched on.
3. Should the indicative price come only from the clinic's own `DiagnosticTest` catalogue, or should a figure be typeable for tests sent elsewhere? This spec assumes both; say if you would rather it were only the former.
4. Should an optional test marked **Done** be billable from here — i.e. should adding it with a `TestId` be able to raise a diagnostic bill line? Out of scope as written, but it is the obvious next question.
