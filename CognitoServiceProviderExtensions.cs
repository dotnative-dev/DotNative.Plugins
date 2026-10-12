using Microsoft.Extensions.DependencyInjection;

namespace DotNative.Cognito;

public static class CognitoServiceProviderExtensions
{
#if NET10_0_OR_GREATER
    extension(IServiceProvider services)
    {
        public ICognitoHostedUi CognitoHostedUi => services.GetRequiredService<ICognitoHostedUi>();
    }
#else
    public static ICognitoHostedUi CognitoHostedUi(this IServiceProvider services) =>
        services.GetRequiredService<ICognitoHostedUi>();
#endif
}
