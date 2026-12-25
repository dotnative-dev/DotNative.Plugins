using DotNative.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DotNative.FilePicker;

public interface IFilePicker
{
    /// <summary>Desktop only. Returns a local file path, or null on dismissal.</summary>
    Task<string?> PickFilePathAsync(CancellationToken cancellationToken = default) =>
        throw new PlatformNotSupportedException();

    /// <summary>Desktop only. Returns a local directory path, or null on dismissal.</summary>
    Task<string?> PickFolderAsync(CancellationToken cancellationToken = default) =>
        throw new PlatformNotSupportedException();

    Task<PickedFile?> PickAsync(CancellationToken cancellationToken = default);

    /// <summary>Opens one multi-select dialog. Dispose each file. Dismissal returns an empty list.</summary>
    Task<IReadOnlyList<PickedFile>> PickManyAsync(CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("This provider only supports single selection.");
}

public static class FilePickerServices
{
    public static IServiceCollection AddFilePicker(this IServiceCollection services)
    {
        if (OperatingSystem.IsBrowser())
        {
            services.TryAddSingleton<IFilePickerApi, BrowserFilePickerApi>();
            services.TryAddSingleton<IFilePicker>(provider => new ChannelFilePicker(
                provider.GetRequiredService<IFilePickerApi>(),
                null
            ));
            return services;
        }
        services.AddFilePickerApi();
        services.TryAddSingleton<IFilePicker, ChannelFilePicker>();
        return services;
    }
}

internal sealed class ChannelFilePicker(IFilePickerApi api, IPlatformChannels? channels)
    : IFilePicker
{
    private static long _operation;

    public Task<string?> PickFilePathAsync(CancellationToken cancellationToken = default) =>
        PickPath(false, cancellationToken);

    public Task<string?> PickFolderAsync(CancellationToken cancellationToken = default) =>
        PickPath(true, cancellationToken);

    private async Task<string?> PickPath(bool folder, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (
            channels is null
            || !(
                OperatingSystem.IsWindows()
                || OperatingSystem.IsMacOS()
                || OperatingSystem.IsLinux()
            )
        )
            throw new PlatformNotSupportedException("Local paths require a desktop file picker.");
        var path = await channels
            .Get("dotnative.file-picker.paths")
            .InvokeAsync("choose", folder, token)
            .ConfigureAwait(false);
        return (string?)path;
    }

    public async Task<PickedFile?> PickAsync(CancellationToken cancellationToken = default) =>
        (await Choose(false, cancellationToken).ConfigureAwait(false)).SingleOrDefault();

    public Task<IReadOnlyList<PickedFile>> PickManyAsync(
        CancellationToken cancellationToken = default
    ) => Choose(true, cancellationToken);

    private async Task<IReadOnlyList<PickedFile>> Choose(
        bool many,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var operation = Interlocked.Increment(ref _operation);
        // Complete the contract handshake first. Once it has run, PickAsync below hands the
        // request to the dispatcher synchronously, so a cancelPick sent from the token
        // registration is always ordered after the pick it refers to (the dispatcher is FIFO).
        // Without this the first pick and its cancelPick would both wait on the handshake and
        // could be sent in either order, leaving the dialog open after a cancelled pick.
        if (channels is not null)
            await TypedChannel
                .Get(channels, FilePickerApiRegistration.Contract)
                .VerifyAsync(cancellationToken)
                .ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        // The token is deliberately not part of the contract method: keep receiving the
        // original result after cancellation. A selected file can race the cancel message
        // and its handle still needs releasing.
        async Task<FilePickerSelection[]> Single()
        {
            var file = await api.PickAsync(operation).ConfigureAwait(false);
            return file == null ? [] : [file];
        }
        var pending = many ? api.PickManyAsync(operation) : Single();
        using var registration = cancellationToken.Register(() => _ = CancelPick(operation));
        var selections = await pending.ConfigureAwait(false);
        var files = selections
            .Select(s => new PickedFile(api, s.Handle, s.Name, s.Length))
            .ToArray();
        if (cancellationToken.IsCancellationRequested)
        {
            await Task.WhenAll(files.Select(file => file.DisposeAsync().AsTask()))
                .ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
        }
        return files;
    }

    private async Task CancelPick(long operation)
    {
        try
        {
            await api.CancelPickAsync(operation).ConfigureAwait(false);
        }
        catch (Exception)
        { /* Original request owns transport/session failure reporting. */
        }
    }
}

public sealed class PickedFile : IAsyncDisposable
{
    private readonly IFilePickerApi? api;
    private readonly Func<CancellationToken, Task<Stream>>? openRead;
    private readonly Func<ValueTask>? release;
    private readonly long handle;

    internal PickedFile(IFilePickerApi api, long handle, string name, long? length) =>
        (this.api, this.handle, Name, Length) = (api, handle, name, length);

    private PickedFile(string name, long? length,
        Func<CancellationToken, Task<Stream>> openRead, Func<ValueTask>? release) =>
        (Name, Length, this.openRead, this.release) = (name, length, openRead, release);

    /// <summary>Wrap a file selected by an application-supplied platform backend.
    /// The caller owns each returned stream; release runs once when this file is disposed.</summary>
    public static PickedFile FromStream(string name, long? length,
        Func<CancellationToken, Task<Stream>> openRead, Func<ValueTask>? release = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(openRead);
        if (length < 0) throw new ArgumentOutOfRangeException(nameof(length));
        return new PickedFile(name, length, openRead, release);
    }

    private int _disposed;
    public string Name { get; }
    public long? Length { get; }

    public async Task<Stream> OpenReadAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (openRead is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var customStream = await openRead(cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidDataException("The file backend returned no stream.");
            if (cancellationToken.IsCancellationRequested)
            {
                await customStream.DisposeAsync();
                cancellationToken.ThrowIfCancellationRequested();
            }
            return customStream;
        }
        // Once a resource-creating request is sent, receive its handle before
        // observing cancellation so a late native success cannot leak a stream.
        // The token is therefore not part of the contract method.
        cancellationToken.ThrowIfCancellationRequested();
        var stream = await api!.OpenReadAsync(handle).ConfigureAwait(false);
        var reader = new PluginReadStream(api, stream);
        if (cancellationToken.IsCancellationRequested)
        {
            await reader.DisposeAsync();
            cancellationToken.ThrowIfCancellationRequested();
        }
        return reader;
    }

    /// <summary>Releases a native resource; session teardown owns whatever is left.</summary>
    internal static async Task Release(Func<Task> call)
    {
        try
        {
            await call().ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        { /* Session reset owns remaining native resources. */
        }
        catch (PluginException error) when (error.Code == "disconnected") { }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;
        if (api is not null)
            await Release(() => api.ReleaseFileAsync(handle)).ConfigureAwait(false);
        else if (release is not null)
            await release().ConfigureAwait(false);
    }
}

internal sealed class PluginReadStream(IFilePickerApi api, long handle) : Stream
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _disposed;
    public override bool CanRead => !_disposed;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) =>
        throw new NotSupportedException("Use ReadAsync for native plugin streams.");

    public override Task<int> ReadAsync(
        byte[] buffer,
        int offset,
        int count,
        CancellationToken cancellationToken
    ) => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override async ValueTask<int> ReadAsync(
        Memory<byte> buffer,
        CancellationToken cancellationToken = default
    )
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (buffer.Length == 0)
                return 0;
            // Do not cancel an in-flight read: discarding returned bytes would
            // advance the native stream and silently corrupt the next read.
            var count = Math.Min(buffer.Length, 65536);
            var bytes = await api.ReadAsync(handle, count).ConfigureAwait(false);
            if (bytes.Length > count)
                throw new InvalidDataException("Invalid file read result.");
            bytes.CopyTo(buffer);
            return bytes.Length;
        }
        finally
        {
            _gate.Release();
        }
    }

    public override async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!_disposed)
            {
                _disposed = true;
                await PickedFile.Release(() => api.CloseStreamAsync(handle)).ConfigureAwait(false);
            }
        }
        finally
        {
            _gate.Release();
        }
        GC.SuppressFinalize(this);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
            throw new NotSupportedException("Use await using for plugin streams.");
        base.Dispose(disposing);
    }

    public override void Flush() => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) =>
        throw new NotSupportedException();
}
