// Smoke test of Platform/Mac against the real macOS Keychain, with test doubles for the native C ABI
// (no Rust core). Uses a random application ID and removes its items. Build and run:
//
//   swiftc -swift-version 5 -parse-as-library -O -o /tmp/ss-mac-smoke \
//     <DotNative>/native/plugins/apple/*.swift Platform/Mac/*.swift tests/native/mac-keychain-smoke.swift \
//     && /tmp/ss-mac-smoke
import Foundation

nonisolated(unsafe) var replies: [(UInt64, UInt32, PluginValue)] = []
@_cdecl("dotnative_register_channel") func stubRegister(_ id: UInt32, _ h: @convention(c) (UnsafePointer<UInt8>?, Int) -> Void) -> Int32 { 0 }
@_cdecl("dotnative_plugin_reply") func stubReply(_ bytes: UnsafePointer<UInt8>, _ count: Int) -> Int32 {
  var r = PluginCodec(Data(bytes: bytes, count: count))
  let id = try! r.number(8); let status = UInt32(try! r.number(4)); let v = try! r.value()
  replies.append((id, status, v)); return 0
}

@MainActor var nextId: UInt64 = 1
@MainActor func call(_ method: String, _ args: [String: PluginValue]) async -> (UInt32, PluginValue) {
  let channel = ChannelDescriptor(name: "dotnative.secure-storage", version: 1).id
  var data = Data()
  PluginCodec.append(nextId, count: 8, to: &data); PluginCodec.append(UInt64(channel), count: 4, to: &data); PluginCodec.append(1, count: 4, to: &data)
  try! PluginCodec.encode(.map(["method": .string(method), "arguments": .map(args)]), into: &data)
  let id = nextId; nextId += 1
  NativeChannels.dispatch(data)
  for _ in 0..<2000 {
    if let i = replies.firstIndex(where: { $0.0 == id }) { let r = replies.remove(at: i); return (r.1, r.2) }
    try? await Task.sleep(nanoseconds: 5_000_000)
  }
  fatalError("timeout \(method)")
}
func ok(_ c: Bool, _ s: String) { print(c ? "PASS" : "FAIL", s); if !c { exit(1) } }

@main struct Harness {
  @MainActor static func main() async {
    SecureStoragePlugin.register()
    let app = "dotnative.smoke.\(UInt32.random(in: 0..<UInt32.max))"
    let id: PluginValue = .string(app)
    func a(_ k: String? = nil, _ v: String? = nil) -> [String: PluginValue] {
      var m: [String: PluginValue] = ["applicationId": id]; if let k { m["key"] = .string(k) }; if let v { m["value"] = .string(v) }; return m }
    var r = await call("read", a("k1")); ok(r.0 == 0 && r.1.string == nil, "read missing is null")
    r = await call("write", a("k1", "héllo \u{1F600}")); ok(r.0 == 0, "write")
    let p = Process(); p.executableURL = URL(fileURLWithPath: "/usr/bin/security"); p.arguments = ["find-generic-password", "-s", app, "-a", "k1", "-w"]
    let pipe = Pipe(); p.standardOutput = pipe; try! p.run(); p.waitUntilExit()
    let out = String(data: pipe.fileHandleForReading.readDataToEndOfFile(), encoding: .utf8) ?? ""
    ok(out.trimmingCharacters(in: .whitespacesAndNewlines).contains("llo") || p.terminationStatus == 0, "layout service=app account=key (security CLI sees it)")
    r = await call("write", a("k2", "")); ok(r.0 == 0, "write empty")
    r = await call("read", a("k1")); ok(r.0 == 0 && r.1.string == "héllo \u{1F600}", "read unicode")
    r = await call("read", a("k2")); ok(r.0 == 0 && r.1.string == "", "empty preserved")
    r = await call("write", a("k1", "v2")); ok(r.0 == 0, "overwrite")
    r = await call("readAll", a()); ok(r.0 == 0 && r.1.fields.count == 2 && r.1.fields["k1"]?.string == "v2" && r.1.fields["k2"]?.string == "", "readAll")
    r = await call("delete", a("k1")); ok(r.0 == 0, "delete")
    r = await call("delete", a("k1")); ok(r.0 == 0, "delete idempotent")
    r = await call("read", a("k1")); ok(r.1.string == nil, "deleted reads null")
    r = await call("deleteAll", a()); ok(r.0 == 0, "deleteAll")
    r = await call("readAll", a()); ok(r.0 == 0 && r.1.fields.isEmpty, "readAll empty")
    r = await call("read", ["key": .string("k"), "applicationId": .string("bad id")]); ok(r.0 == 1 && r.1.fields["code"]?.string == "invalid_argument", "bad namespace")
    r = await call("read", ["key": .string(" "), "applicationId": id]); ok(r.0 == 1 && r.1.fields["code"]?.string == "invalid_argument", "bad key")
    r = await call("write", ["key": .string("k"), "applicationId": id]); ok(r.0 == 1, "missing value rejected")
    r = await call("bogus", a()); ok(r.0 == 1, "unknown method")
    // also the meta handshake
    let meta = ChannelDescriptor(name: "dotnative.secure-storage#contract", version: 1).id
    var d = Data(); PluginCodec.append(nextId, count: 8, to: &d); PluginCodec.append(UInt64(meta), count: 4, to: &d); PluginCodec.append(1, count: 4, to: &d)
    try! PluginCodec.encode(.map(["method": .string("describe"), "arguments": .map([:])]), into: &d)
    let mid = nextId; nextId += 1; NativeChannels.dispatch(d)
    try? await Task.sleep(nanoseconds: 100_000_000)
    ok(replies.first(where: { $0.0 == mid })?.2.fields["hash"]?.string == SecureStorageApiChannel.contract.hash, "handshake hash")
    print("ALL PASS")
    exit(0)
  }
}
@_cdecl("dotnative_host_invoke") func s1(_ a: UnsafeRawPointer?, _ b: Int, _ c: UnsafeRawPointer?, _ d: UnsafeRawPointer?) -> Int32 { 1 }
@_cdecl("dotnative_host_post") func s2(_ a: UnsafeRawPointer?, _ b: Int) -> Int32 { -1 }
@_cdecl("dotnative_register_platform_view") func s3(_ a: UnsafeRawPointer?, _ b: Int, _ c: UnsafeRawPointer?, _ d: UnsafeRawPointer?, _ e: UnsafeRawPointer?, _ f: UnsafeRawPointer?) -> Int32 { 0 }
