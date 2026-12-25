import PDFKit
import UIKit

@_silgen_name("harness_dispatch")
func harnessDispatch(_ channel: UInt32, _ bytes: UnsafePointer<UInt8>, _ count: Int)
@_silgen_name("harness_reply_status")
func harnessReplyStatus(_ id: UInt64) -> Int32

/// Sends one request through the real SDK dispatcher, the way the DotNative core does:
/// `[call id u64][channel u32][kind u32][payload]`, kind 1 = invoke, kind 2 = cancel.
@MainActor enum Wire {
    static var nextId: UInt64 = 1
    static let channel = ChannelDescriptor(name: "dotnative.pdf-view", version: 1).id
    static func send(_ id: UInt64, kind: UInt64, _ payload: PluginValue?) {
        var data = Data()
        PluginCodec.append(id, count: 8, to: &data)
        PluginCodec.append(UInt64(channel), count: 4, to: &data)
        PluginCodec.append(kind, count: 4, to: &data)
        if let payload { try! PluginCodec.encode(payload, into: &data) }
        data.withUnsafeBytes {
            harnessDispatch(channel, $0.bindMemory(to: UInt8.self).baseAddress!, data.count)
        }
    }
    static func invoke(_ method: String, _ arguments: [String: PluginValue]) -> UInt64 {
        let id = nextId
        nextId += 1
        send(
            id, kind: 1,
            .map(["method": .string(method), "arguments": .map(arguments)]))
        return id
    }
    static func cancel(_ id: UInt64) { send(id, kind: 2, nil) }
    /// -1 while pending, 0 success, 1 error, 2 cancelled.
    static func status(_ id: UInt64) -> Int32 { harnessReplyStatus(id) }
}

@main @MainActor final class AppDelegate: UIResponder, UIApplicationDelegate {
    var window: UIWindow?
    func application(
        _ app: UIApplication,
        didFinishLaunchingWithOptions opts: [UIApplication.LaunchOptionsKey: Any]? = nil
    ) -> Bool {
        let w = UIWindow(frame: UIScreen.main.bounds)
        let controller = UIViewController()
        controller.view.backgroundColor = .white
        w.rootViewController = controller
        w.makeKeyAndVisible()
        window = w
        PdfViewPlugin.register()
        Task {
            try? await Task.sleep(nanoseconds: 500_000_000)
            await run(controller)
        }
        return true
    }
    func check(_ ok: Bool, _ reason: String) throws {
        if !ok { throw NSError(domain: reason, code: 1) }
    }
    func pdf(_ view: UIView) -> PDFView? {
        if let x = view as? PDFView { return x }
        for child in view.subviews { if let p = pdf(child) { return p } }
        return nil
    }
    func run(_ controller: UIViewController) async {
        do {
            let path = NSTemporaryDirectory() + "smoke.pdf"
            let renderer = UIGraphicsPDFRenderer(
                bounds: CGRect(x: 0, y: 0, width: 400, height: 600))
            try renderer.writePDF(to: URL(fileURLWithPath: path)) { context in
                for n in 1...2 {
                    context.beginPage()
                    ("PDF PAGE \(n)" as NSString).draw(
                        at: CGPoint(x: 40, y: 100),
                        withAttributes: [.font: UIFont.systemFont(ofSize: 32)])
                }
            }
            func present(_ page: Int64) -> UInt64 {
                Wire.invoke(
                    "present",
                    [
                        "path": .string(path), "title": .string("Native PDF test"),
                        "initialPage": .integer(page), "closeLabel": .string("Close"),
                        "previousLabel": .string("Previous page"),
                        "nextLabel": .string("Next page"),
                    ])
            }
            let directory = Wire.invoke("cacheDirectory", [:])
            try await Task.sleep(nanoseconds: 200_000_000)
            try check(Wire.status(directory) == 0, "cacheDirectory")
            let reply = present(0)
            try await Task.sleep(nanoseconds: 700_000_000)
            try check(Wire.status(reply) == -1, "presentation completed early")
            guard let modal = controller.presentedViewController, let viewer = pdf(modal.view),
                let document = viewer.document
            else { throw NSError(domain: "no native PDFView", code: 1) }
            try check(document.pageCount == 2, "page count")
            viewer.go(to: document.page(at: 1)!)
            try await Task.sleep(nanoseconds: 200_000_000)
            try check(document.index(for: viewer.currentPage!) == 1, "navigation")
            let busy = present(0)
            try await Task.sleep(nanoseconds: 200_000_000)
            try check(Wire.status(busy) == 1, "second viewer must fail with busy")
            Wire.cancel(reply)
            try await Task.sleep(nanoseconds: 600_000_000)
            try check(controller.presentedViewController == nil, "cancel did not dismiss")
            let invalid = present(9)
            try await Task.sleep(nanoseconds: 300_000_000)
            try check(Wire.status(invalid) == 1, "invalid page")
            let again = present(0)
            try await Task.sleep(nanoseconds: 500_000_000)
            try check(Wire.status(again) == -1, "reopen")
            Wire.cancel(again)
            try await Task.sleep(nanoseconds: 600_000_000)
            try
                "PASS native iOS PDF: PDFKit view, 2 pages, navigation, cancellation, invalid page, reopen"
                .write(
                    toFile: NSHomeDirectory() + "/Documents/result.txt", atomically: true,
                    encoding: .utf8)
        } catch {
            try? "FAIL: \(error)".write(
                toFile: NSHomeDirectory() + "/Documents/result.txt", atomically: true,
                encoding: .utf8)
        }
    }
}
