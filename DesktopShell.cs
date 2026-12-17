using DotNative.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DotNative.DesktopShell;

public sealed record ShellCommand(
    int Id,
    string Group,
    string Label,
    string Key = "",
    string Role = "",
    bool Option = false
);

public interface IDesktopShell
{
    bool Supported { get; }
    Task<string?> ChoosePathAsync(
        string prompt,
        bool foldersOnly = false,
        CancellationToken token = default
    );
    Task ListenAsync(
        IEnumerable<ShellCommand> commands,
        Action<uint> invoke,
        CancellationToken token
    );
}

public static class ShellRegistration
{
    public static IServiceCollection AddDesktopShell(this IServiceCollection services)
    {
        services.TryAddSingleton<IDesktopShell, DesktopShellService>();
        return services;
    }
}

internal sealed class DesktopShellService(IPlatformChannels channels, IUiDispatcher dispatcher)
    : IDesktopShell
{
    public bool Supported => OperatingSystem.IsMacOS();
    private MethodChannel Channel => channels.Get("dotnative.desktop-shell");

    public async Task<string?> ChoosePathAsync(
        string prompt,
        bool foldersOnly = false,
        CancellationToken token = default
    )
    {
        if (!Supported)
            throw new PlatformNotSupportedException();
        return (string?)
            await Channel.InvokeAsync(
                "choose",
                new Dictionary<string, object?> { ["prompt"] = prompt, ["folders"] = foldersOnly },
                token
            );
    }

    public async Task ListenAsync(
        IEnumerable<ShellCommand> commands,
        Action<uint> invoke,
        CancellationToken token
    )
    {
        if (!Supported)
            return;
        var items = commands
            .Select(c =>
                (object)
                    new Dictionary<string, object?>
                    {
                        ["group"] = c.Group,
                        ["label"] = c.Label,
                        ["id"] = (long)c.Id,
                        ["key"] = c.Key,
                        ["role"] = c.Role,
                        ["option"] = c.Option,
                    }
            )
            .ToArray();
        await Channel.InvokeAsync("install", items, token).ConfigureAwait(false);
        while (!token.IsCancellationRequested)
        {
            var id = await Channel.InvokeAsync("next", null, token).ConfigureAwait(false);
            if (id is not long command)
                return;
            dispatcher.Post(() =>
            {
                if (!token.IsCancellationRequested)
                    invoke(checked((uint)command));
            });
        }
    }
}
