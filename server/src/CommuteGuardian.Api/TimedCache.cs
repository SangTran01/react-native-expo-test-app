namespace CommuteGuardian.Api;

/// <summary>Reads something only when it is needed, and shares it for a short time.</summary>
/// <param name="read">Returns null if there is nothing usable, which is remembered just as long.</param>
public sealed class TimedCache<T>(TimeSpan readEvery, TimeProvider clock, Func<CancellationToken, Task<T?>> read) : IDisposable
    where T : class
{
    private readonly SemaphoreSlim _reading = new(1, 1);
    private DateTimeOffset _readAt = DateTimeOffset.MinValue;
    private T? _value;

    public async Task<T?> GetAsync(CancellationToken cancellationToken)
    {
        await _reading.WaitAsync(cancellationToken);
        try
        {
            var now = clock.GetUtcNow();
            if (now - _readAt >= readEvery)
            {
                // Set first, so that a source that is down isn't asked again straight away.
                _readAt = now;
                _value = null;
                _value = await read(cancellationToken);
            }

            return _value;
        }
        finally
        {
            _reading.Release();
        }
    }

    public void Dispose() => _reading.Dispose();
}
