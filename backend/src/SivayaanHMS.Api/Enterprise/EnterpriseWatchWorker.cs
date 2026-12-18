using SivayaanHMS.Data;
using SivayaanHMS.Data.Enterprise;

namespace SivayaanHMS.Api.Enterprise;

/// <summary>
/// Saves the watch's in-memory counts every minute, recounts records per user every
/// <see cref="RollupEvery"/>, and removes what is past keeping once a day. Each step catches its
/// own failure and logs it: a database that is away for a while costs some counts, never a
/// clinic request. On shutdown it saves what is waiting.
/// </summary>
public sealed class EnterpriseWatchWorker(
    EnterpriseWatch watch, EnterpriseRollup rollup, IClock clock, ILogger<EnterpriseWatchWorker> logger) : BackgroundService
{
    public static readonly TimeSpan SaveEvery = TimeSpan.FromMinutes(1);
    public static readonly TimeSpan RollupEvery = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan PruneEvery = TimeSpan.FromDays(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // The first recount waits a minute, so starting the API (and migrating) is not slowed.
        var nextRollup = clock.Now + SaveEvery;
        var nextPrune = clock.Now + TimeSpan.FromMinutes(5);
        using var timer = new PeriodicTimer(SaveEvery);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await Step("save the counts", () => watch.FlushAsync(stoppingToken));
                if (clock.Now >= nextRollup)
                {
                    nextRollup = clock.Now + RollupEvery;
                    await Step("recount records", () => rollup.RefreshAsync(clock.Now, stoppingToken));
                }
                if (clock.Now >= nextPrune)
                {
                    nextPrune = clock.Now + PruneEvery;
                    await Step("remove old counts", () => rollup.PruneAsync(clock.Now, stoppingToken));
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await Step("save the counts on shutdown", () => watch.FlushAsync(cancellationToken));
    }

    private async Task Step(string what, Func<Task> step)
    {
        try
        {
            await step();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Enterprise watch could not {What}.", what);
        }
    }
}
