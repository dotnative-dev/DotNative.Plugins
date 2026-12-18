using System.Runtime.CompilerServices;
using DotNative.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DotNative.Sensors;

public enum SensorKind
{
    Accelerometer,
    Gyroscope,
}

public sealed record SensorSample(double X, double Y, double Z, long MonotonicMilliseconds);

public interface ISensors
{
    IAsyncEnumerable<SensorSample> WatchAsync(
        SensorKind sensor,
        CancellationToken cancellationToken = default
    );
}

public static class SensorsServices
{
    public static IServiceCollection AddSensors(this IServiceCollection services)
    {
        services.AddSensorApi();
        services.TryAddSingleton<ISensors, NativeSensors>();
        return services;
    }
}

internal sealed class NativeSensors(ISensorApi api) : ISensors
{
    public async IAsyncEnumerable<SensorSample> WatchAsync(
        SensorKind sensor,
        [EnumeratorCancellation] CancellationToken cancellationToken = default
    )
    {
        if (!Enum.IsDefined(sensor))
            throw new ArgumentOutOfRangeException(nameof(sensor));
        await foreach (
            var sample in api.WatchAsync(sensor == SensorKind.Gyroscope, cancellationToken)
                .ConfigureAwait(false)
        )
            yield return sample;
    }
}

[NativeChannel("dotnative.sensors", Version = 1)]
internal interface ISensorApi
{
    IAsyncEnumerable<SensorSample> WatchAsync(
        bool gyroscope,
        CancellationToken cancellationToken = default
    );
}
