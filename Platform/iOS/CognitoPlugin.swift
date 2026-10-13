import AuthenticationServices
import UIKit

@MainActor final class CognitoPlugin {
    private static var instance: CognitoPlugin?

    static func register() {
        if instance == nil {
            instance = CognitoPlugin()
        }
    }

    private init() {
        NativeChannels.channel("dotnative.cognito").handle("cancel") { arguments, reply in
            if let id = arguments.fields["operationId"]?.string { HostedSignIn.cancel(id: id) }
            reply.success(.null)
        }
        NativeChannels.channel("dotnative.cognito").handle("signIn") { arguments, reply in
            let fields = arguments.fields
            guard
                let operationId = fields["operationId"]?.string,
                let url = fields["url"]?.string,
                let host = fields["host"]?.string,
                let scheme = fields["scheme"]?.string
            else {
                reply.failure("invalid_arguments", "Expected authentication URL, host and scheme")
                return
            }
            let preferPrivate: Bool
            if let raw = fields["private"], case .bool(let value) = raw {
                preferPrivate = value
            } else {
                preferPrivate = false
            }
            HostedSignIn.start(id: operationId, url: url, host: host, scheme: scheme, preferPrivate: preferPrivate) {
                value, error in
                if let value {
                    reply.success(.string(value))
                } else {
                    reply.failure(error ?? "authentication_failed", error ?? "Authentication failed")
                }
            }
        }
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
