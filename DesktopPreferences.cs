using System.Text.Json;
using DotNative.Plugins;

namespace DotNative.Preferences;

/// <summary>
/// Desktop preferences: the native <c>dotnative.preferences</c> channel, with a one-time copy of
/// an existing <see cref="FilePreferences"/> store into it, and <see cref="FilePreferences"/>
/// itself when no native plugin is registered (<c>missing_plugin</c>) or the host has no plugin support (<c>unavailable</c>).
/// </summary>
internal sealed class DesktopPreferences : IPreferences
{
    /// <summary>Native key written once the file store has been copied.</summary>
    internal const string MigrationMarker = "dotnative.migrated.file-preferences";

    private readonly IPreferences native;
    private readonly FilePreferences file;
    private readonly bool migrate;
    private readonly SemaphoreSlim gate = new(1, 1);
    private bool ready;
    private bool useFile;

    /// <param name="migrate">False when the native store belongs to another machine than the file store.</param>
    internal DesktopPreferences(IPreferences native, FilePreferences file, bool migrate) =>
        (this.native, this.file, this.migrate) = (native, file, migrate);

    public Task<T> GetAsync<T>(
        string key,
        T fallback,
        CancellationToken cancellationToken = default
    ) => Run(p => p.GetAsync(key, fallback, cancellationToken), cancellationToken);

    public Task SetAsync<T>(string key, T value, CancellationToken cancellationToken = default) =>
        Run(
            async p =>
            {
                await p.SetAsync(key, value, cancellationToken).ConfigureAwait(false);
                return true;
            },
            cancellationToken
        );

    public Task<bool> ContainsKeyAsync(string key, CancellationToken cancellationToken = default) =>
        Run(p => p.ContainsKeyAsync(key, cancellationToken), cancellationToken);

    public Task RemoveAsync(string key, CancellationToken cancellationToken = default) =>
        Run(
            async p =>
            {
                await p.RemoveAsync(key, cancellationToken).ConfigureAwait(false);
                return true;
            },
            cancellationToken
        );

    public Task ClearAsync(CancellationToken cancellationToken = default) =>
        Run(
            async p =>
            {
                await p.ClearAsync(cancellationToken).ConfigureAwait(false);
                return true;
            },
            cancellationToken
        );

    private async Task<T> Run<T>(Func<IPreferences, Task<T>> operation, CancellationToken token)
    {
        if (!useFile && await Prepare(token).ConfigureAwait(false))
        {
            try
            {
                return await operation(native).ConfigureAwait(false);
            }
            catch (PluginException error) when (IsNativeUnavailable(error))
            {
                useFile = true;
            }
        }
        return await operation(file).ConfigureAwait(false);
    }

    /// <summary>
    /// True when there is no native preferences channel to talk to: a host without plugin
    /// support (<c>unavailable</c>) or without this plugin (<c>missing_plugin</c>, also what the
    /// contract handshake reports through the typed runtime).
    /// </summary>
    private static bool IsNativeUnavailable(PluginException error) =>
        error.Code is "missing_plugin" or "unavailable";

    /// <summary>Runs the migration once; false when the native plugin is not there.</summary>
    private async Task<bool> Prepare(CancellationToken token)
    {
        if (ready)
            return true;
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (ready)
                return true;
            if (useFile)
                return false;
            try
            {
                if (migrate)
                    await Migrate(token).ConfigureAwait(false);
            }
            catch (PluginException error) when (IsNativeUnavailable(error))
            {
                useFile = true;
                return false;
            }
            ready = true;
            return true;
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task Migrate(CancellationToken token)
    {
        if (await native.ContainsKeyAsync(MigrationMarker, token).ConfigureAwait(false))
            return;
        // Holds the file store's lock, so concurrent processes migrate one at a time; the
        // loser finds the file already renamed. Existing native keys are never overwritten.
        await file.MigrateAsync(
                async entries =>
                {
                    if (await native.ContainsKeyAsync(MigrationMarker, token).ConfigureAwait(false))
                        return false;
                    foreach (var (key, value) in entries)
                    {
                        if (await native.ContainsKeyAsync(key, token).ConfigureAwait(false))
                            continue;
                        await Copy(key, value, token).ConfigureAwait(false);
                    }
                    await native.SetAsync(MigrationMarker, true, token).ConfigureAwait(false);
                    return true;
                },
                token
            )
            .ConfigureAwait(false);
    }

    private Task Copy(string key, JsonElement value, CancellationToken token)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.String:
                return native.SetAsync(key, value.GetString()!, token);
            case JsonValueKind.True or JsonValueKind.False:
                return native.SetAsync(key, value.GetBoolean(), token);
            case JsonValueKind.Number:
                var text = value.GetRawText();
                if (
                    text.AsSpan().IndexOfAny('.', 'e', 'E') < 0
                    && value.TryGetInt64(out var integer)
                )
                    return native.SetAsync(key, integer, token);
                return value.TryGetDouble(out var number) && double.IsFinite(number)
                    ? native.SetAsync(key, number, token)
                    : Task.CompletedTask;
            case JsonValueKind.Array:
                var items = new List<string>();
                foreach (var item in value.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.String)
                        return Task.CompletedTask; // not a string[]; stays in the .migrated file
                    items.Add(item.GetString()!);
                }
                return native.SetAsync(key, items.ToArray(), token);
            default:
                return Task.CompletedTask;
        }
    }
}
