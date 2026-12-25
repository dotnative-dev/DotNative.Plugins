using DotNative;
using DotNative.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DotNative.Toast;

// ─────────────────────────────────────────────────────────────
// Public API
// ─────────────────────────────────────────────────────────────

public interface IToast
{
    Task ShowAsync(
        string message,
        CancellationToken cancellationToken = default);
}

// ─────────────────────────────────────────────────────────────
// Dependency Injection
// ─────────────────────────────────────────────────────────────

public static class ToastServices
{
    public static IServiceCollection AddToast(
        this IServiceCollection services)
    {
        services.AddToastApi();
        services.TryAddSingleton<IToast, ToastService>();
        return services;
    }
}

// ─────────────────────────────────────────────────────────────
// Implementation
// ─────────────────────────────────────────────────────────────

internal sealed class ToastService(
#if !SHARED_PLUGIN_SDK
    IToastApi api,
    PresentationTarget target,
    IOverlayPresenter overlays
#else
    IToastApi api
#endif
) : IToast
{
    public Task ShowAsync(
        string message,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);

        if (message.Length > 2_000)
            throw new ArgumentOutOfRangeException(nameof(message));

#if !SHARED_PLUGIN_SDK
        if (target.Platform is NativePlatform.Windows or NativePlatform.Linux)
            return ShowDesktopAsync(message, cancellationToken);
#endif
        return api.ShowAsync(message, cancellationToken);
    }

#if !SHARED_PLUGIN_SDK
    // Windows and Linux show a native popup. A host without the native plugin (for example a
    // custom host that does not compile Platform/Windows or Platform/Linux) answers
    // missing_plugin; the DotNative banner above the application tree stands in then.
    private async Task ShowDesktopAsync(string message, CancellationToken cancellationToken)
    {
        try
        {
            await api.ShowAsync(message, cancellationToken);
        }
        catch (PluginException error) when (error.Code == "missing_plugin")
        {
            await new DesktopToast(overlays).ShowAsync(message, cancellationToken);
        }
    }
}

internal sealed class DesktopToast(IOverlayPresenter overlays)
{
    public async Task ShowAsync(
        string message,
        CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            timeout.Token
        );
        try
        {
            await overlays.ShowAsync<bool>(
                dismiss => new ToastBanner(message, () => dismiss(true)),
                linked.Token
            );
        }
        catch (OperationCanceledException)
            when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        { }
    }
}

internal sealed class ToastBanner(string message, Action dismiss) : Component
{
    public override Element Build() =>
        new VStack(
            new Button(message, dismiss)
                .Padding(16, 10)
                .FontSize(16)
                .ForegroundColor(new Color(128, 128, 128))
                .BackgroundColor(new Color(246, 246, 246))
                .CornerRadius(10)
        )
            .MainAlignment(MainAxisAlignment.End)
            .CrossAlignment(CrossAxisAlignment.Center)
            .Padding(24, 24, 24, 48)
            .WidthPercent(100)
            .HeightPercent(100);
}
#else
}
#endif
