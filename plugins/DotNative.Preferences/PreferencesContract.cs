using DotNative.Plugins;

namespace DotNative.Preferences;

/// <summary>
/// The wire contract of <c>dotnative.preferences</c>. Native sources (Swift, Kotlin, C++) are
/// generated from this file: <c>dotnative plugin generate --project .</c>.
/// <para>
/// A value is stored with its type, so there is one read and one write per value type.
/// Reading a key that holds another type fails with <see cref="PreferenceTypeMismatchException"/>.
/// A missing key reads as <c>null</c>. <c>int</c> and <c>long</c> share the integer methods.
/// </para>
/// <para>
/// Reads and <see cref="Contains"/> are synchronous: they are a single in-memory or small-file
/// lookup on every platform. Writes are asynchronous because they persist to disk.
/// <c>applicationId</c> is the preference namespace; null selects the application's own.
/// </para>
/// </summary>
[NativeChannel("dotnative.preferences", Version = 1)]
[NativeThrows(typeof(PreferenceTypeMismatchException))]
internal interface IPreferencesApi
{
    string? GetString(string key, string? applicationId = null);

    bool? GetBool(string key, string? applicationId = null);

    long? GetInteger(string key, string? applicationId = null);

    double? GetDouble(string key, string? applicationId = null);

    string[]? GetStringList(string key, string? applicationId = null);

    bool Contains(string key, string? applicationId = null);

    Task SetStringAsync(
        string key,
        string value,
        string? applicationId = null,
        CancellationToken cancellationToken = default
    );

    Task SetBoolAsync(
        string key,
        bool value,
        string? applicationId = null,
        CancellationToken cancellationToken = default
    );

    Task SetIntegerAsync(
        string key,
        long value,
        string? applicationId = null,
        CancellationToken cancellationToken = default
    );

    Task SetDoubleAsync(
        string key,
        double value,
        string? applicationId = null,
        CancellationToken cancellationToken = default
    );

    Task SetStringListAsync(
        string key,
        string[] value,
        string? applicationId = null,
        CancellationToken cancellationToken = default
    );

    Task RemoveAsync(
        string key,
        string? applicationId = null,
        CancellationToken cancellationToken = default
    );

    Task ClearAsync(string? applicationId = null, CancellationToken cancellationToken = default);
}

/// <summary>The stored value of a key has another type than the one requested.</summary>
[NativeError("type_mismatch")]
internal sealed partial class PreferenceTypeMismatchException : NativeChannelException;
