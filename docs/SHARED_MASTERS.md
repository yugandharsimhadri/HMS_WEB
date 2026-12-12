# Shared masters

Lists that are the same for every clinic are kept **once**, not copied into each clinic.
A clinic sees the shared rows beside its own, can add its own, and — where the master
allows — switch a shared row off for itself. It can never change or delete a shared row.
The platform admin maintains them (platform console → **Shared masters**; a separate admin
portal later, on the same database and the same service).

Why: one place to fix a mistake (a wrong GST rate, a supplier's new file layout) instead of
fifty, nothing drifting apart, and new clinics start with everything without a copy step.
Disk space was never the reason — it is correctness and upkeep.

## How it works

| Piece | Where |
|---|---|
| A master opts in by implementing `ISharedMaster` | `Core/SharedMasters.cs` |
| A shared row's `TenantId` is `SharedMasters.Owner` (`Guid.Empty`, no clinic) | same |
| Every clinic reads its own rows **and** the shared ones — the query filter for `ISharedMaster` types is `TenantId == clinic OR TenantId == no clinic` | `AppDbContext.SetTenantAndSoftDeleteFilter` |
| Only `PlatformTenantContext` may add, change or delete a shared row; any other context gets `SharedMasters.ReadOnlyMessage` on save | `AppDbContext.Stamp` |
| The platform's maintenance | `Data/SharedMasterService.cs`, `Api/Controllers/PlatformMastersController.cs` (PlatformAdmin policy), `frontend/src/pages/PlatformMastersPanel.tsx` |
| Seeders make the shared rows exist through `db.ForSharedMasters()`, whatever context they are handed | e.g. `ImportProfileSeeder` |

**Why not "no clinic may write"?** A request with no clinic at all (not signed in) also
runs as `Guid.Empty`. So the guard is about *who* writes, not the TenantId: only the
explicit platform context. `SharedMasterTests.A_request_with_no_clinic_cannot_add_a_shared_row`
proves it.

**History never changes.** Records keep their own copy of what they used (a bill line keeps
the medicine's name and rate; a stock entry keeps the import format's name), so correcting a
shared row never rewrites an old invoice.

## Rules for adding a master to it

1. Implement `ISharedMaster` on the entity. No schema change — the table is the same.
2. A data migration: promote one copy of each built-in row to shared, re-point anything that
   referenced the clinics' copies by id, then remove the copies. Copies a clinic **edited**
   stay as that clinic's own (and, where the master has an on/off, the shared row is switched
   off for that clinic). Test it by migrating to the previous migration, inserting copies,
   then migrating (`SharedMasterTests.The_migration_turns_every_clinics_copy_into_one_shared_set`).
3. The seeder writes through `ForSharedMasters()`; provisioning a clinic no longer copies.
4. Screens show a shared row as read-only ("kept by Sivayaan").
5. Unique indexes on the master stay `(TenantId, ...)`: shared rows are unique among
   themselves; a clinic's own row with the same name as a shared one is the clinic's choice.

## Phases

| # | Master | State |
|---|---|---|
| 1 | Supplier import formats | **Done** (`SharedImportProfiles` migration). Clinics could only read them, so no per-clinic on/off. |
| 2 | Vaccine schedule (IAP) | Next. Needs a per-clinic on/off (clinics switch doses off today) and re-pointing vaccination records. |
| 3 | Medicine master | Shared catalogue + the clinic's own medicines; stock, batches and prices stay per clinic. |
| 4 | Pathology analytes, diagnostic tests, dental procedures | Shared names and ranges; **prices per clinic**. |
| — | X-ray images | Not a master: moved out of the database to files (`<deployment>\docs\<clinic code>\`). |
| — | Duplicate patients | Not a master: warning at registration + merge tool. |
