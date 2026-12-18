import Foundation
import UIKit
import WebKit

@MainActor private final class WebViewController: UIViewController, WKNavigationDelegate {
    let browser: WKWebView
    var onClose: (() -> Void)?
    private let titleLabel = UILabel()

    init(url: URL, javaScriptEnabled: Bool, userAgent: String?, headers: [String: String]?) {
        let configuration = WKWebViewConfiguration()
        configuration.defaultWebpagePreferences.allowsContentJavaScript = javaScriptEnabled
        browser = WKWebView(frame: .zero, configuration: configuration)
        super.init(nibName: nil, bundle: nil)
        browser.navigationDelegate = self
        titleLabel.font = .systemFont(ofSize: 12)
        titleLabel.lineBreakMode = .byTruncatingMiddle
        titleLabel.textAlignment = .center
        if let userAgent, !userAgent.isEmpty { browser.customUserAgent = userAgent }
        var request = URLRequest(url: url)
        request.allHTTPHeaderFields = headers
        browser.load(request)
    }

    required init?(coder: NSCoder) {
        fatalError("init(coder:) is not supported")
    }

    override func viewDidLoad() {
        super.viewDidLoad()
        view.backgroundColor = .systemBackground
        let toolbar = UIStackView()
        toolbar.axis = .horizontal
        toolbar.spacing = 10
        toolbar.alignment = .center
        let back = button("‹") {
            [weak self] in
            if self?.browser.canGoBack == true {
                self?.browser.goBack()
            }
        }
        let forward = button("›") {
            [weak self] in
            if self?.browser.canGoForward == true {
                self?.browser.goForward()
            }
        }
        let reload = button("↻") {
            [weak self] in self?.browser.reload()
        }
        let close = button("Done") {
            [weak self] in self?.onClose?()
        }
        titleLabel.text = browser.url?.host
        toolbar.addArrangedSubview(back)
        toolbar.addArrangedSubview(forward)
        toolbar.addArrangedSubview(reload)
        toolbar.addArrangedSubview(titleLabel)
        toolbar.addArrangedSubview(close)
        titleLabel.setContentHuggingPriority(.defaultLow, for: .horizontal)
        toolbar.translatesAutoresizingMaskIntoConstraints = false
        browser.translatesAutoresizingMaskIntoConstraints = false
        view.addSubview(toolbar)
        view.addSubview(browser)
        NSLayoutConstraint.activate([
            toolbar.topAnchor.constraint(equalTo: view.safeAreaLayoutGuide.topAnchor, constant: 6),
            toolbar.leadingAnchor.constraint(equalTo: view.leadingAnchor, constant: 12),
            toolbar.trailingAnchor.constraint(equalTo: view.trailingAnchor, constant: -12),
            toolbar.heightAnchor.constraint(equalToConstant: 40),
            browser.topAnchor.constraint(equalTo: toolbar.bottomAnchor, constant: 4),
            browser.leadingAnchor.constraint(equalTo: view.leadingAnchor),
            browser.trailingAnchor.constraint(equalTo: view.trailingAnchor),
            browser.bottomAnchor.constraint(equalTo: view.bottomAnchor),
        ])
    }

    private func button(_ title: String, action: @escaping () -> Void) -> UIButton {
        let result = UIButton(type: .system)
        result.setTitle(title, for: .normal)
        result.addAction(
            UIAction {
                _ in action()
            }, for: .touchUpInside)
        return result
    }

    func webView(_ webView: WKWebView, didFinish navigation: WKNavigation!) {
        titleLabel.text = webView.title ?? webView.url?.host
    }
}

@MainActor final class InAppWebViewPlugin: InAppWebViewApi {
    private var controller: WebViewController?
    private var presentation: UIViewController?

    static func register() {
        let plugin = InAppWebViewPlugin()
        InAppWebViewApiChannel.register(plugin)
        NativeChannels.channel(InAppWebViewApiChannel.contract.name).onReset = { [weak plugin] in
            plugin?.dismiss()
        }
    }

    private var current: WKWebView? { controller?.browser }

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
        guard let presenter = NativeChannels.presenter else {
            throw ChannelFailure("unavailable", "No active presenter")
        }
        let browser = WebViewController(
            url: url, javaScriptEnabled: javaScriptEnabled, userAgent: userAgent, headers: headers)
        let sheet = UINavigationController(rootViewController: browser)
        sheet.modalPresentationStyle = .fullScreen
        browser.onClose = {
            [weak self] in self?.dismiss()
        }
        controller = browser
        presentation = sheet
        presenter.present(sheet, animated: true)
    }

    private func dismiss() {
        let current = presentation
        presentation = nil
        controller?.browser.stopLoading()
        controller = nil
        current?.dismiss(animated: true)
    }

    private func moveBack() -> Bool {
        guard let browser = controller?.browser, browser.canGoBack else {
            return false
        }
        browser.goBack()
        return true
    }

    private func moveForward() -> Bool {
        guard let browser = controller?.browser, browser.canGoForward else {
            return false
        }
        browser.goForward()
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
