using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DotNative.Plugins;

public static class PluginServices
{
    /// <summary>Bind this service collection to the current registered host.
    /// Create a new collection when the root is replaced. The adapter owns the channels.</summary>
    public static IServiceCollection AddPluginRuntime(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        var context = PluginRuntime.Current;
        services.TryAddSingleton(context.Channels);
        services.TryAddSingleton(context.Target);
        if (context.Channels is PlatformChannels channels)
            services.TryAddSingleton(channels.Dispatcher);
        return services;
    }
}
