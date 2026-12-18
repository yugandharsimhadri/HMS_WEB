using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;

namespace SivayaanHMS.Data.Enterprise;

/// <summary>
/// Counts the records each clinic user created, per kind and per 15-minute slot, from the rows'
/// own CreatedAt and CreatedByUserId - which every row has carried since login existed. Run by
/// the API's watch worker every 15 minutes; nothing on a clinic's save path changes for it.
///
/// Each run recounts from a little before the newest slot it has (two hours, which covers a
/// worker that was late) to now, deleting and re-inserting those slots, so a run is safe to
/// repeat and a missed run is caught up by the next. With nothing counted yet it counts the
/// whole <see cref="Keep"/> window. The counting reads one clinic at a time through the
/// (TenantId, CreatedAt) index of each table.
///
/// Soft-deleted rows are left out, as the clinic itself leaves them out.
/// </summary>
public sealed class EnterpriseRollup(DbContextOptions<AppDbContext> options)
{
    /// <summary>How long the 15-minute counts, presence and issues are kept: long enough for the 30-day view.</summary>
    public static readonly TimeSpan Keep = TimeSpan.FromDays(35);

    /// <summary>How long sign-in attempts are kept.</summary>
    public static readonly TimeSpan KeepSignIns = TimeSpan.FromDays(180);

    /// <summary>How far back each run recounts from the newest slot it already has.</summary>
    public static readonly TimeSpan Overlap = TimeSpan.FromHours(2);

    /// <summary>The kinds of record counted, and the table each comes from - the same ten the console's Usage tab counts.</summary>
    public static readonly IReadOnlyList<(string Kind, Type Type)> Kinds =
    [
        ("Patients", typeof(Patient)), ("Visits", typeof(Visit)), ("Appointments", typeof(Appointment)),
        ("PharmacyBills", typeof(Sale)), ("DiagnosticBills", typeof(DiagnosticBill)), ("LabOrders", typeof(LabOrder)),
        ("ProcedureBills", typeof(ProcedureBill)), ("DentalCases", typeof(DentalCase)), ("Vaccinations", typeof(VaccinationRecord)),
        ("Admissions", typeof(Admission)),
    ];

    /// <summary>Recounts up to <paramref name="now"/>. Returns the first slot it recounted.</summary>
    public async Task<DateTime> RefreshAsync(DateTime now, CancellationToken ct = default)
    {
        await using var db = new TenantScopedDbContextFactory(options, Guid.Empty).CreateDbContext();

        var oldest = EnterpriseWatch.SlotOf(now - Keep);
        var newest = await db.EnterpriseActivity.MaxAsync(a => (DateTime?)a.BucketStart, ct);
        var from = newest is null ? oldest : EnterpriseWatch.SlotOf((newest.Value < now ? newest.Value : now) - Overlap);
        if (from < oldest) from = oldest;

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.EnterpriseActivity.Where(a => a.BucketStart >= from).ExecuteDeleteAsync(ct);

        foreach (var (kind, type) in Kinds)
        {
            // The table name comes from the model, never from input. The id is made in SQL
            // without gen_random_uuid(), which older PostgreSQL versions do not have.
            var table = db.Model.FindEntityType(type)!.GetTableName();
            var sql = $"""
                INSERT INTO "EnterpriseActivity" ("Id", "TenantId", "UserId", "BucketStart", "Kind", "Count")
                SELECT md5(random()::text || clock_timestamp()::text || r.u::text)::uuid, t."Id", r.u, r.slot, {"{1}"}, r.n
                FROM "Tenants" t
                CROSS JOIN LATERAL (
                    SELECT COALESCE(x."CreatedByUserId", '00000000-0000-0000-0000-000000000000'::uuid) AS u,
                           date_trunc('hour', x."CreatedAt")
                             + floor(date_part('minute', x."CreatedAt") / 15) * interval '15 minutes' AS slot,
                           count(*)::int AS n
                    FROM "{table}" x
                    WHERE x."TenantId" = t."Id" AND x."CreatedAt" >= {"{0}"} AND NOT x."IsDeleted"
                    GROUP BY 1, 2
                ) r
                """;
            await db.Database.ExecuteSqlRawAsync(sql, [EnterpriseWatch.Timestamp("from", from), kind], ct);
        }

        await tx.CommitAsync(ct);
        return from;
    }

    /// <summary>Removes counts older than <see cref="Keep"/> and sign-ins older than <see cref="KeepSignIns"/>.</summary>
    public async Task PruneAsync(DateTime now, CancellationToken ct = default)
    {
        await using var db = new TenantScopedDbContextFactory(options, Guid.Empty).CreateDbContext();
        var before = EnterpriseWatch.SlotOf(now - Keep);
        await db.EnterpriseActivity.Where(a => a.BucketStart < before).ExecuteDeleteAsync(ct);
        await db.EnterprisePresence.Where(a => a.BucketStart < before).ExecuteDeleteAsync(ct);
        await db.EnterpriseIssues.Where(a => a.BucketStart < before).ExecuteDeleteAsync(ct);
        var signInsBefore = now - KeepSignIns;
        await db.EnterpriseSignIns.Where(s => s.At < signInsBefore).ExecuteDeleteAsync(ct);
    }
}
