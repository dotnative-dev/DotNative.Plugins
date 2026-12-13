using Microsoft.Extensions.DependencyInjection;

namespace DotNative.Cognito;

public static class CognitoServiceProviderExtensions
{
    extension(IServiceProvider services)
    {
        public ICognitoHostedUi CognitoHostedUi => services.GetRequiredService<ICognitoHostedUi>();
    }
}
