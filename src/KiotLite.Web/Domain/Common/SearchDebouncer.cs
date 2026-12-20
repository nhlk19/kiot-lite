namespace KiotLite.Web.Domain.Common;

/// <summary>
/// Debounces rapid Blazor @oninput events and cancels superseded async queries
/// so slower earlier responses never overwrite newer results.
/// </summary>
public sealed class SearchDebouncer(int delayMs = 250) : IDisposable
{
    private CancellationTokenSource? _cts;
    private long _seq;
    private bool _disposed;

    public bool IsCurrent(long seq) => !_disposed && seq == Volatile.Read(ref _seq);

    public async Task DebounceAsync(Func<long, CancellationToken, Task> action)
    {
        if (_disposed) return;

        var next = new CancellationTokenSource();
        var prev = Interlocked.Exchange(ref _cts, next);
        if (prev is not null)
        {
            try { prev.Cancel(); } catch (ObjectDisposedException) { }
            prev.Dispose();
        }

        var seq = Interlocked.Increment(ref _seq);
        var ct = next.Token;
        try
        {
            await Task.Delay(delayMs, ct);
            if (!ct.IsCancellationRequested && IsCurrent(seq))
                await action(seq, ct);
        }
        catch (OperationCanceledException)
        {
            // Expected when superseded by newer input or component disposal
        }
    }

    public CancellationToken BeginImmediate(out long seq)
    {
        if (_disposed)
        {
            seq = Volatile.Read(ref _seq);
            return new CancellationToken(canceled: true);
        }

        var next = new CancellationTokenSource();
        var prev = Interlocked.Exchange(ref _cts, next);
        if (prev is not null)
        {
            try { prev.Cancel(); } catch (ObjectDisposedException) { }
            prev.Dispose();
        }

        seq = Interlocked.Increment(ref _seq);
        return next.Token;
    }

    public void CancelPending()
    {
        var prev = Interlocked.Exchange(ref _cts, null);
        if (prev is not null)
        {
            try { prev.Cancel(); } catch (ObjectDisposedException) { }
            prev.Dispose();
        }
        Interlocked.Increment(ref _seq);
    }

    public void Dispose()
    {
        _disposed = true;
        CancelPending();
    }
}
