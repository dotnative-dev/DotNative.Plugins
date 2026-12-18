using DotNative.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DotNative.WebViews;

public interface IWebView
{
    Task OpenAsync(
        Uri uri,
        WebViewOptions? options = null,
        CancellationToken cancellationToken = default
    );
    Task<bool> GoBackAsync(CancellationToken cancellationToken = default);
    Task<bool> GoForwardAsync(CancellationToken cancellationToken = default);
    Task ReloadAsync(CancellationToken cancellationToken = default);
    Task StopLoadingAsync(CancellationToken cancellationToken = default);
    Task CloseAsync(CancellationToken cancellationToken = default);
    Task<string?> GetCurrentUrlAsync(CancellationToken cancellationToken = default);
    Task<string?> EvaluateJavaScriptAsync(
        string script,
        CancellationToken cancellationToken = default
    );
}

public sealed record WebViewOptions
{
    public bool JavaScriptEnabled { get; init; }

    public string? UserAgent { get; init; }

    public IReadOnlyDictionary<string, string>? Headers { get; init; }
}

public static class WebViewServices
{
    public static IServiceCollection AddWebView(this IServiceCollection services)
    {
        services.AddWebViewApi();
        services.TryAddSingleton<IWebView, ChannelWebView>();
        return services;
    }
}

internal sealed class ChannelWebView(IWebViewApi api) : IWebView
{
    public Task OpenAsync(
        Uri uri,
        WebViewOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(uri);
        if (
            uri.Scheme is not ("http" or "https")
            || !uri.IsAbsoluteUri
            || string.IsNullOrEmpty(uri.Host)
        )
            throw new ArgumentException(
                "WebView accepts an absolute HTTP or HTTPS URL.",
                nameof(uri)
            );
        options ??= new();
        return api.OpenAsync(
            uri.AbsoluteUri,
            options.JavaScriptEnabled,
            options.UserAgent,
            options.Headers,
            cancellationToken
        );
    }

    public async Task<bool> GoBackAsync(CancellationToken cancellationToken = default) =>
        await api.GoBackAsync(cancellationToken).ConfigureAwait(false);

    public async Task<bool> GoForwardAsync(CancellationToken cancellationToken = default) =>
        await api.GoForwardAsync(cancellationToken).ConfigureAwait(false);

    public Task ReloadAsync(CancellationToken cancellationToken = default) =>
        api.ReloadAsync(cancellationToken);

    public Task StopLoadingAsync(CancellationToken cancellationToken = default) =>
        api.StopAsync(cancellationToken);

    public Task CloseAsync(CancellationToken cancellationToken = default) =>
        api.CloseAsync(cancellationToken);

    public async Task<string?> GetCurrentUrlAsync(CancellationToken cancellationToken = default) =>
        await api.GetCurrentUrlAsync(cancellationToken).ConfigureAwait(false);

    public async Task<string?> EvaluateJavaScriptAsync(
        string script,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(script);
        return await api.EvaluateJavaScriptAsync(script, cancellationToken);
    }
}

[NativeChannel("dotnative.webview", Version = 1)]
internal interface IWebViewApi
{
    Task OpenAsync(
        string url,
        bool javaScriptEnabled,
        string? userAgent,
        IReadOnlyDictionary<string, string>? headers,
        CancellationToken cancellationToken = default
    );
    Task<bool> GoBackAsync(CancellationToken cancellationToken = default);
    Task<bool> GoForwardAsync(CancellationToken cancellationToken = default);
    Task ReloadAsync(CancellationToken cancellationToken = default);
    Task StopAsync(CancellationToken cancellationToken = default);
    Task CloseAsync(CancellationToken cancellationToken = default);
    Task<string?> GetCurrentUrlAsync(CancellationToken cancellationToken = default);
    Task<string?> EvaluateJavaScriptAsync(
        string script,
        CancellationToken cancellationToken = default
    );
}
