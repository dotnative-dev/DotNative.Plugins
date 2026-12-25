import Foundation

/// Implements the generated `PreferencesApi` (see DotNative.Preferences.Contracts.g.swift, generated from
/// PreferencesContract.cs). Values live in a per-application `UserDefaults` suite as JSON
/// `{type, value}` data, so a read can tell which type was stored. iOS and macOS share this file.
@MainActor final class PreferencesPlugin: PreferencesApi {
  private static var instance: PreferencesPlugin?
  static func register() {
    guard instance == nil else { return }
    let plugin = PreferencesPlugin()
    instance = plugin
    PreferencesApiChannel.register(plugin)
  }

  private func suite(_ applicationId: String?) throws -> (UserDefaults, String) {
    let app = (applicationId?.isEmpty == false ? applicationId : nil) ?? Bundle.main.bundleIdentifier
    guard let app, app.range(of: "^[A-Za-z0-9_.-]{1,128}$", options: .regularExpression) != nil,
      let defaults = UserDefaults(suiteName: "dotnative.preferences." + app)
    else { throw ChannelFailure("invalid_arguments", "Invalid preference namespace") }
    return (defaults, "dotnative.preferences." + app)
  }

  private func checked(_ key: String) throws -> String {
    guard !key.isEmpty, key.utf16.count <= 1024, !key.contains("\0") else {
      throw ChannelFailure("invalid_arguments", "Invalid preference key")
    }
    return key
  }

  /// The stored value if it has the `expected` type; nil for a missing key.
  private func load<T>(_ key: String, _ applicationId: String?, _ expected: String, as: T.Type)
    throws -> T?
  {
    let (defaults, _) = try suite(applicationId)
    guard let encoded = defaults.data(forKey: try checked(key)) else { return nil }
    guard let stored = (try? JSONSerialization.jsonObject(with: encoded)) as? [String: Any],
      let type = stored["type"] as? String
    else { throw ChannelFailure("invalid_value", "Invalid preference value") }
    guard type == expected else {
      if ["string", "bool", "integer", "double", "list"].contains(type) {
        throw PreferenceTypeMismatchError("Preference type mismatch")
      }
      throw ChannelFailure("invalid_value", "Invalid preference value")
    }
    if expected == "integer" {
      guard let text = stored["value"] as? String, let number = Int64(text) else {
        throw ChannelFailure("invalid_value", "Invalid preference value")
      }
      return number as? T
    }
    guard let value = stored["value"] as? T else {
      throw ChannelFailure("invalid_value", "Invalid preference value")
    }
    return value
  }

  private func store(_ key: String, _ applicationId: String?, _ type: String, _ value: Any) throws {
    let (defaults, _) = try suite(applicationId)
    let key = try checked(key)
    guard let encoded = try? JSONSerialization.data(withJSONObject: ["type": type, "value": value])
    else { throw ChannelFailure("preferences_failed", "Could not encode preference") }
    guard encoded.count <= 1_048_576 else {
      throw ChannelFailure("invalid_value", "Preference exceeds size limit")
    }
    defaults.set(encoded, forKey: key)
  }

  func getString(key: String, applicationId: String?) throws -> String? {
    try load(key, applicationId, "string", as: String.self)
  }
  func getBool(key: String, applicationId: String?) throws -> Bool? {
    try load(key, applicationId, "bool", as: Bool.self)
  }
  func getInteger(key: String, applicationId: String?) throws -> Int64? {
    try load(key, applicationId, "integer", as: Int64.self)
  }
  func getDouble(key: String, applicationId: String?) throws -> Double? {
    try load(key, applicationId, "double", as: Double.self)
  }
  func getStringList(key: String, applicationId: String?) throws -> [String]? {
    try load(key, applicationId, "list", as: [String].self)
  }

  func contains(key: String, applicationId: String?) throws -> Bool {
    let (defaults, _) = try suite(applicationId)
    return defaults.object(forKey: try checked(key)) != nil
  }

  func setString(key: String, value: String, applicationId: String?) async throws {
    try store(key, applicationId, "string", value)
  }
  func setBool(key: String, value: Bool, applicationId: String?) async throws {
    try store(key, applicationId, "bool", value)
  }
  func setInteger(key: String, value: Int64, applicationId: String?) async throws {
    try store(key, applicationId, "integer", String(value))
  }
  func setDouble(key: String, value: Double, applicationId: String?) async throws {
    guard value.isFinite else { throw ChannelFailure("invalid_value", "Unsupported preference type") }
    try store(key, applicationId, "double", value)
  }
  func setStringList(key: String, value: [String], applicationId: String?) async throws {
    try store(key, applicationId, "list", value)
  }

  func remove(key: String, applicationId: String?) async throws {
    let (defaults, _) = try suite(applicationId)
    defaults.removeObject(forKey: try checked(key))
  }

  func clear(applicationId: String?) async throws {
    let (defaults, name) = try suite(applicationId)
    defaults.removePersistentDomain(forName: name)
  }
}
