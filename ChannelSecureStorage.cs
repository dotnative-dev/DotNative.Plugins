using DotNative.Plugins;

namespace DotNative.SecureStorage;

/// <summary>Secure storage on iOS and Android, through the generated <see cref="ISecureStorageApi"/> client.</summary>
internal sealed class ChannelSecureStorage : ISecureStorage
{
    private readonly ISecureStorageApi api;
    private readonly string? applicationId;

    public ChannelSecureStorage(IPlatformChannels channels, string? applicationId)
        : this(new SecureStorageApiClient(channels), applicationId) { }

    internal ChannelSecureStorage(ISecureStorageApi api, string? applicationId)
    {
        this.api = api;
        this.applicationId = applicationId is null ? null : PlatformGuard.Namespace(applicationId);
    }

    public Task<string?> ReadAsync(string key, CancellationToken cancellationToken = default) =>
        Call(
            () =>
            {
                ValidateKey(key);
                return api.ReadAsync(key, applicationId, cancellationToken);
            }
        );

    public async Task WriteAsync(
        string key,
        string? value,
        CancellationToken cancellationToken = default
    )
    {
        if (value is { Length: > 4 * 1024 * 1024 })
            throw new ArgumentOutOfRangeException(nameof(value));
        if (value is null)
        {
            await DeleteAsync(key, cancellationToken).ConfigureAwait(false);
            return;
        }
        await Call(() =>
            {
                ValidateKey(key);
                return api.WriteAsync(key, value, applicationId, cancellationToken);
            })
            .ConfigureAwait(false);
    }

    public Task DeleteAsync(string key, CancellationToken cancellationToken = default) =>
        Call(
            () =>
            {
                ValidateKey(key);
                return api.DeleteAsync(key, applicationId, cancellationToken);
            }
        );

    public async Task<bool> ContainsKeyAsync(
        string key,
        CancellationToken cancellationToken = default
    ) => await ReadAsync(key, cancellationToken).ConfigureAwait(false) is not null;

    public async Task<IReadOnlyDictionary<string, string>> ReadAllAsync(
        CancellationToken cancellationToken = default
    ) =>
        new Dictionary<string, string>(
            await Call(() => api.ReadAllAsync(applicationId, cancellationToken))
                .ConfigureAwait(false),
            StringComparer.Ordinal
        );

    public Task DeleteAllAsync(CancellationToken cancellationToken = default) =>
        Call(() => api.DeleteAllAsync(applicationId, cancellationToken));

    private static void ValidateKey(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (key.Length > 1024 || key.Contains('\0'))
            throw new ArgumentException("Invalid secure-storage key.", nameof(key));
    }

    private static async Task Call(Func<Task> call)
    {
        try
        {
            await call().ConfigureAwait(false);
        }
        catch (PluginException error) when (error.Code == "secure_storage_unavailable")
        {
            throw new SecureStorageUnavailableException(error.Message, error);
        }
    }

    private static async Task<T> Call<T>(Func<Task<T>> call)
    {
        try
        {
            return await call().ConfigureAwait(false);
        }
        catch (PluginException error) when (error.Code == "secure_storage_unavailable")
        {
            throw new SecureStorageUnavailableException(error.Message, error);
        }
    }
}
