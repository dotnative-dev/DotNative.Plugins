import PDFKit
import UIKit

/// Implements the generated `PdfViewApi` (DotNative.PdfView.Contracts.g.swift, generated from PdfViewContract.cs).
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
        // close button, the swipe-down dismissal, backgrounding or task cancellation.
        var controller: PdfController?
        try await withTaskCancellationHandler {
            try await withCheckedThrowingContinuation {
                (continuation: CheckedContinuation<Void, Error>) in
                let created = PdfController(
                    document: document, page: index, title: title, closeLabel: closeLabel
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
                presenter.present(created, animated: true)
            }
        } onCancel: {
            Task { @MainActor in controller?.finish() }
        }
    }
}

@MainActor
private final class PdfController: UIViewController, UIAdaptivePresentationControllerDelegate {
    private let pdf = PDFView()
    private let pageLabel = UILabel()
    private var document: PDFDocument?
    private let initial: Int
    private let caption: String
    private let closeLabel: String
    private var onClose: (() -> Void)?
    private var pageObserver: NSObjectProtocol?
    private var backgroundObserver: NSObjectProtocol?
    init(
        document: PDFDocument, page: Int, title: String, closeLabel: String,
        onClose: @escaping () -> Void
    ) {
        self.closeLabel = closeLabel
        self.document = document
        initial = page
        caption = title
        self.onClose = onClose
        super.init(nibName: nil, bundle: nil)
        modalPresentationStyle = .fullScreen
    }
    required init?(coder: NSCoder) { fatalError("init(coder:) is unavailable") }
    override func viewDidLoad() {
        super.viewDidLoad()
        view.backgroundColor = .systemBackground
        let close = UIButton(type: .system)
        close.setTitle(closeLabel, for: .normal)
        close.addTarget(self, action: #selector(finish), for: .touchUpInside)
        let title = UILabel()
        title.text = caption
        title.numberOfLines = 2
        let toolbar = UIStackView(arrangedSubviews: [close, title, pageLabel])
        toolbar.spacing = 12
        toolbar.translatesAutoresizingMaskIntoConstraints = false
        view.addSubview(toolbar)
        pdf.translatesAutoresizingMaskIntoConstraints = false
        view.addSubview(pdf)
        NSLayoutConstraint.activate([
            toolbar.topAnchor.constraint(equalTo: view.safeAreaLayoutGuide.topAnchor),
            toolbar.leadingAnchor.constraint(equalTo: view.leadingAnchor, constant: 16),
            toolbar.trailingAnchor.constraint(equalTo: view.trailingAnchor, constant: -16),
            toolbar.heightAnchor.constraint(greaterThanOrEqualToConstant: 44),
            pdf.topAnchor.constraint(equalTo: toolbar.bottomAnchor),
            pdf.leadingAnchor.constraint(equalTo: view.leadingAnchor),
            pdf.trailingAnchor.constraint(equalTo: view.trailingAnchor),
            pdf.bottomAnchor.constraint(equalTo: view.safeAreaLayoutGuide.bottomAnchor),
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
        // PDF annotations cannot launch arbitrary URL schemes; this viewer disables annotation interaction.
        pdf.isUserInteractionEnabled = true
        pageObserver = NotificationCenter.default.addObserver(
            forName: .PDFViewPageChanged, object: pdf, queue: .main
        ) { [weak self] _ in
            Task { @MainActor in self?.updatePage() }
        }
        backgroundObserver = NotificationCenter.default.addObserver(
            forName: UIApplication.didEnterBackgroundNotification, object: nil, queue: .main
        ) { [weak self] _ in
            Task { @MainActor in self?.finish() }
        }
        updatePage()
        presentationController?.delegate = self
    }
    private func updatePage() {
        if let doc = document, let page = pdf.currentPage {
            pageLabel.text = "\(doc.index(for: page) + 1) / \(doc.pageCount)"
        }
    }
    @objc func finish() {
        guard let completion = onClose else { return }
        onClose = nil
        if let pageObserver { NotificationCenter.default.removeObserver(pageObserver) }
        if let backgroundObserver { NotificationCenter.default.removeObserver(backgroundObserver) }
        pdf.document = nil
        document = nil
        dismiss(animated: true, completion: completion)
    }
    func presentationControllerDidDismiss(_ presentationController: UIPresentationController) {
        finish()
    }
}
