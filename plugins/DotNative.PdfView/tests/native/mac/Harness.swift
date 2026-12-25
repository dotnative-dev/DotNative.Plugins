import AppKit
import PDFKit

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
        send(id, kind: 1, .map(["method": .string(method), "arguments": .map(arguments)]))
        return id
    }
    static func cancel(_ id: UInt64) { send(id, kind: 2, nil) }
    /// -1 while pending, 0 success, 1 error, 2 cancelled.
    static func status(_ id: UInt64) -> Int32 { harnessReplyStatus(id) }
}

@main @MainActor final class Harness: NSObject, NSApplicationDelegate {
    var window: NSWindow!
    static func main() {
        let app = NSApplication.shared
        let delegate = Harness()
        app.delegate = delegate
        app.setActivationPolicy(.regular)
        app.run()
    }
    func applicationDidFinishLaunching(_ notification: Notification) {
        window = NSWindow(
            contentRect: NSRect(x: 200, y: 200, width: 900, height: 700),
            styleMask: [.titled, .closable, .resizable], backing: .buffered, defer: false)
        window.contentViewController = NSViewController()
        window.contentViewController!.view = NSView()
        window.makeKeyAndOrderFront(nil)
        NSApp.activate(ignoringOtherApps: true)
        PdfViewPlugin.register()
        Task {
            try? await Task.sleep(nanoseconds: 500_000_000)
            await run()
        }
    }
    func check(_ ok: Bool, _ reason: String) throws {
        if !ok { throw NSError(domain: reason, code: 1) }
    }
    func pdf(_ view: NSView) -> PDFView? {
        if let x = view as? PDFView { return x }
        for child in view.subviews { if let p = pdf(child) { return p } }
        return nil
    }
    func finish(_ message: String, _ code: Int32) {
        print(message)
        exit(code)
    }
    func run() async {
        do {
            let path = NSTemporaryDirectory() + "smoke.pdf"
            let document = NSMutableData()
            var box = CGRect(x: 0, y: 0, width: 400, height: 600)
            let consumer = CGDataConsumer(data: document)!
            let context = CGContext(consumer: consumer, mediaBox: &box, nil)!
            for n in 1...2 {
                context.beginPDFPage(nil)
                NSGraphicsContext.saveGraphicsState()
                NSGraphicsContext.current = NSGraphicsContext(cgContext: context, flipped: false)
                ("PDF PAGE \(n)" as NSString).draw(
                    at: CGPoint(x: 40, y: 400),
                    withAttributes: [.font: NSFont.systemFont(ofSize: 32)])
                NSGraphicsContext.restoreGraphicsState()
                context.endPDFPage()
            }
            context.closePDF()
            try document.write(toFile: path, options: .atomic)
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
            try await Task.sleep(nanoseconds: 900_000_000)
            try check(Wire.status(reply) == -1, "presentation completed early")
            guard let sheet = window.attachedSheet, let content = sheet.contentView,
                let viewer = pdf(content), let doc = viewer.document
            else { throw NSError(domain: "no native PDFView sheet", code: 1) }
            try check(doc.pageCount == 2, "page count")
            viewer.goToNextPage(nil)
            try await Task.sleep(nanoseconds: 300_000_000)
            try check(doc.index(for: viewer.currentPage!) == 1, "navigation")
            let busy = present(0)
            try await Task.sleep(nanoseconds: 200_000_000)
            try check(Wire.status(busy) == 1, "second viewer must fail with busy")
            Wire.cancel(reply)
            try await Task.sleep(nanoseconds: 900_000_000)
            try check(window.attachedSheet == nil, "cancel did not dismiss")
            let invalid = present(9)
            try await Task.sleep(nanoseconds: 300_000_000)
            try check(Wire.status(invalid) == 1, "invalid page")
            let again = present(0)
            try await Task.sleep(nanoseconds: 800_000_000)
            try check(Wire.status(again) == -1 && window.attachedSheet != nil, "reopen")
            // The Close button completes the call successfully.
            guard let sheet2 = window.attachedSheet,
                let close = find(sheet2.contentView!, title: "Close")
            else { throw NSError(domain: "no Close button", code: 1) }
            close.performClick(nil)
            try await Task.sleep(nanoseconds: 900_000_000)
            try check(Wire.status(again) == 0, "close button did not complete the call")
            try check(window.attachedSheet == nil, "close did not dismiss")
            finish(
                "PASS native macOS PDF: PDFKit sheet, 2 pages, navigation, busy, cancellation, invalid page, reopen, close button",
                0)
        } catch {
            finish("FAIL: \(error)", 1)
        }
    }
    func find(_ view: NSView, title: String) -> NSButton? {
        if let b = view as? NSButton, b.title == title { return b }
        for child in view.subviews { if let b = find(child, title: title) { return b } }
        return nil
    }
}
