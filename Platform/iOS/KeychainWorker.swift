import Foundation
import Security

// One actor serializes all operations away from the renderer UI thread.
actor KeychainWorker {
  func query(_ namespace: String, key: String? = nil) -> [String: Any] {
    var query: [String: Any] = [
      kSecClass as String: kSecClassGenericPassword,
      kSecAttrService as String: "dotnative.secure-storage.\(namespace)",
      kSecAttrSynchronizable as String: false,
    ]
    if let key { query[kSecAttrAccount as String] = key }
    return query
  }
}

enum KeychainResult: Sendable {
  case empty
  case text(String)
  case values([String: String])
  case failure(OSStatus)
}
