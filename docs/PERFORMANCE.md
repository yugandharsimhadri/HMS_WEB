# Performance and capacity

How Sivayaan HMS stays quick with many clinics on one server, what to check before a
release, and how to grow the server. Written after the load review of 2026-12-11, when
the platform was heading for 50+ hospitals on one VM (API and PostgreSQL together).

## The rules (code review checks these)

1. **Every index on a clinic table starts with `TenantId`** — dates, names, statuses alike.
   Every query is one clinic's (the global filter adds `TenantId = ...`), so an index led
   by a date or a name makes each clinic read every clinic's rows — 50× the work at 50
   clinics (a medicine search for "para" walked 62,557 other clinics' rows to find 50).
   Write `e.HasIndex(x => new { x.TenantId, x.BillDate })`, never `e.HasIndex(x => x.BillDate)`.
   Only an index led by a link (`PatientId`, `AdmissionId` — already one clinic's) or a
   unique one (a login name) may start otherwise. The test
   `ScaleTests.Clinic_table_indexes_start_with_the_clinic_or_a_link` fails the build if one slips in.
2. **"Anywhere in the text" search (`LIKE '%term%'`) needs a trigram index, led by the
   clinic.** An ordinary index cannot answer it. Patients (name, phone, number) and
   medicines (name, generic, maker, strength, rack) have `pg_trgm` GIN indexes on
   `("TenantId", lower(col))` (`btree_gin` makes the uuid part possible), made in the
   `ScaleIndexes` migration — EF cannot model them, so a new searchable column gets its
   `CREATE INDEX ... USING gin ("TenantId", lower("Col") gin_trgm_ops)` in a migration the same way.
3. **Never read a table into the API to filter it in C#.** Let the database answer. The
   phone search used to read every patient of the clinic on each keystroke. Now the
   database keeps each number's digits backwards (`Patients.PhoneDigitsReversed`), so
   "the number ends with what was typed" is a "starts with" on the index
   `(TenantId, PhoneDigitsReversed text_pattern_ops)`. Shape a search so an index can
   answer it, then check with `EXPLAIN ANALYZE` on the load-test database (`-Keep`).
4. **Don't `Include` what you don't use.** `PharmacyService.GetSalesAsync(..., withItems: false)`
   for totals; a month of bills with their lines is several times the rows.
5. **Don't fan out without a limit.** Each running query holds a pooled connection. The
   dashboard runs its queries at most 3 at a time (`DashboardParallelism`); all thirteen
   at once took the whole pool when a few people opened it together.
6. **Reports cover at most a year** (`ReportRangeLimitAttribute`, 366 days — a leap
   financial year fits). A report reads its range into memory to build the rows.
7. **Settings are cached per clinic for 30 seconds** (`SettingsCache`) and dropped the
   moment any setting is saved through `AppDbContext`. Read them through
   `SettingsService`, and write them through `AppDbContext` (not raw SQL) so the cache
   hears about it.
8. **The Enterprise Admin watch adds no database work to a clinic request.** Requests,
   refusals and sign-ins are counted in memory (`EnterpriseWatch`) and saved once a minute
   by `EnterpriseWatchWorker`; records per user are recounted every 15 minutes from the rows'
   own `CreatedAt` / `CreatedByUserId`, one clinic at a time through the `(TenantId, CreatedAt)`
   index each counted table has. Anything new it watches follows the same pattern: never a
   write, a query or an await on the request path (docs/architecture/ENTERPRISE_ADMIN.md).

## Before a release: the load test

```powershell
.\dev\Run-LoadTest.ps1 -Quick     # ~2 minutes: 10 clinics, 2 months, 40 people
.\dev\Run-LoadTest.ps1            # ~10+ minutes: 50 clinics, a year, 150 people
```

It makes a throwaway database (`sivayaanhms_loadtest`), starts a Release API on port
5131, registers the clinics through the API, fills them with SQL (`dev\loadtest\seed.sql`:
20,000 patients, 3,000 medicines, a year of 60 OPD visits and 40 three-line bills a day,
each clinic), then has the people use the busy screens — queue, patient and medicine
search, settings, the waiting-room board, dashboard, a month's day book and
collections — with a short pause
between clicks, like a person. Every screen's p50 / p95 / max and errors are printed.
**It fails on any error, any `fail:` in the API's log, or a screen's p95 over 800 ms**
(`-P95LimitMs`). Your dev API on 5130 can stay running; don't run it while
`Run-Tests.ps1` builds (both build the API in Release).

Run it for any change to queries, indexes, the dashboard, reports or search. When it
fails: the slow screen tells you where to look; `-Keep` leaves the database so you can
`EXPLAIN ANALYZE` the query against a full clinic.

### Results, 2026-12-11 (developer laptop, 8 cores, API and PostgreSQL together)

Before any fix, 40 dashboards opened at once: **2 failed** ("remaining connection slots
are reserved") and the rest took up to 2.1 s.

The full run (50 clinics × 20,000 patients, 3,000 medicines, a year of 60 visits and 40
bills a day each — 1M patients, 1.1M visits, 730k bills, 2.2M bill lines; 150 people for
60 s), p50 / p95 in ms, as each fix went in:

| Screen | Pool cap + date indexes | + phone index, clinic-first name & trigram indexes | + reports read only what they show |
|---|---|---|---|
| OPD queue | 387 / 1,195 | 33 / 161 | **14 / 54** |
| Patient search (name) | 370 / 1,275 | 22 / 133 | **10 / 38** |
| Patient search (phone) | 3,647 / 6,602 | 31 / 183 | **14 / 49** |
| Medicine search | 519 / 1,612 | 37 / 162 | **17 / 58** |
| Dashboard | 1,109 / 2,672 | 44 / 264 | **21 / 59** |
| Day book (a month) | 1,838 / 3,125 | 1,764 / 3,831 | **94 / 607** |
| Collections (a month) | 3,471 / 6,750 | 528 / 1,356 | **43 / 164** |
| Requests / second | 97 | 225 | **280** |

No errors in any run. Lesson: one slow query (the phone scan) saturates the machine and
makes *every* screen slow — the queue went from 387 ms to 14 ms without being touched.
The month day book is the heaviest screen left (it returns ~1,200 rows).

## Connections — the first thing that runs out

- The API holds at most `Database:MaxPoolSize` connections (default **50**). It is now
  applied to a full `Database:ConnectionString` too, unless the string sets its own
  `Maximum Pool Size` — before, such a string got Npgsql's 100, which is *all* of a default
  PostgreSQL server's `max_connections`, and a burst made the server refuse connections
  instead of the API queueing them.
- Keep **(MaxPoolSize × number of API processes) + 20 ≤ PostgreSQL `max_connections`**. The
  20 is for migrations, backups and a person with `psql`. One API at 50 on a default server
  (100) fits.
- With a second API server, either raise `max_connections` or put **PgBouncer**
  (transaction pooling) in front of PostgreSQL and point both APIs at it.
- Check what is connected: `SELECT application_name, state, count(*) FROM pg_stat_activity GROUP BY 1, 2;`
  (the API shows as `SivayaanHMS`).

## PostgreSQL on the VM

Defaults are sized for a tiny machine (128 MB of shared buffers). For a VM that runs both
the API and PostgreSQL, in `postgresql.conf` (then restart PostgreSQL):

| Setting | 8 GB VM | 16 GB VM | Why |
|---|---|---|---|
| `shared_buffers` | 2GB | 4GB | ~25% of RAM: the working set stays in memory |
| `effective_cache_size` | 5GB | 10GB | tells the planner the OS cache is there |
| `work_mem` | 16MB | 32MB | sorts for reports without spilling to disk |
| `maintenance_work_mem` | 512MB | 1GB | faster index builds and vacuum |
| `random_page_cost` | 1.1 | 1.1 | SSD disks |
| `max_connections` | 100 | 150 | see above |
| `shared_preload_libraries` | `'pg_stat_statements'` | same | find slow queries (below) |

After a restart, once: `CREATE EXTENSION IF NOT EXISTS pg_stat_statements;` — then the
slowest queries are
`SELECT calls, round(mean_exec_time) AS ms, query FROM pg_stat_statements ORDER BY total_exec_time DESC LIMIT 20;`

### pg_trgm (search indexes)

The `ScaleIndexes` migration creates the `pg_trgm` and `btree_gin` extensions (both trusted
since PostgreSQL 13: the database owner may create them) and the search indexes. If the
server will not allow one, the migration still succeeds and search works, only slower; it
prints `pg_trgm could not be created` or `btree_gin could not be created`. A superuser can
then, in the clinic database:

```sql
CREATE EXTENSION IF NOT EXISTS pg_trgm;
CREATE EXTENSION IF NOT EXISTS btree_gin;
-- without btree_gin the indexes were made across all clinics: drop them first
-- (DROP INDEX IF EXISTS "IX_Patients_Name_trgm"; ... - the names are in the file below),
-- then run the DO $trgm$ ... $trgm$; block from
-- backend/src/SivayaanHMS.Data/Migrations/*_ScaleIndexes.cs
```

## Watching production

- Every request is logged with its time: `GET /api/dashboard -> 200 in 1156 ms by user`.
  Look for anything over 2 s, and any `fail:` or 5xx — a connection refusal shows as
  `53300: remaining connection slots are reserved`.
- `pg_stat_activity` for connections, `pg_stat_statements` for slow queries.
- Disk: X-ray images are stored inside the database (`DentalXrayImages.Data`), so the
  database and its backups grow with every image. Watch its size
  (`SELECT pg_size_pretty(pg_database_size(current_database()));`); moving the images to
  disk or blob storage is the next step when it gets large (planned, not done).

## Growing the server, in order

1. **Tune PostgreSQL** (above) and keep the load test green. One VM with 4–8 cores and
   16 GB comfortably serves 50 clinics of this size.
2. **Move PostgreSQL to its own VM** (or a managed PostgreSQL) when the VM's CPU stays over
   ~60% in clinic hours. Nothing in the app changes: only `Database:Host`.
3. **Add API servers behind a load balancer.** The API keeps no state between requests
   (JWT sign-in; no background jobs inside it), so a second copy just works. Put PgBouncer
   in front of PostgreSQL first (connections, above). A settings change reaches the other
   servers within the 30-second cache lifetime.
4. **Backups**: nightly `pg_dump` plus WAL archiving for point-in-time restore — see
   DATABASE_RELEASES.md § 5.

---

## History: the first performance pass (23 Aug 2026, one clinic, SQLite)

Kept for the record. The engine has since moved to PostgreSQL and the app to many
clinics on one server; the lessons (aggregate in the database, never load a table to
filter it, bound every query) are the rules above.

A performance pass on 23 Aug 2026, against a seeded two-year clinic dataset.

### Method

The shipped dev database held 3 patients and 1 sale, on which everything is
fast and nothing is revealed. So the first step was a realistic volume:

| Table | Rows |
|---|---|
| Patients | 5,003 |
| Visits | 21,540 |
| Sales | 10,915 |
| SaleItems | 37,519 |
| Batches | 1,677 |
| DiagnosticBills | 2,880 |
| DiagnosticBillItems | 7,262 |

Two years of a clinic seeing about 30 patients and taking about 15 pharmacy
bills a day. Every figure below is a median of 9 runs after 3 warm-up calls,
against that dataset on SQLite.

### Results

| Endpoint | Before | After | |
|---|---|---|---|
| GST summary, 1 year | **1,198 ms** | **110 ms** | 10.9x |
| Reminders | 184 ms / 757 KB | 37 ms / 54 KB | 5x / 14x smaller |
| Low stock report | 31 ms | 6 ms | 5x |
| Diagnostics report, 1 year | 114 ms | 32 ms | 3.6x |
| Part packs | 21 ms | 6 ms | 3.4x |
| Patients search | 32 ms | 9 ms | 3.5x |
| Schedule H1, 1 year | 8.4 ms | 3.7 ms | 2.3x |
| Stock to reconcile | 38 ms | 20 ms | 1.9x |
| Dashboard | 168 ms | 126 ms | 1.3x |

Payloads, measured separately because the endpoints are new:

| | Before | After | |
|---|---|---|---|
| Medicine picker (consultation) | 1,780,634 B | 82,013 B | 21.7x |
| Look up one product by id | 1,780,634 B | 3,832 B | 465x |

Under concurrent mixed load (queue, counter search, dashboard, patient
search, day book, reminders):

| Users | Before | After |
|---|---|---|
| 4 | 62.5 req/s, p99 354 ms | 76.7 req/s, p99 205 ms |
| 8 | 44.8 req/s, p99 1,122 ms | 75.7 req/s, p99 432 ms |
| 16 | 48.8 req/s, p99 1,834 ms | 84.9 req/s, p99 693 ms |

Throughput used to *fall* as users arrived — 62, then 45, then 49. It now
holds and climbs: 77, 76, 85, with p99 at sixteen users cut by 2.6x. No
errors at any level.

A control run confirmed the load generator was not the ceiling: against a
trivial endpoint it sustained 914 req/s.

### What was actually wrong

**Aggregates were computed in memory.** The GST summary loaded a financial
year of sales *with every line item* — 5,433 bills and 18,710 lines — and
grouped them in C# to produce five rows. The dashboard did the same for
fourteen days across three modules; the diagnostics report did it for a
year. All four now group in the database and carry back only the answer.

**The reminder call sheet had no lower bound.** `GetDueRemindersAsync` asked
for follow-ups before a cutoff and nothing else, so it returned every
follow-up ever recorded — 2,556 rows reaching back to September 2024,
presented as due. That is a correctness bug that happened to also be slow: a
follow-up missed eighteen months ago is not a call the front desk is about
to make, it is noise burying the ones that are. There is now a six-week
grace window, and the query returns 183 rows.

**Low stock loaded 46x what it needed.** It pulled all 231 active products
with all 1,677 batches, then filtered on a computed property in memory to
find the 5 that were low — on every dashboard load. The comparison is the
same arithmetic; it now happens where the rows are.

**Revenue-by-day scanned every visit.** `FeePaidOn` had no index, so the
dashboard daily takings did a full scan of 21,540 rows. Revenue is counted
on the day a fee was *paid*, which is a different column from the one that
was indexed. Added, with an index on `FollowUpOn` for the reminder query.

**The pharmacy counter downloaded the catalogue to look up one row.**
`products?take=1000` returns every product with every batch — 1.78 MB — and
the counter called it to find a single product by id on every quantity edit,
and again to match a prescription. There is now a single-product endpoint
and a lean catalogue that omits batch history for callers that only pick by
name.

**The dashboard made eleven sequential round trips.** All reads, none
depending on another. They are issued together now, so the page waits for
the slowest rather than the sum — which is most of the concurrency
improvement above. *(December 2026: still together, but at most three at a
time — all at once used up the connection pool under many clinics; see the
rules above.)*

### Correctness, checked after every rewrite

Aggregation moved from C# to SQL is exactly the kind of change that can be
fast and wrong, so each was checked against the database directly:

- GST slabs match a direct `GROUP BY` to the paisa, and CGST + SGST still
  equals the GST collected — the away-from-zero halving rule survived.
- The dashboard donut still sums to exactly its own KPI tile
  (7,800 + 202,186 + 3,817.49 = 213,803.49).
- The reminder window returns only rows inside it, verified against the
  computed bounds.

### A caveat on the numbers

The baseline was measured with a defect in the *seed data*, not the
application: EF Core stores GUIDs as uppercase text and the seeding script
wrote lowercase, so the case-sensitive comparison in SQLite made every
lookup-by-id miss. `visits/by-patient` therefore returned an empty result in
the baseline run and is not comparable with its final figure. It was
corrected before the final measurement, and no application code was
involved.

### Not done

- **`products?take=500` and `take=1000` still exist** and still return
  1.78 MB for callers that genuinely want batches. The three wasteful
  callers were moved off; the endpoint itself is unchanged.
- **The stock register is 267 KB** because it is a full stock dump — 1,677
  rows is what it is for. It materialises entities rather than projecting,
  which is worth doing if it ever becomes a complaint.
- **SQLite is the ceiling.** WAL is already on. Past roughly this volume the
  answer is a different engine, which `SAAS_MIGRATION.md` already flags as
  revisitable.
