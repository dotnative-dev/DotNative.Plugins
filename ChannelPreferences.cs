using DotNative.Plugins;

namespace DotNative.Preferences;

internal sealed class ChannelPreferences(IPreferencesApi api, string? applicationId) : IPreferences
{
    private readonly string? applicationId = applicationId is null
        ? null
        : PlatformGuard.Namespace(applicationId);

    private static string Key(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length > 1024 || key.Contains('\0'))
            throw new ArgumentException("Invalid preference key.", nameof(key));
        return key;
    }

    // Reads are synchronous on the wire (one lookup on the native UI thread). The public API
    // stays asynchronous and reports every failure through the returned task.
    private static Task<TResult> Run<TResult>(CancellationToken token, Func<TResult> work)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            return Task.FromResult(work());
        }
        catch (Exception error)
        {
            return Task.FromException<TResult>(error);
        }
    }

    public Task<T> GetAsync<T>(
        string key,
        T fallback,
        CancellationToken cancellationToken = default
    )
    {
        if (
            typeof(T) != typeof(string)
            && typeof(T) != typeof(bool)
            && typeof(T) != typeof(int)
            && typeof(T) != typeof(long)
            && typeof(T) != typeof(double)
            && typeof(T) != typeof(string[])
        )
            return Task.FromException<T>(new ArgumentException("Unsupported preference type."));
        return Run(
            cancellationToken,
            () =>
            {
                Key(key);
                try
                {
                    object? value =
                        typeof(T) == typeof(string) ? api.GetString(key, applicationId)
                        : typeof(T) == typeof(bool) ? api.GetBool(key, applicationId)
                        : typeof(T) == typeof(int)
                            ? api.GetInteger(key, applicationId) is { } n ? checked((int)n)
                                : null
                        : typeof(T) == typeof(long) ? api.GetInteger(key, applicationId)
                        : typeof(T) == typeof(double) ? api.GetDouble(key, applicationId)
                        : api.GetStringList(key, applicationId);
                    return value is null ? fallback : (T)value;
                }
                catch (PreferenceTypeMismatchException)
                {
                    throw new InvalidDataException("Preference type mismatch.");
                }
            }
        );
    }

    public async Task SetAsync<T>(
        string key,
        T value,
        CancellationToken cancellationToken = default
    )
    {
        if (value is not (string or bool or int or long or double or string[]))
            throw new ArgumentException("Unsupported preference type.");
        if (value is double number && !double.IsFinite(number))
            throw new ArgumentOutOfRangeException(nameof(value));
        if (value is string[] items && items.Any(item => item is null))
            throw new ArgumentException("Preference array cannot contain null.");
        cancellationToken.ThrowIfCancellationRequested();
        Key(key);
        await (
            value switch
            {
                string s => api.SetStringAsync(key, s, applicationId, cancellationToken),
                bool b => api.SetBoolAsync(key, b, applicationId, cancellationToken),
                int n => api.SetIntegerAsync(key, n, applicationId, cancellationToken),
                long n => api.SetIntegerAsync(key, n, applicationId, cancellationToken),
                double d => api.SetDoubleAsync(key, d, applicationId, cancellationToken),
                _ => api.SetStringListAsync(
                    key,
                    (string[])(object)value,
                    applicationId,
                    cancellationToken
                ),
            }
        ).ConfigureAwait(false);
    }

    public Task<bool> ContainsKeyAsync(string key, CancellationToken cancellationToken = default) =>
        Run(
            cancellationToken,
            () =>
            {
                Key(key);
                return api.Contains(key, applicationId);
            }
        );

    public async Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Key(key);
        await api.RemoveAsync(key, applicationId, cancellationToken).ConfigureAwait(false);
    }

    public async Task ClearAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await api.ClearAsync(applicationId, cancellationToken).ConfigureAwait(false);
    }
}
