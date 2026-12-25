using System.Runtime.CompilerServices;
using DotNative;
using DotNative.Geolocator;
using DotNative.Plugins;

var lifecycle = new Lifecycle();
var api = new Api();
var client = new ChannelGeolocator(api, lifecycle);
using var caller = new CancellationTokenSource();
var first = client.GetCurrentPositionAsync(true, caller.Token);
var second = client.GetCurrentPositionAsync();
caller.Cancel();
await ExpectCancellation(first);
if (second.IsCompleted || lifecycle.Count != 1)
    throw new Exception("Request isolation");
lifecycle.Move(ApplicationActivity.Background);
await ExpectCancellation(second);
try
{
    await client.GetCurrentPositionAsync();
    throw new Exception("Accepted background request");
}
catch (PluginException ex) when (ex.Code == "background") { }
if (api.Calls != 2 || lifecycle.Count != 0)
    throw new Exception("Leaked request");
lifecycle.Move(ApplicationActivity.Active);
await foreach (var position in client.WatchAsync(true))
{
    if (position != new Position(1, 2, 3, 4, DateTimeOffset.FromUnixTimeMilliseconds(5)))
        throw new Exception("Invalid mapping");
    break;
}
await using (var subscription = client.WatchAsync(true).GetAsyncEnumerator())
{
    if (!await subscription.MoveNextAsync())
        throw new Exception("No update");
    var next = subscription.MoveNextAsync().AsTask();
    lifecycle.Move(ApplicationActivity.Stopping);
    await ExpectCancellation(next);
}
if (api.Closed != 2 || lifecycle.Count != 0)
    throw new Exception("Leaked subscription");
Console.WriteLine("PASS lifecycle, cancellation, stream cleanup and mapping");

static async Task ExpectCancellation(Task task)
{
    try
    {
        await task.WaitAsync(TimeSpan.FromSeconds(2));
    }
    catch (OperationCanceledException)
    {
        return;
    }
    throw new Exception("Missing cancellation");
}

sealed class Lifecycle : IApplicationLifecycle
{
    public ApplicationActivity Activity { get; private set; } = ApplicationActivity.Active;
    public event Action<ApplicationActivity>? Changed;
    public int Count => Changed?.GetInvocationList().Length ?? 0;

    public void Move(ApplicationActivity next)
    {
        Activity = next;
        Changed?.Invoke(next);
    }
}

sealed class Api : IPositionApi
{
    public int Calls,
        Closed;

    public async Task<LocationFix> GetCurrentPositionAsync(
        bool highAccuracy,
        CancellationToken cancellationToken
    )
    {
        Calls++;
        await Task.Delay(Timeout.Infinite, cancellationToken);
        throw new Exception();
    }

    public async IAsyncEnumerable<LocationFix> WatchAsync(
        bool highAccuracy,
        [EnumeratorCancellation] CancellationToken cancellationToken
    )
    {
        if (!highAccuracy)
            throw new Exception("Missing accuracy flag");
        try
        {
            yield return new LocationFix(1, 2, 3, 4, 5);
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }
        finally
        {
            Closed++;
        }
    }
}
