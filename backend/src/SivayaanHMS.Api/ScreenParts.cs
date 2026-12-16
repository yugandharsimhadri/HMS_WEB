using System.Collections.Concurrent;

namespace SivayaanHMS.Api;

/// <summary>
/// Gathers the several lists one screen needs into one answer.
///
/// The rules for every such endpoint, kept here so each is only a list of parts:
///  - a part calls the service its own endpoint calls, so there is one set of rules, not two;
///  - at most three run at once - each holds a pooled connection, and one screen must not take
///    them all (the same limit as the dashboard, for the same reason);
///  - one part failing does not lose the others: it is logged, named in <see cref="NotLoaded"/>,
///    and the screen says so or falls back, as it did when that part was a call of its own.
///    Only when every part fails is the request itself an error.
/// </summary>
public sealed class ScreenParts(ILogger logger) : IDisposable
{
    public const int Parallelism = 3;

    private readonly SemaphoreSlim _gate = new(Parallelism);
    private readonly ConcurrentQueue<(string Name, Exception Error)> _failed = new();
    private int _asked;

    /// <summary>Starts reading a part. Null when it is not <paramref name="wanted"/> (its module is
    /// off, or this login may not see it) or could not be read - <see cref="NotLoaded"/> tells
    /// the two apart.</summary>
    public async Task<T?> ReadAsync<T>(string name, Func<Task<T?>> read, bool wanted = true) where T : class
    {
        if (!wanted) return null;
        Interlocked.Increment(ref _asked);
        await _gate.WaitAsync();
        try
        {
            return await read();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "The {Part} part of a screen could not be read", name);
            _failed.Enqueue((name, ex));
            return null;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>The parts that should be here and are not. Ask only once every part is awaited.</summary>
    /// <exception cref="AggregateException">Nothing at all could be read.</exception>
    public IReadOnlyList<string> NotLoaded()
    {
        if (_asked > 0 && _failed.Count == _asked)
            throw new AggregateException("No part of the screen could be read.", _failed.Select(f => f.Error));
        return _failed.Select(f => f.Name).Order().ToList();
    }

    public void Dispose() => _gate.Dispose();
}
