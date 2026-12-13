using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DotNative.Cognito;

public static class CognitoServiceCollectionExtensions
{
    public static IServiceCollection AddCognitoHostedUi(
        this IServiceCollection services,
        CognitoHostedUiConfiguration configuration
    )
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        services.TryAddSingleton(configuration);
        services.AddCognitoHostedUiApi();
        services.TryAddSingleton<ICognitoHostedUi>(provider => new CognitoHostedUi(
            provider.GetRequiredService<ICognitoHostedUiApi>(),
            provider.GetRequiredService<CognitoHostedUiConfiguration>()
        ));
        return services;
    }
}
