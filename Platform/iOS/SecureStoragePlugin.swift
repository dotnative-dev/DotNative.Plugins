import Foundation
import Security

/// Implements the generated `SecureStorageApi` (DotNative.SecureStorage.Contracts.g.swift, generated from
/// SecureStorageContract.cs). Requests arrive on the main actor; Keychain calls run on the
/// `KeychainWorker` actor so the UI thread is never blocked.
@MainActor final class SecureStoragePlugin: SecureStorageApi {
  private static var instance: SecureStoragePlugin?
  private let worker = KeychainWorker()

  static func register() {
    guard instance == nil else { return }
    let plugin = SecureStoragePlugin()
    instance = plugin
    SecureStorageApiChannel.register(plugin)
  }

  func read(key: String, applicationId: String?) async throws -> String? {
    let namespace = try Self.namespace(applicationId)
    let result = try finish(await worker.read(namespace, key: try Self.checked(key)))
    if case .text(let value) = result { return value }
    return nil
  }

  func write(key: String, value: String, applicationId: String?) async throws {
    let namespace = try Self.namespace(applicationId)
    guard value.utf16.count <= 4 * 1024 * 1024 else {
      throw ChannelFailure("invalid_argument", "Invalid secure-storage value")
    }
    _ = try finish(await worker.write(namespace, key: try Self.checked(key), value: value))
  }

  func delete(key: String, applicationId: String?) async throws {
    let namespace = try Self.namespace(applicationId)
    _ = try finish(await worker.delete(namespace, key: try Self.checked(key)))
  }

  func readAll(applicationId: String?) async throws -> [String: String] {
    let namespace = try Self.namespace(applicationId)
    let result = try finish(await worker.readAll(namespace))
    if case .values(let values) = result { return values }
    return [:]
  }

  func deleteAll(applicationId: String?) async throws {
    let namespace = try Self.namespace(applicationId)
    _ = try finish(await worker.deleteAll(namespace))
  }

  private func finish(_ result: KeychainResult) throws -> KeychainResult {
    try Task.checkCancellation()
    if case .failure(let status) = result {
      throw ChannelFailure(
        "secure_storage_unavailable",
        "Keychain operation failed (OSStatus \(status)). No plaintext fallback was used.")
    }
    return result
  }

  private static func namespace(_ applicationId: String?) throws -> String {
    let namespace =
      (applicationId?.isEmpty == false ? applicationId : nil) ?? Bundle.main.bundleIdentifier
    guard let namespace,
      namespace.range(of: "^[A-Za-z0-9_.-]{1,128}$", options: .regularExpression) != nil,
      namespace != ".", namespace != ".."
    else { throw ChannelFailure("invalid_argument", "Invalid application identifier") }
    return namespace
  }

  private static func checked(_ key: String) throws -> String {
    guard !key.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty,
      key.utf16.count <= 1024, !key.contains("\0")
    else { throw ChannelFailure("invalid_argument", "Invalid secure-storage key") }
    return key
  }
}
