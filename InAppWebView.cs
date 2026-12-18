using DotNative.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DotNative.InAppWebView;

public interface IInAppWebView
{
    Task OpenAsync(
        Uri uri,
        InAppWebViewOptions? options = null,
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
    Task LoadHtmlAsync(string html, Uri baseUri, CancellationToken cancellationToken = default);
    Task SetCookieAsync(
        Uri uri,
        string name,
        string value,
        CancellationToken cancellationToken = default
    );
    Task<string> GetCookiesAsync(Uri uri, CancellationToken cancellationToken = default);
    Task ClearCookiesAsync(CancellationToken cancellationToken = default);
}

public sealed record InAppWebViewOptions
{
    public bool JavaScriptEnabled { get; init; }

    public string? UserAgent { get; init; }

    public IReadOnlyDictionary<string, string>? Headers { get; init; }
}

public static class InAppWebViewServices
{
    public static IServiceCollection AddInAppWebView(this IServiceCollection services)
    {
        services.AddInAppWebViewApi();
        services.TryAddSingleton<IInAppWebView, ChannelInAppWebView>();
        return services;
    }
}

internal sealed class ChannelInAppWebView(IInAppWebViewApi api) : IInAppWebView
{
    public Task OpenAsync(
        Uri uri,
        InAppWebViewOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        ValidateUri(uri);
        options ??= new();
        return api.OpenAsync(
            uri.AbsoluteUri,
            options.JavaScriptEnabled,
            options.UserAgent,
            options.Headers,
            cancellationToken
        );
    }

    public Task<bool> GoBackAsync(CancellationToken cancellationToken = default) =>
        api.GoBackAsync(cancellationToken);

    public Task<bool> GoForwardAsync(CancellationToken cancellationToken = default) =>
        api.GoForwardAsync(cancellationToken);

    public Task ReloadAsync(CancellationToken cancellationToken = default) =>
        api.ReloadAsync(cancellationToken);

    public Task StopLoadingAsync(CancellationToken cancellationToken = default) =>
        api.StopAsync(cancellationToken);

    public Task CloseAsync(CancellationToken cancellationToken = default) =>
        api.CloseAsync(cancellationToken);

    public Task<string?> GetCurrentUrlAsync(CancellationToken cancellationToken = default) =>
        api.GetCurrentUrlAsync(cancellationToken);

    public Task<string?> EvaluateJavaScriptAsync(
        string script,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(script);
        return api.EvaluateJavaScriptAsync(script, cancellationToken);
    }

    public Task LoadHtmlAsync(
        string html,
        Uri baseUri,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(html);
        ValidateUri(baseUri);
        return api.LoadHtmlAsync(html, baseUri.AbsoluteUri, cancellationToken);
    }

    public Task SetCookieAsync(
        Uri uri,
        string name,
        string value,
        CancellationToken cancellationToken = default
    )
    {
        ValidateUri(uri);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(value);
        if (
            name.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            || value.Contains('\r')
            || value.Contains('\n')
        )
            throw new ArgumentException("Cookie name or value contains an invalid character.");
        return api.SetCookieAsync(uri.AbsoluteUri, name, value, cancellationToken);
    }

    public async Task<string> GetCookiesAsync(
        Uri uri,
        CancellationToken cancellationToken = default
    )
    {
        ValidateUri(uri);
        return await api.GetCookiesAsync(uri.AbsoluteUri, cancellationToken).ConfigureAwait(false)
            ?? "";
    }

    public Task ClearCookiesAsync(CancellationToken cancellationToken = default) =>
        api.ClearCookiesAsync(cancellationToken);

    private static void ValidateUri(Uri uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        if (
            !uri.IsAbsoluteUri
            || uri.Scheme is not ("http" or "https")
            || string.IsNullOrWhiteSpace(uri.Host)
        )
            throw new ArgumentException("An absolute HTTP or HTTPS URL is required.", nameof(uri));
    }
}

[NativeChannel("dotnative.inapp-webview", Version = 1)]
internal interface IInAppWebViewApi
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
    Task LoadHtmlAsync(string html, string baseUrl, CancellationToken cancellationToken = default);
    Task SetCookieAsync(
        string url,
        string name,
        string value,
        CancellationToken cancellationToken = default
    );
    Task<string?> GetCookiesAsync(string url, CancellationToken cancellationToken = default);
    Task ClearCookiesAsync(CancellationToken cancellationToken = default);
}
