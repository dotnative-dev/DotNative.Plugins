using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using DotNative.Plugins;

namespace DotNative.SecureStorage;

/// <summary>
/// The wire contract of <c>dotnative.secure-storage</c>. Method names and argument and result
/// shapes are the original untyped protocol, so natives and managed code of different releases
/// stay compatible. Native sources are generated from this file with
/// <c>dotnative plugin generate</c>.
/// <para>
/// Every method is asynchronous: Keychain, Keystore and Credential Manager calls can block
/// (user prompts, locked stores) and the public <see cref="ISecureStorage"/> API is asynchronous.
/// <c>applicationId</c> is null when the caller did not supply one; the native side then uses its
/// own application identifier. A missing key reads as null; delete is idempotent.
/// </para>
/// </summary>
[NativeChannel("dotnative.secure-storage", Version = 1)]
internal interface ISecureStorageApi
{
    /// <summary>The stored secret, or null when the key does not exist.</summary>
    Task<string?> ReadAsync(
        string key,
        string? applicationId,
        CancellationToken cancellationToken = default
    );

    Task WriteAsync(
        string key,
        string value,
        string? applicationId,
        CancellationToken cancellationToken = default
    );

    Task DeleteAsync(
        string key,
        string? applicationId,
        CancellationToken cancellationToken = default
    );

    Task<Dictionary<string, string>> ReadAllAsync(
        string? applicationId,
        CancellationToken cancellationToken = default
    );

    Task DeleteAllAsync(string? applicationId, CancellationToken cancellationToken = default);
}
