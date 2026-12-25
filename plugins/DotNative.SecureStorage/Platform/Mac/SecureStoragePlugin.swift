import Foundation
import Security

/// Implements the generated `SecureStorageApi` (DotNative.SecureStorage.Contracts.g.swift, generated from
/// SecureStorageContract.cs). Requests arrive on the main actor; Keychain calls run on the
/// `KeychainWorker` actor so the UI thread is never blocked. This is the desktop (macOS)
/// flavour; the iOS one uses a different service name and accessibility class.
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
    let result = try await perform(.read(try Self.checked(key)), applicationId)
    if case .text(let value) = result { return value }
    return nil
  }

  func write(key: String, value: String, applicationId: String?) async throws {
    guard value.utf16.count <= 4 * 1024 * 1024 else {
      throw ChannelFailure("invalid_argument", "Invalid secure-storage value")
    }
    _ = try await perform(.write(try Self.checked(key), value), applicationId)
  }

  func delete(key: String, applicationId: String?) async throws {
    _ = try await perform(.delete(try Self.checked(key)), applicationId)
  }

  func readAll(applicationId: String?) async throws -> [String: String] {
    let result = try await perform(.readAll, applicationId)
    if case .values(let values) = result { return values }
    return [:]
  }

  func deleteAll(applicationId: String?) async throws {
    _ = try await perform(.deleteAll, applicationId)
  }

  private func perform(_ operation: KeychainOperation, _ applicationId: String?) async throws
    -> KeychainResult
  {
    let namespace =
      (applicationId?.isEmpty == false ? applicationId : nil) ?? Bundle.main.bundleIdentifier
    guard let namespace,
      namespace.range(of: "^[A-Za-z0-9_.-]{1,128}$", options: .regularExpression) != nil,
      namespace != ".", namespace != ".."
    else { throw ChannelFailure("invalid_argument", "Invalid application identifier") }
    let result = await worker.perform(operation, namespace)
    try Task.checkCancellation()
    if case .failure(let status) = result {
      throw ChannelFailure(
        "secure_storage_unavailable",
        "Keychain operation failed (OSStatus \(status)). No plaintext fallback was used.")
    }
    return result
  }

  private static func checked(_ key: String) throws -> String {
    guard !key.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty,
      key.utf16.count <= 1024, !key.contains("\0")
    else { throw ChannelFailure("invalid_argument", "Invalid secure-storage key") }
    return key
  }
}

private enum KeychainOperation: Sendable {
  case read(String)
  case write(String, String)
  case delete(String)
  case readAll
  case deleteAll
}

private enum KeychainResult: Sendable {
  case empty
  case text(String)
  case values([String: String])
  case failure(OSStatus)
}

// Serializes Keychain operations away from the main thread. Items are generic-password items
// whose service is the application ID and whose account is the key: the layout the managed
// desktop implementation (SystemSecureStorage) uses, so both read the same secrets.
private actor KeychainWorker {
  func perform(_ operation: KeychainOperation, _ namespace: String) -> KeychainResult {
    if Task.isCancelled { return .empty }
    var query: [String: Any] = [
      kSecClass as String: kSecClassGenericPassword,
      kSecAttrService as String: namespace,
    ]
    var status: OSStatus = errSecSuccess
    switch operation {
    case .write(let key, let value):
      query[kSecAttrAccount as String] = key
      let updates: [String: Any] = [kSecValueData as String: Data(value.utf8)]
      status = SecItemUpdate(query as CFDictionary, updates as CFDictionary)
      if status == errSecItemNotFound {
        var add = query
        add[kSecValueData as String] = Data(value.utf8)
        status = SecItemAdd(add as CFDictionary, nil)
        // Another process may have created the item between update and add.
        if status == errSecDuplicateItem {
          status = SecItemUpdate(query as CFDictionary, updates as CFDictionary)
        }
      }
    case .delete(let key):
      query[kSecAttrAccount as String] = key
      status = SecItemDelete(query as CFDictionary)
      if status == errSecItemNotFound { status = errSecSuccess }
    case .deleteAll:
      status = SecItemDelete(query as CFDictionary)
      if status == errSecItemNotFound { status = errSecSuccess }
    case .read(let key):
      return read(query, key)
    case .readAll:
      // The file-based macOS keychain cannot return data for a multi-item match: list the
      // accounts first, then read each secret.
      query[kSecReturnAttributes as String] = true
      query[kSecMatchLimit as String] = kSecMatchLimitAll
      var item: CFTypeRef?
      status = SecItemCopyMatching(query as CFDictionary, &item)
      if status == errSecItemNotFound { return .values([:]) }
      guard status == errSecSuccess else { return .failure(status) }
      guard let rows = item as? [[String: Any]] else { return .failure(errSecDecode) }
      var values: [String: String] = [:]
      query.removeValue(forKey: kSecReturnAttributes as String)
      query.removeValue(forKey: kSecMatchLimit as String)
      for row in rows {
        guard let account = row[kSecAttrAccount as String] as? String
        else { return .failure(errSecDecode) }
        switch read(query, account) {
        case .text(let value): values[account] = value
        case .empty: continue  // deleted meanwhile
        default: return .failure(errSecDecode)
        }
      }
      return .values(values)
    }
    return status == errSecSuccess ? .empty : .failure(status)
  }

  private func read(_ base: [String: Any], _ key: String) -> KeychainResult {
    var query = base
    query[kSecAttrAccount as String] = key
    query[kSecReturnData as String] = true
    query[kSecMatchLimit as String] = kSecMatchLimitOne
    var item: CFTypeRef?
    let status = SecItemCopyMatching(query as CFDictionary, &item)
    if status == errSecItemNotFound { return .empty }
    guard status == errSecSuccess else { return .failure(status) }
    guard let data = item as? Data, let value = String(data: data, encoding: .utf8)
    else { return .failure(errSecDecode) }
    return .text(value)
  }
}
