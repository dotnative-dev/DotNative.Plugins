using DotNative.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DotNative.LocalNotifications;

public interface ILocalNotifications
{
    Task ShowAsync(
        int id,
        string title,
        string body,
        CancellationToken cancellationToken = default
    );
}

public static class LocalNotificationsServices
{
    public static IServiceCollection AddLocalNotifications(this IServiceCollection services)
    {
        services.AddNotificationApi();
        services.TryAddSingleton<ILocalNotifications, NativeNotifications>();
        return services;
    }
}

internal sealed class NativeNotifications(INotificationApi api) : ILocalNotifications
{
    public Task ShowAsync(
        int id,
        string title,
        string body,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentOutOfRangeException.ThrowIfNegative(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(body);
        if (title.Length > 256 || body.Length > 4096)
            throw new ArgumentOutOfRangeException(nameof(body));
        return api.ShowAsync(id, title, body, cancellationToken);
    }
}

[NativeChannel("dotnative.local-notifications", Version = 1)]
internal interface INotificationApi
{
    Task ShowAsync(
        int id,
        string title,
        string body,
        CancellationToken cancellationToken = default
    );
}
