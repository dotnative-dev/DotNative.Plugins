#include "CognitoLoopbackAuth.hpp"

// Entry point. A session reset cancels the sign-in that is still waiting for the browser.
void CognitoPlugin(const dotnative::PluginRegistrar &registrar) {
  auto state = std::make_shared<dotnative_cognito::State>();
  DotNative::Cognito::RegisterCognitoHostedUiApi(registrar, std::make_shared<dotnative_cognito::HostedUi>(state));
  auto &channel = registrar.Channel(DotNative::Cognito::CognitoHostedUiApiContract.name,
                                    DotNative::Cognito::CognitoHostedUiApiContract.version);
  channel.OnReset = [state] { dotnative_cognito::HostedUi::Cancel(state, nullptr); };
}
