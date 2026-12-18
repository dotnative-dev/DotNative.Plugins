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

@MainActor final class InAppWebViewPlugin: InAppWebViewApi {
    private var browser: BrowserWindow?

    static func register() {
        let plugin = InAppWebViewPlugin()
        InAppWebViewApiChannel.register(plugin)
        NativeChannels.channel(InAppWebViewApiChannel.contract.name).onReset = { [weak plugin] in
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

    func loadHtml(html: String, baseUrl: String) async throws {
        guard let current else { throw ChannelFailure("unavailable", "Open a WebView first") }
        current.loadHTMLString(html, baseURL: try validated(baseUrl))
    }

    private var cookies: WKHTTPCookieStore { WKWebsiteDataStore.default().httpCookieStore }

    func setCookie(url: String, name: String, value: String) async throws {
        let target = try validated(url)
        guard let host = target.host,
            name.range(of: #"^[A-Za-z0-9_-]{1,128}$"#, options: .regularExpression) != nil,
            !value.contains("\r"), !value.contains("\n")
        else { throw ChannelFailure("invalid_cookie", "Invalid cookie fields") }
        var properties: [HTTPCookiePropertyKey: Any] = [
            .domain: host, .path: "/", .name: name, .value: value,
        ]
        if target.scheme?.lowercased() == "https" { properties[.secure] = "TRUE" }
        guard let cookie = HTTPCookie(properties: properties) else {
            throw ChannelFailure("invalid_cookie", "Cookie rejected")
        }
        try Task.checkCancellation()
        await cookies.setCookie(cookie)
    }

    func getCookies(url: String) async throws -> String? {
        let target = try validated(url)
        guard let host = target.host?.lowercased() else {
            throw ChannelFailure("invalid_url", "Missing host")
        }
        let path = target.path.isEmpty ? "/" : target.path
        let all = await cookies.allCookies()
        return all.filter { cookie in
            let domain = cookie.domain.lowercased()
            let matches =
                domain.hasPrefix(".")
                ? (host == String(domain.dropFirst()) || host.hasSuffix(domain)) : host == domain
            let prefix = cookie.path.hasSuffix("/") ? cookie.path : cookie.path + "/"
            return matches && (path == cookie.path || path.hasPrefix(prefix))
                && (!cookie.isSecure || target.scheme?.lowercased() == "https")
        }.map { "\($0.name)=\($0.value)" }.joined(separator: "; ")
    }

    func clearCookies() async throws {
        try Task.checkCancellation()
        let store = WKWebsiteDataStore.default()
        let types: Set<String> = [WKWebsiteDataTypeCookies]
        let records = await store.dataRecords(ofTypes: types)
        try Task.checkCancellation()
        await store.removeData(ofTypes: types, for: records)
    }
}
