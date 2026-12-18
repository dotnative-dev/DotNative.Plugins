import AppKit
import Foundation
import WebKit

@MainActor
private final class BrowserWindow: NSWindowController, WKNavigationDelegate, NSWindowDelegate {
    let browser: WKWebView
    private let titleLabel = NSTextField(labelWithString: "")
    private var actionTargets: [ActionTarget] = []
    var onWindowClosed: (() -> Void)?

    init(url: URL, javaScriptEnabled: Bool, userAgent: String?, headers: [String: String]?) {
        let configuration = WKWebViewConfiguration()
        configuration.defaultWebpagePreferences.allowsContentJavaScript = javaScriptEnabled
        browser = WKWebView(frame: .zero, configuration: configuration)
        let content = NSView(frame: NSRect(x: 0, y: 0, width: 1000, height: 720))
        let window = NSWindow(
            contentRect: content.frame,
            styleMask: [.titled, .closable, .miniaturizable, .resizable], backing: .buffered,
            defer: false)
        window.title = url.host ?? "WebView"
        window.contentView = content
        super.init(window: window)
        let toolbar = NSStackView()
        toolbar.orientation = .horizontal
        toolbar.spacing = 10
        toolbar.translatesAutoresizingMaskIntoConstraints = false
        titleLabel.lineBreakMode = .byTruncatingMiddle
        let back = button("Back") {
            [weak self] in
            if self?.browser.canGoBack == true {
                self?.browser.goBack()
            }
        }
        let forward = button("Forward") {
            [weak self] in
            if self?.browser.canGoForward == true {
                self?.browser.goForward()
            }
        }
        let reload = button("Reload") {
            [weak self] in self?.browser.reload()
        }
        let close = button("Close") {
            [weak self] in self?.close()
        }
        [back, forward, reload, titleLabel, close].forEach(toolbar.addArrangedSubview)
        browser.translatesAutoresizingMaskIntoConstraints = false
        browser.navigationDelegate = self
        content.addSubview(toolbar)
        content.addSubview(browser)
        NSLayoutConstraint.activate([
            toolbar.topAnchor.constraint(equalTo: content.topAnchor, constant: 10),
            toolbar.leadingAnchor.constraint(equalTo: content.leadingAnchor, constant: 12),
            toolbar.trailingAnchor.constraint(equalTo: content.trailingAnchor, constant: -12),
            toolbar.heightAnchor.constraint(equalToConstant: 32),
            browser.topAnchor.constraint(equalTo: toolbar.bottomAnchor, constant: 8),
            browser.leadingAnchor.constraint(equalTo: content.leadingAnchor),
            browser.trailingAnchor.constraint(equalTo: content.trailingAnchor),
            browser.bottomAnchor.constraint(equalTo: content.bottomAnchor),
        ])
        window.delegate = self
        if let userAgent, !userAgent.isEmpty { browser.customUserAgent = userAgent }
        var request = URLRequest(url: url)
        request.allHTTPHeaderFields = headers
        browser.load(request)
    }

    required init?(coder: NSCoder) {
        fatalError("init(coder:) is not supported")
    }

    private func button(_ title: String, action: @escaping () -> Void) -> NSButton {
        let target = ActionTarget(action)
        actionTargets.append(target)
        let result = NSButton(
            title: title, target: target, action: #selector(ActionTarget.runAction(_:)))
        result.bezelStyle = .rounded
        return result
    }

    func webView(_ webView: WKWebView, didFinish navigation: WKNavigation!) {
        titleLabel.stringValue = webView.title ?? webView.url?.host ?? ""
        window?.title = titleLabel.stringValue
    }

    func windowWillClose(_ notification: Notification) {
        browser.stopLoading()
        onWindowClosed?()
        onWindowClosed = nil
    }
}

@MainActor private final class ActionTarget: NSObject {
    private let action: () -> Void
    init(_ action: @escaping () -> Void) {
        self.action = action
    }
    @objc func runAction(_ sender: Any?) {
        action()
    }
}

@MainActor final class WebViewPlugin: WebViewApi {
    private var browser: BrowserWindow?

    static func register() {
        let plugin = WebViewPlugin()
        WebViewApiChannel.register(plugin)
        NativeChannels.channel(WebViewApiChannel.contract.name).onReset = { [weak plugin] in
            plugin?.dismiss()
        }
    }

    private var current: WKWebView? { browser?.browser }

    func goBack() async throws -> Bool { moveBack() }
    func goForward() async throws -> Bool { moveForward() }
    func stop() async throws { current?.stopLoading() }
    func reload() async throws { current?.reload() }
    func close() async throws { dismiss() }
    func getCurrentUrl() async throws -> String? { current?.url?.absoluteString }

    private func validated(_ text: String) throws -> URL {
        guard let url = URL(string: text),
            ["http", "https"].contains(url.scheme?.lowercased() ?? ""),
            url.host != nil
        else { throw ChannelFailure("invalid_url", "An absolute HTTP or HTTPS URL is required") }
        return url
    }

    func `open`(
        url: String, javaScriptEnabled: Bool, userAgent: String?, headers: [String: String]?
    ) async throws {
        try Task.checkCancellation()
        let url = try validated(url)
        guard (headers?.count ?? 0) <= 64 else {
            throw ChannelFailure("invalid_headers", "Too many headers")
        }
        dismiss()
        let view = BrowserWindow(
            url: url, javaScriptEnabled: javaScriptEnabled, userAgent: userAgent, headers: headers)
        browser = view
        view.onWindowClosed = {
            [weak self, weak view] in
            guard let self, self.browser === view else {
                return
            }
            self.browser = nil
        }
        view.showWindow(nil)
    }

    private func dismiss() {
        let current = browser
        browser = nil
        current?.browser.stopLoading()
        current?.close()
    }

    private func moveBack() -> Bool {
        guard let web = browser?.browser, web.canGoBack else {
            return false
        }
        web.goBack()
        return true
    }

    private func moveForward() -> Bool {
        guard let web = browser?.browser, web.canGoForward else {
            return false
        }
        web.goForward()
        return true
    }

    func evaluateJavaScript(script: String) async throws -> String? {
        guard let current else {
            throw ChannelFailure("unavailable", "Open a WebView before evaluating JavaScript")
        }
        try Task.checkCancellation()
        return try await withCheckedThrowingContinuation { continuation in
            current.evaluateJavaScript(script) { value, error in
                if let error {
                    continuation.resume(
                        throwing: ChannelFailure("javascript_failed", error.localizedDescription))
                    return
                }
                continuation.resume(
                    returning: (value as? NSNumber)?.stringValue
                        ?? value.map { String(describing: $0) })
            }
        }
    }
}
