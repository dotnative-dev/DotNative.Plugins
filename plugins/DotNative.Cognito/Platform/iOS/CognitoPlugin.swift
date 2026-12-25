import AuthenticationServices
import UIKit

/// Implements the generated `CognitoHostedUiApi` (see DotNative.Cognito.Contracts.g.swift, generated from
/// CognitoHostedUiContract.cs). Presentation and replies run on the main actor.
@MainActor final class CognitoPlugin: CognitoHostedUiApi {
    private static var instance: CognitoPlugin?

    static func register() {
        guard instance == nil else { return }
        let plugin = CognitoPlugin()
        instance = plugin
        CognitoHostedUiApiChannel.register(plugin)
    }

    func signIn(operationId: String, url: String, host: String, scheme: String, private preferPrivate: Bool)
        async throws -> String
    {
        try await withTaskCancellationHandler {
            try await withCheckedThrowingContinuation { continuation in
                // The call was cancelled (or the session reset) before this task started.
                if Task.isCancelled {
                    continuation.resume(throwing: ChannelFailure("authentication_cancelled", "authentication_cancelled"))
                    return
                }
                HostedSignIn.start(
                    id: operationId, url: url, host: host, scheme: scheme, preferPrivate: preferPrivate
                ) { value, error in
                    if let value {
                        continuation.resume(returning: value)
                    } else {
                        continuation.resume(
                            throwing: ChannelFailure(error ?? "authentication_failed", error ?? "Authentication failed"))
                    }
                }
            }
        } onCancel: {
            // Managed code cancelled the call: dismiss the browser session of this operation.
            Task { @MainActor in HostedSignIn.cancel(id: operationId) }
        }
    }

    func cancel(operationId: String) async throws {
        HostedSignIn.cancel(id: operationId)
    }
}

@MainActor final class HostedSignIn: NSObject, ASWebAuthenticationPresentationContextProviding {
    private static var active: HostedSignIn?
    private var session: ASWebAuthenticationSession?
    private let window: UIWindow
    private var id = ""
    private var completion: ((String?, String?) -> Void)?
    static func cancel(id: String) {
        guard let owner = active, owner.id == id else { return }
        active = nil
        owner.session?.cancel()
        owner.session = nil
        let callback = owner.completion
        owner.completion = nil
        callback?(nil, "authentication_cancelled")
    }

    private init(window: UIWindow) {
        self.window = window
    }

    func presentationAnchor(for session: ASWebAuthenticationSession) -> ASPresentationAnchor {
        window
    }

    static func start(
        id: String,
        url: String,
        host: String,
        scheme: String,
        preferPrivate: Bool,
        completion: @escaping (String?, String?) -> Void
    ) {
        guard active == nil else {
            completion(nil, "authentication_busy")
            return
        }
        guard
            let target = URL(string: url),
            target.scheme == "https",
            target.host == host,
            !host.isEmpty,
            !scheme.isEmpty,
            scheme != "http",
            scheme != "https",
            let window = NativeChannels.presenter?.view.window
        else {
            completion(nil, "invalid_authentication_url")
            return
        }
        let owner = HostedSignIn(window: window)
        owner.id = id
        owner.completion = completion
        let session = ASWebAuthenticationSession(url: target, callbackURLScheme: scheme) {
            url, error in
            Task { @MainActor in
                guard active === owner else { return }
                owner.session = nil
                owner.completion = nil
                active = nil
                if let url {
                    completion(url.absoluteString, nil)
                } else if let error = error as? ASWebAuthenticationSessionError,
                    error.code == .canceledLogin
                {
                    completion(nil, "authentication_cancelled")
                } else {
                    completion(nil, error?.localizedDescription ?? "authentication_failed")
                }
            }
        }
        session.presentationContextProvider = owner
        session.prefersEphemeralWebBrowserSession = preferPrivate
        owner.session = session
        active = owner
        if !session.start() {
            active = nil
            owner.completion = nil
            completion(nil, "authentication_failed")
        }
    }
}
