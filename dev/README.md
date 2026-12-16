# dev\ — the developer scripts

One script per routine job, so nobody (person or Claude session) rebuilds the commands by hand.
All are PowerShell, run from the repo root, and find the repo from their own location.

| Script | What it does |
|---|---|
| `Start-DevApi.ps1 [-Database x_loadtest] [-Port 5131] [-Release]` | Creates `sivayaanhms_localdev` if missing, runs the API on http://localhost:5130 in Development, migrating on startup. Keeps a JWT key in `dev\devapi.jwtkey` so restarts don't sign you out. CORS allows http://localhost:5173. Messaging (SivaCom) is forced off. The options run it on another local database (name must end `_localdev`, `_loadtest` or `_test`), another port, or a Release build. |
| `Run-Tests.ps1 [-Filter ...] [-SamplePdfs dir]` | `dotnet test` in **Release** (no clash with the running Debug API), printing only the summary and failures — each failing test with its message and line. `-SamplePdfs` makes document tests save their PDFs for a visual check. Exit code = test result. |
| `Run-BrowserTests.ps1 [-Calls] [-Filter ...]` | The browser suite (`backend\tests\SivayaanHMS.UatTests`): publishes the API, makes a throwaway database, starts Vite on its own port and drives a real browser through 15 scenarios, ~3 min. Nothing has to be running. `-Calls` runs only the count of API calls per screen and prints the table; it fails when a screen goes over its limit. |
| `Run-LoadTest.ps1 [-Quick] [-Clinics 50] [-Users 150] [-Seconds 60] [-P95LimitMs 800] [-Keep]` | Many clinics, many people at once: a throwaway `sivayaanhms_loadtest` database, a Release API on :5131, clinics registered through the API and filled with a year of data (`loadtest\seed.sql`), then `loadtest\probe.mjs` drives the busy screens and prints p50/p95/max per screen. **Fails on any error or a p95 over the limit.** `-Quick` ≈ 2 min. Run before a release that touches queries, indexes, search, reports or the dashboard. See `docs\PERFORMANCE.md`. |
| `desktop-import\build-reload-sql.mjs`, `build-register-sql.mjs` (node) | Moving a clinic from the desktop app: write a psql script that reloads its OPD + pharmacy data online from its desktop `.db` (full replace in one transaction, refuses if the clinic has started working online), and one that adds patients from a hand-kept Excel register. Both have `-v dryrun=1`. Output holds patient data — write it outside the repo. See `desktop-import\README.md`. |
| `Check-Frontend.ps1` | `tsc -b` then `oxlint` at 0 warnings. Stops on the first failure. |
| `Commit-Push.ps1 -Paths ... -MessageFile f` | Stages only the named paths (or `-All`), refuses secret files and secret patterns, commits, pushes (`-NoPush` to skip). |
| `Build-UserGuide.ps1` | Rebuilds `docs\USER_GUIDE.pdf` from `docs\USER_GUIDE.md` (Node + Microsoft Edge headless, A4). Commit the PDF with the guide. |
| `Build-Package.ps1 [-FrontendOnly] [-Since commit] [-Suffix plus]` | Needs a clean tree. Builds `backend\artifacts\SivayaanHMS-IIS-<date>-<commit>.zip` (API + Migrate-Database.ps1 + template + VERSION.txt + idempotent BOM-free `apply-pending-migrations.sql`) and `SivayaanHMS-Frontend-<date>-<commit>.zip`. VERSION.txt lists the commits and **new migrations** since the last package (`backend\artifacts\last-build.txt`). Carries the server's `appsettings.Production.json` over from the newest earlier IIS zip. |

## First-time setup on a new machine

1. PostgreSQL 16+ running locally; a role that may create databases.
2. Either put that login in `backend\src\SivayaanHMS.Api\appsettings.Local.json`:
   ```json
   { "Database": { "Host": "localhost", "Username": "me", "Password": "..." } }
   ```
   or copy `dev\dev.local.example.ps1` to `dev\dev.local.ps1` and fill it in. Both are git-ignored.
   Optionally list fragments of real production secrets in `$SecretPatterns` there, so
   `Commit-Push.ps1` refuses any commit containing them.
3. `cd frontend; npm install`
4. `dotnet tool install --global dotnet-ef` (for migrations and packages).
5. `.\dev\Start-DevApi.ps1`, then `cd frontend; npm run dev`, open http://localhost:5173 and
   register a clinic at `/register`.

## Typical loop

```powershell
.\dev\Start-DevApi.ps1            # terminal 1 (stop it before a Debug build / ef migrations add)
cd frontend; npm run dev          # terminal 2
# ... change code, check in the browser ...
.\dev\Run-Tests.ps1
.\dev\Check-Frontend.ps1
.\dev\Run-BrowserTests.ps1         # when a screen or its calls changed
# update docs\CHANGELOG.md (+ CLAUDE.md / PARITY / USER_GUIDE if affected)
.\dev\Commit-Push.ps1 -Paths backend,frontend/src,docs,CLAUDE.md -MessageFile msg.txt
.\dev\Build-Package.ps1           # when a release is wanted
```
