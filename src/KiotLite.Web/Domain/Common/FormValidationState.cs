namespace KiotLite.Web.Domain.Common;

/// <summary>
/// Tracks per-field client/server validation errors for Blazor forms and modals,
/// rendering .is-invalid / .has-error classes and inline field messages cleanly.
/// </summary>
public sealed class FormValidationState
{
    private readonly Dictionary<string, string> _errors = new(StringComparer.Ordinal);

    public bool HasErrors => _errors.Count > 0;

    public string? FirstErrorKey => _errors.Keys.FirstOrDefault();

    public string? FirstErrorMessage => _errors.Values.FirstOrDefault();

    public void Clear() => _errors.Clear();

    public bool Clear(string key) => _errors.Remove(key);

    public void ClearPrefix(string prefix)
    {
        if (_errors.Count == 0)
            return;

        var keys = _errors.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList();
        foreach (var k in keys)
            _errors.Remove(k);
    }

    public void Set(string key, string message)
    {
        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(message))
            return;

        _errors[key] = message;
    }

    public bool Has(string key) => _errors.ContainsKey(key);

    public bool HasAny(params string[] keys) => keys.Any(_errors.ContainsKey);

    public bool HasPrefix(string prefix) =>
        _errors.Keys.Any(k => k.StartsWith(prefix, StringComparison.Ordinal));

    public string? Get(string key) =>
        _errors.TryGetValue(key, out var msg) ? msg : null;

    public string InputClass(string key, string baseClass = "input") =>
        _errors.ContainsKey(key) ? $"{baseClass} is-invalid" : baseClass;

    public string GroupClass(string key, string baseClass = "form-group") =>
        _errors.ContainsKey(key) ? $"{baseClass} has-error" : baseClass;
}
