# Desktop → online: reload a clinic, onboard a paper register

Two generators (Node 22+, no packages; `node:sqlite` reads the desktop file). Each writes a
plain psql script, BOM-free, that the clinic's admin runs against the **online** database during
a quiet hour. Neither touches anything until it is run, and both have a rehearsal mode.

| Script | For | Input |
|---|---|---|
| `build-reload-sql.mjs <ShivayaanHMS.db> <out.sql>` | A clinic that kept using the desktop app after its first migration. Replaces its OPD + pharmacy data online with the desktop file. | The desktop SQLite file (`ShivayaanHMS.db`) |
| `build-register-sql.mjs <register.xlsx> <out.sql> <report.csv>` | Patients written in an Excel register before the software. Adds them as patients. | First sheet with columns date, name, age, phone |

Generated files hold patients' names and phones. Write them **outside the repo** and never commit them.

## Running the scripts (on the server, after a backup — `docs/DATABASE_RELEASES.md`)

```powershell
# rehearse: everything runs, the totals are printed, then it rolls back
psql -h <host> -U <user> -d sivayaanhms -v clinic=<clinic code> -v dryrun=1 -f 1-reload-....sql
# for real
psql -h <host> -U <user> -d sivayaanhms -v clinic=<clinic code> -f 1-reload-....sql
psql -h <host> -U <user> -d sivayaanhms -v clinic=<clinic code> -v gender=3 -f 2-register-....sql
```

`clinic` is the clinic code (Tenants.Slug). Order matters: **reload first, register second**.
Run the reload again after the register and it refuses, because the register patients are online-only.

## Reload: why a full replace, not "insert this week's rows"

The desktop file is complete: every patient, visit, bill and stock movement since day one. A
week's work also *changes* old rows: stock on hand in every batch sold from, patients edited, the
number counters. Inserting only new rows would leave stock wrong, so the reload swaps the whole set
in one transaction.

- **Replaced** (deleted for the clinic, then inserted from the file, ids kept): Patients, Visits,
  PrescriptionItems, Sales, SaleItems, Products, VendorProductCodes, Batches, StockEntries,
  StockEntryItems, StockAdjustments.
- **Kept as they are online:** doctors (a desktop doctor is matched by id, then by name; inserted
  only if missing), users and logins, settings, specialities, every shared master, audit log, and
  any medicine added online that the desktop file does not have.
- **Counters** are set to at least the desktop's last numbers, so the next bill continues the series.
- Columns the desktop does not have: `TokenCode` = the token number (as the `CaseProceduresDoctorTokens`
  migration did for old visits), `FeeConcession` 0, product `SearchKey`/`NearKey` computed as
  `Product.KeyFor`/`NearKeyFor` do, a fresh `RowVersion`.

**It refuses, and changes nothing,** when the online clinic has anything the file does not:
- a patient, visit, bill or stock entry whose number is not in the file, or is in it for a different
  person, day or amount;
- a stock batch the file never had;
- a row in any other table (dental, lab, vaccination, appointments, IP, …) pointing at the patients,
  visits, medicines or batches about to be replaced. This is found from the database's foreign
  keys, so a new module is covered automatically.

Any of these means the clinic has started working online. To see exactly what, generate the
read-only check (`build-reload-sql.mjs <db> <check.sql> --diagnose`). It lists each such record with
who entered it and when, beside the desktop record that has the same number.

- **Trial entries:** pass their numbers to the reload, e.g.
  `-v discard=P00123,V00120,INV00456`. Only those numbers are excused, each must exist online
  (a typo stops the run), each is shown and written to the audit log (module "Migration",
  Reports → Cancellations), and they go with the old copy. Rows in other modules still stop it.
- **Real work:** don't reload; build a delta.

**Ids.** The desktop's record ids are kept, so a later reload finds the same rows. If another
clinic in the database already holds an id (a rehearsal copy, for instance), that row gets a new
id and every link to it follows. Every delete is limited to the clinic being reloaded.

At the end it checks that every desktop row is online, then prints the before and after counts and
the counters. Rehearsed on `sivayaanhms_localdev`: Twinkle's file (828 patients, 897 bills) loads
in seconds. Stock units, sales and fee totals matched the desktop exactly, and a second run over the
first gives the same result.

## Register: rules

- **One patient per phone + name:** a child seen on many dates is one patient; siblings sharing a
  parent's phone stay separate.
- **Skipped** when the clinic already has a patient with the same last 10 phone digits and the same
  name letters, so a second run adds nothing.
- **Age:** the one written at the latest visit, carried forward to today; date of birth is left empty.
  Typed units are read loosely (`yersa`, `dadys`, `montha`…).
- **Unusable dates** (years before 2024, future dates) don't carry the age forward. The registration
  date is the first visit date.
- **Phone:** digits only. A leading 0 or 91 on an 11/12-digit number is dropped. Anything else that
  isn't 10 digits is kept as written and listed in the report.
- **Sex:** the register has none. Every patient gets `-v gender=` (1 male, 2 female, 3 other;
  default 3), to be put right at the next visit.
- **Numbers** continue the clinic's patient counter, which is locked while the script runs.
- **No visits are created:** the register has no doctor, fee or diagnosis.
- **The report CSV** lists every row merged, skipped or imported with a doubtful value, for the clinic to check.
