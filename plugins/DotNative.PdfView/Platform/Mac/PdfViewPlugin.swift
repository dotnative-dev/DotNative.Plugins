import AppKit
import PDFKit

/// Implements the generated `PdfViewApi` (DotNative.PdfView.Contracts.g.swift, generated from PdfViewContract.cs)
/// on macOS: a PDFKit `PDFView` in a sheet on the key window.
@MainActor final class PdfViewPlugin: PdfViewApi {
    private static var instance: PdfViewPlugin?
    private var viewer: PdfController?
    static func register() {
        guard instance == nil else { return }
        let plugin = PdfViewPlugin()
        instance = plugin
        PdfViewApiChannel.register(plugin)
    }
    private init() {}

    func cacheDirectory() async throws -> String {
        URL(fileURLWithPath: NSTemporaryDirectory()).appendingPathComponent("dotnative-pdf-v1").path
    }

    func present(
        path: String, title: String, initialPage: Int32, closeLabel: String,
        previousLabel: String, nextLabel: String
    ) async throws {
        guard viewer == nil else {
            throw ChannelFailure("busy", "A PDF viewer is already open")
        }
        guard let presenter = NativeChannels.presenter else {
            throw ChannelFailure("invalid_argument", "PDF source and presenter required")
        }
        let url = URL(fileURLWithPath: path).standardizedFileURL
        guard
            url.path.hasPrefix(
                URL(fileURLWithPath: NSTemporaryDirectory()).standardizedFileURL.path + "/")
        else {
            throw ChannelFailure("invalid_argument", "PDF file must be in the private cache")
        }
        let index = Int(initialPage)
        guard let document = PDFDocument(url: url), !document.isLocked, index >= 0,
            index < document.pageCount
        else {
            throw InvalidPdfError("Invalid, password-protected PDF or page outside document")
        }
        // The call completes when the viewer closes. Closing resumes it exactly once: by the
        // close button, Escape, or task cancellation.
        var controller: PdfController?
        try await withTaskCancellationHandler {
            try await withCheckedThrowingContinuation {
                (continuation: CheckedContinuation<Void, Error>) in
                let created = PdfController(
                    document: document, page: index, title: title, closeLabel: closeLabel,
                    previousLabel: previousLabel, nextLabel: nextLabel
                ) { [weak self] in
                    self?.viewer = nil
                    continuation.resume()
                }
                controller = created
                viewer = created
                // Cancelled (or the session was reset) before this task started.
                if Task.isCancelled {
                    viewer = nil
                    continuation.resume(throwing: CancellationError())
                    return
                }
                presenter.presentAsSheet(created)
            }
        } onCancel: {
            Task { @MainActor in controller?.finish() }
        }
    }
}

@MainActor
private final class PdfController: NSViewController {
    private let pdf = PDFView()
    private let pageLabel = NSTextField(labelWithString: "")
    private var document: PDFDocument?
    private let initial: Int
    private let caption: String
    private let closeLabel: String
    private let previousLabel: String
    private let nextLabel: String
    private var onClose: (() -> Void)?
    private var pageObserver: NSObjectProtocol?
    init(
        document: PDFDocument, page: Int, title: String, closeLabel: String,
        previousLabel: String, nextLabel: String, onClose: @escaping () -> Void
    ) {
        self.document = document
        initial = page
        caption = title
        self.closeLabel = closeLabel
        self.previousLabel = previousLabel
        self.nextLabel = nextLabel
        self.onClose = onClose
        super.init(nibName: nil, bundle: nil)
        let size = NativeChannels.window?.contentLayoutRect.size ?? NSSize(width: 900, height: 700)
        preferredContentSize = NSSize(
            width: max(560, size.width * 0.85), height: max(420, size.height * 0.9))
    }
    required init?(coder: NSCoder) { fatalError("init(coder:) is unavailable") }
    override func loadView() { view = NSView() }
    override func viewDidLoad() {
        super.viewDidLoad()
        let close = NSButton(title: closeLabel, target: self, action: #selector(finish))
        close.keyEquivalent = "\u{1b}"
        let previous = NSButton(
            title: "‹", target: pdf, action: #selector(PDFView.goToPreviousPage(_:)))
        previous.toolTip = previousLabel
        previous.setAccessibilityLabel(previousLabel)
        let next = NSButton(title: "›", target: pdf, action: #selector(PDFView.goToNextPage(_:)))
        next.toolTip = nextLabel
        next.setAccessibilityLabel(nextLabel)
        let title = NSTextField(wrappingLabelWithString: caption)
        title.maximumNumberOfLines = 2
        title.setContentHuggingPriority(.defaultLow, for: .horizontal)
        let toolbar = NSStackView(views: [close, title, previous, pageLabel, next])
        toolbar.spacing = 12
        toolbar.translatesAutoresizingMaskIntoConstraints = false
        view.addSubview(toolbar)
        pdf.translatesAutoresizingMaskIntoConstraints = false
        view.addSubview(pdf)
        NSLayoutConstraint.activate([
            toolbar.topAnchor.constraint(equalTo: view.topAnchor, constant: 12),
            toolbar.leadingAnchor.constraint(equalTo: view.leadingAnchor, constant: 16),
            toolbar.trailingAnchor.constraint(equalTo: view.trailingAnchor, constant: -16),
            pdf.topAnchor.constraint(equalTo: toolbar.bottomAnchor, constant: 12),
            pdf.leadingAnchor.constraint(equalTo: view.leadingAnchor),
            pdf.trailingAnchor.constraint(equalTo: view.trailingAnchor),
            pdf.bottomAnchor.constraint(equalTo: view.bottomAnchor),
        ])
        if let document {
            for index in 0..<document.pageCount {
                if let page = document.page(at: index) {
                    page.annotations.filter { $0.type == PDFAnnotationSubtype.link.rawValue }
                        .forEach { page.removeAnnotation($0) }
                }
            }
        }
        pdf.document = document
        pdf.autoScales = true
        pdf.displayMode = .singlePageContinuous
        pdf.displayDirection = .vertical
        if let page = document?.page(at: initial) { pdf.go(to: page) }
        pageObserver = NotificationCenter.default.addObserver(
            forName: .PDFViewPageChanged, object: pdf, queue: .main
        ) { [weak self] _ in
            Task { @MainActor in self?.updatePage() }
        }
        updatePage()
    }
    // The sheet was dismissed by other means (its parent window closed): complete the call.
    override func viewDidDisappear() {
        super.viewDidDisappear()
        finish()
    }
    private func updatePage() {
        if let doc = document, let page = pdf.currentPage {
            pageLabel.stringValue = "\(doc.index(for: page) + 1) / \(doc.pageCount)"
        }
    }
    @objc func finish() {
        guard let completion = onClose else { return }
        onClose = nil
        if let pageObserver { NotificationCenter.default.removeObserver(pageObserver) }
        pdf.document = nil
        document = nil
        presentingViewController?.dismiss(self)
        completion()
    }
}
