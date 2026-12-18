using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SivayaanHMS.Core;

namespace SivayaanHMS.Data.Enterprise;

/// <summary>
/// What a clinic's users are doing, counted in memory on the request path and saved once a
/// minute by the API's watch worker - so a clinic request never waits on the database for it,
/// and a failure here never fails a clinic request.
///
/// Only counts, times and screen names: who was using the application in which 15-minute slot,
/// how many requests, from what kind of screen; how many refusals and failures, in which
/// endpoint; how each sign-in ended. Never a request's body, a record or a rule's message.
///
/// Best effort on purpose. Counts waiting to be saved are lost if the API stops between two
/// saves (at most a minute), and dropped rather than kept growing if the database stays away.
/// </summary>
public sealed class EnterpriseWatch(DbContextOptions<AppDbContext> options, ILogger<EnterpriseWatch> logger)
{
    /// <summary>The size of one slot: what 4 hours is cut into, and what every count is filed under.</summary>
    public static readonly TimeSpan Slot = TimeSpan.FromMinutes(15);

    /// <summary>The start of the 15-minute slot <paramref name="at"/> falls in.</summary>
    public static DateTime SlotOf(DateTime at) => new(at.Ticks - at.Ticks % Slot.Ticks, at.Kind);

    /// <summary>
    /// A time for raw SQL, typed as the database keeps it: clinic-local, no zone ("timestamp
    /// without time zone", like every date in this application). Untyped, Npgsql sends a
    /// DateTime as "with time zone" and refuses anything but UTC; EF's own saves know the column.
    /// </summary>
    public static Npgsql.NpgsqlParameter Timestamp(string name, DateTime at)
        => new(name, NpgsqlTypes.NpgsqlDbType.Timestamp) { Value = DateTime.SpecifyKind(at, DateTimeKind.Unspecified) };

    /// <summary>More waiting than this and new counts are dropped: the database has been away a while.</summary>
    private const int MaxWaiting = 50_000;

    private readonly record struct SeenKey(Guid TenantId, Guid UserId, DateTime Slot);
    private sealed class Seen { public int Requests; public DateTime LastAt; public ClientDevice Device; }
    private readonly record struct IssueKey(Guid TenantId, Guid UserId, DateTime Slot, WatchIssueKind Kind, string Area);

    private readonly Lock _gate = new();
    private Dictionary<SeenKey, Seen> _seen = [];
    private Dictionary<IssueKey, int> _issues = [];
    private List<EnterpriseSignIn> _signIns = [];

    /// <summary>A phone, a tablet or a computer, from the browser's User-Agent.</summary>
    public static ClientDevice DeviceOf(string? userAgent)
    {
        if (string.IsNullOrEmpty(userAgent)) return ClientDevice.Desktop;
        if (userAgent.Contains("iPad", StringComparison.OrdinalIgnoreCase) || userAgent.Contains("Tablet", StringComparison.OrdinalIgnoreCase))
            return ClientDevice.Tablet;
        if (userAgent.Contains("Mobi", StringComparison.OrdinalIgnoreCase) || userAgent.Contains("iPhone", StringComparison.OrdinalIgnoreCase))
            return ClientDevice.Phone;
        // An Android browser without "Mobile" is a tablet.
        return userAgent.Contains("Android", StringComparison.OrdinalIgnoreCase) ? ClientDevice.Tablet : ClientDevice.Desktop;
    }

    /// <summary>A signed-in clinic user made a request.</summary>
    public void Saw(Guid tenantId, Guid userId, ClientDevice device, DateTime at)
    {
        var key = new SeenKey(tenantId, userId, SlotOf(at));
        lock (_gate)
        {
            if (!_seen.TryGetValue(key, out var seen))
            {
                if (Waiting >= MaxWaiting) return;
                _seen[key] = seen = new Seen();
            }
            seen.Requests++;
            if (at >= seen.LastAt) { seen.LastAt = at; seen.Device = device; }
        }
    }

    /// <summary>A clinic user was refused (a rule said no) or the server failed, in <paramref name="area"/>.</summary>
    public void Issue(Guid tenantId, Guid userId, WatchIssueKind kind, string area, DateTime at)
    {
        area = area.Length > 120 ? area[..120] : area;
        var key = new IssueKey(tenantId, userId, SlotOf(at), kind, area);
        lock (_gate)
        {
            if (!_issues.ContainsKey(key) && Waiting >= MaxWaiting) return;
            _issues[key] = _issues.GetValueOrDefault(key) + 1;
        }
    }

    /// <summary>A sign-in at a real clinic ended. <paramref name="userId"/> is Guid.Empty when the
    /// name matched no account - and then the name is not kept, since what people type into a
    /// name box by mistake is sometimes their password.</summary>
    public void SignIn(Guid tenantId, Guid userId, string username, SignInOutcome outcome, ClientDevice device, DateTime at)
    {
        var name = userId == Guid.Empty ? string.Empty : username.Trim();
        lock (_gate)
        {
            if (Waiting >= MaxWaiting) return;
            _signIns.Add(new EnterpriseSignIn
            {
                TenantId = tenantId, UserId = userId, Username = name.Length > 150 ? name[..150] : name,
                At = at, Outcome = outcome, Device = device,
            });
        }
    }

    private int Waiting => _seen.Count + _issues.Count + _signIns.Count;

    /// <summary>Saves what is waiting, in one transaction. Throws if the database fails; what was
    /// taken for this save is then gone (logged), and counting carries on.</summary>
    public async Task FlushAsync(CancellationToken ct = default)
    {
        Dictionary<SeenKey, Seen> seen;
        Dictionary<IssueKey, int> issues;
        List<EnterpriseSignIn> signIns;
        lock (_gate)
        {
            if (Waiting == 0) return;
            (seen, _seen) = (_seen, []);
            (issues, _issues) = (_issues, []);
            (signIns, _signIns) = (_signIns, []);
        }

        try
        {
            await using var db = new TenantScopedDbContextFactory(options, Guid.Empty).CreateDbContext();
            await using var tx = await db.Database.BeginTransactionAsync(ct);

            foreach (var (k, v) in seen)
            {
                var device = v.Device.ToString();
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO "EnterprisePresence" ("Id", "TenantId", "UserId", "BucketStart", "LastAt", "Requests", "Device")
                    VALUES ({Guid.NewGuid()}, {k.TenantId}, {k.UserId}, {Timestamp("slot", k.Slot)}, {Timestamp("last", v.LastAt)}, {v.Requests}, {device})
                    ON CONFLICT ("TenantId", "UserId", "BucketStart") DO UPDATE SET
                        "Requests" = "EnterprisePresence"."Requests" + EXCLUDED."Requests",
                        "Device" = CASE WHEN EXCLUDED."LastAt" >= "EnterprisePresence"."LastAt" THEN EXCLUDED."Device" ELSE "EnterprisePresence"."Device" END,
                        "LastAt" = GREATEST("EnterprisePresence"."LastAt", EXCLUDED."LastAt")
                    """, ct);
            }

            foreach (var (k, count) in issues)
            {
                var kind = k.Kind.ToString();
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO "EnterpriseIssues" ("Id", "TenantId", "UserId", "BucketStart", "Kind", "Area", "Count")
                    VALUES ({Guid.NewGuid()}, {k.TenantId}, {k.UserId}, {Timestamp("slot", k.Slot)}, {kind}, {k.Area}, {count})
                    ON CONFLICT ("TenantId", "UserId", "BucketStart", "Kind", "Area") DO UPDATE SET
                        "Count" = "EnterpriseIssues"."Count" + EXCLUDED."Count"
                    """, ct);
            }

            db.EnterpriseSignIns.AddRange(signIns);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Enterprise watch: {Count} counts could not be saved and were dropped.",
                seen.Count + issues.Count + signIns.Count);
            throw;
        }
    }
}
