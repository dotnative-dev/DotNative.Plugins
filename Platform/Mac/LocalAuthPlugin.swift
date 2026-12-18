import Foundation
@preconcurrency import LocalAuthentication

@MainActor final class LocalAuthPlugin: AuthenticationApi {
    static func register() { AuthenticationApiChannel.register(LocalAuthPlugin()) }

    private func policy(_ allowDeviceCredential: Bool) -> LAPolicy {
        allowDeviceCredential
            ? .deviceOwnerAuthentication : .deviceOwnerAuthenticationWithBiometrics
    }

    func canAuthenticate(allowDeviceCredential: Bool) async throws -> Bool {
        LAContext().canEvaluatePolicy(policy(allowDeviceCredential), error: nil)
    }

    func authenticate(reason: String, allowDeviceCredential: Bool) async throws -> Bool {
        try Task.checkCancellation()
        guard !reason.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty,
            reason.utf16.count <= 512
        else {
            throw ChannelFailure("invalid_argument", "An authentication reason is required")
        }
        let context = LAContext()
        let selected = policy(allowDeviceCredential)
        var error: NSError?
        guard context.canEvaluatePolicy(selected, error: &error) else {
            throw ChannelFailure(
                "not_available",
                error?.localizedDescription ?? "No authentication method is available")
        }
        return try await withTaskCancellationHandler {
            do {
                return try await context.evaluatePolicy(selected, localizedReason: reason)
            } catch {
                try Task.checkCancellation()
                if (error as? LAError)?.code == .userCancel { return false }
                throw ChannelFailure("authentication_failed", error.localizedDescription)
            }
        } onCancel: {
            context.invalidate()
        }
    }
}
