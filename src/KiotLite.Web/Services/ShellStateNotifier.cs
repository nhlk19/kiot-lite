namespace KiotLite.Web.Services;

/// <summary>
/// Circuit-scoped notification state for syncing Header display name / store name and showing toast banners.
/// </summary>
public sealed class ShellStateNotifier
{
    public event Action? ShellContextChanged;
    public event Action<ToastMessage>? ToastRequested;
    public event Action? EscapePressed;

    public void NotifyShellContextChanged() => ShellContextChanged?.Invoke();

    public void ShowToast(string message, string tone = "success") =>
        ToastRequested?.Invoke(new ToastMessage(Guid.NewGuid(), message, tone));

    public void NotifyEscapePressed() => EscapePressed?.Invoke();
}

public sealed record ToastMessage(Guid Id, string Message, string Tone);
