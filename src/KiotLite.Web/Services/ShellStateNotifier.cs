namespace KiotLite.Web.Services;

/// <summary>
/// Circuit-scoped notification state for syncing Header display name / store name,
/// showing toast banners, and coordinating page-load completion with the transition loader.
/// </summary>
public sealed class ShellStateNotifier
{
    private int _activePageLoads;

    public event Action? ShellContextChanged;
    public event Action<ToastMessage>? ToastRequested;
    public event Action? EscapePressed;
    public event Action? PageLoadCompleted;

    public bool IsPageLoading => Volatile.Read(ref _activePageLoads) > 0;

    public IDisposable TrackPageLoad()
    {
        Interlocked.Increment(ref _activePageLoads);
        return new PageLoadScope(this);
    }

    private void EndPageLoad()
    {
        if (Interlocked.Decrement(ref _activePageLoads) <= 0)
        {
            Volatile.Write(ref _activePageLoads, 0);
            PageLoadCompleted?.Invoke();
        }
    }

    public void NotifyShellContextChanged() => ShellContextChanged?.Invoke();

    public void ShowToast(string message, string tone = "success") =>
        ToastRequested?.Invoke(new ToastMessage(Guid.NewGuid(), message, tone));

    public void NotifyEscapePressed() => EscapePressed?.Invoke();

    private sealed class PageLoadScope(ShellStateNotifier owner) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
                owner.EndPageLoad();
        }
    }
}

public sealed record ToastMessage(Guid Id, string Message, string Tone);
