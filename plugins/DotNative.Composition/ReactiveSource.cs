#if SHARED_PLUGIN_SDK
namespace DotNative.Composition;

/// <summary>Explicit UI-thread subscriptions for hosts without a DotNative build scope.</summary>
public abstract class ReactiveSource
{
    private readonly int owner = Environment.CurrentManagedThreadId;
    private readonly HashSet<Subscription> subscriptions = new();

    protected void TrackRead() => VerifyCanWrite();

    protected void VerifyCanWrite()
    {
        if (Environment.CurrentManagedThreadId != owner)
            throw new InvalidOperationException("State belongs to the owning UI thread.");
    }

    protected void PublishChange()
    {
        VerifyCanWrite();
        foreach (var entry in subscriptions.ToArray())
            entry.Invoke();
    }

    public IDisposable Listen(Action callback)
    {
        VerifyCanWrite();
        ArgumentNullException.ThrowIfNull(callback);
        var entry = new Subscription(this, callback);
        subscriptions.Add(entry);
        return entry;
    }

    private sealed class Subscription(ReactiveSource source, Action callback) : IDisposable
    {
        private ReactiveSource? owner = source;
        private Action? action = callback;
        public void Invoke() => action?.Invoke();

        public void Dispose()
        {
            owner?.VerifyCanWrite();
            owner?.subscriptions.Remove(this);
            owner = null;
            action = null;
        }
    }
}
#endif
