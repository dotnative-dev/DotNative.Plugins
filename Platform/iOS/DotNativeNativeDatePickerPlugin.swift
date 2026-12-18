import UIKit

@MainActor final class DotNativeNativeDatePickerPlugin: DateDialogApi {
  private var active: NativeDateDialog?
  private var request: UUID?
  private func reset() { active?.cancel() }
  static func register() {
    let plugin = DotNativeNativeDatePickerPlugin()
    DateDialogApiChannel.register(plugin)
    NativeChannels.channel(DateDialogApiChannel.contract.name).onReset = { [weak plugin] in
      plugin?.reset()
    }
  }

  func cancel() async throws { reset() }

  func show(
    minimumDate: String, maximumDate: String, initialDate: String, title: String,
    confirmText: String, cancelText: String
  ) async throws -> String? {
    try Task.checkCancellation()

    guard
      let options = DateOptions(
        minimumDate, maximumDate, initialDate, title, confirmText, cancelText)
    else {
      throw ChannelFailure("invalid_arguments", "Invalid picker options")
    }
    guard active == nil, let presenter = NativeChannels.presenter,
      presenter.presentedViewController == nil
    else {
      throw ChannelFailure("picker_unavailable", "Another dialog is already presented")
    }
    let id = UUID()
    return await withTaskCancellationHandler {
      await withCheckedContinuation { continuation in
        let dialog = NativeDateDialog(options: options) { [weak self] date in
          self?.active = nil
          self?.request = nil
          continuation.resume(returning: date)
        }
        request = id
        active = dialog
        presenter.present(dialog, animated: true)
      }
    } onCancel: {
      Task { @MainActor in if self.request == id { self.reset() } }
    }
  }
}

@MainActor private final class NativeDateDialog: UIViewController {
  private let picker = UIDatePicker()
  private let panel = UIScrollView()
  private let completion: (String?) -> Void
  private let titleText: String
  private let saveText: String
  private let cancelText: String
  private var year: Int
  private var month: Int
  private var day: Int
  private var finished = false
  private let minimum: DateComponents
  private let maximum: DateComponents
  private let background: UIColor
  private let foreground: UIColor
  private static let calendar = Calendar(identifier: .gregorian)

  init(options: DateOptions, completion: @escaping (String?) -> Void) {
    titleText = options.title
    saveText = options.confirm
    cancelText = options.cancel
    minimum = Self.calendar.dateComponents([.year, .month, .day], from: options.minimum)
    maximum = Self.calendar.dateComponents([.year, .month, .day], from: options.maximum)
    let initial = Self.calendar.dateComponents([.year, .month, .day], from: options.initial)
    year = initial.year!
    month = initial.month!
    day = initial.day!
    background = options.background
    foreground = options.foreground
    self.completion = completion
    super.init(nibName: nil, bundle: nil)
    modalPresentationStyle = .overFullScreen
    modalTransitionStyle = .crossDissolve
  }
  required init?(coder: NSCoder) { fatalError("init(coder:) has not been implemented") }

  override func viewDidLoad() {
    super.viewDidLoad()
    view.backgroundColor = UIColor.black.withAlphaComponent(0.4)
    let backdrop = UIButton()
    backdrop.addTarget(self, action: #selector(cancel), for: .touchUpInside)
    backdrop.frame = view.bounds
    backdrop.autoresizingMask = [.flexibleWidth, .flexibleHeight]
    view.addSubview(backdrop)
    panel.backgroundColor = background
    panel.layer.cornerRadius = 28
    panel.clipsToBounds = true
    view.addSubview(panel)
    let title = UILabel()
    title.tag = 1
    title.text = titleText
    title.font = .boldSystemFont(ofSize: 24)
    title.textColor = foreground
    panel.addSubview(title)
    picker.datePickerMode = .date
    picker.preferredDatePickerStyle = .inline
    picker.calendar = Self.calendar
    picker.minimumDate = Self.calendar.date(from: minimum)
    picker.maximumDate = Self.calendar.date(from: maximum)
    picker.date = Self.calendar.date(from: DateComponents(year: year, month: month, day: day))!
    panel.addSubview(picker)
    let save = UIButton(type: .system)
    save.tag = 2
    save.setTitle(saveText, for: .normal)
    save.setTitleColor(foreground, for: .normal)
    save.addTarget(self, action: #selector(confirm), for: .touchUpInside)
    panel.addSubview(save)
    let cancel = UIButton(type: .system)
    cancel.tag = 3
    cancel.setTitle(cancelText, for: .normal)
    cancel.setTitleColor(foreground, for: .normal)
    cancel.addTarget(self, action: #selector(self.cancel), for: .touchUpInside)
    panel.addSubview(cancel)

  }
  override func viewDidLayoutSubviews() {
    super.viewDidLayoutSubviews()
    let safe = view.safeAreaInsets
    let width = min(360, view.bounds.width - safe.left - safe.right - 32)
    let calendarWidth = width - 28
    let calendarHeight = max(
      320,
      picker.sizeThatFits(
        CGSize(width: calendarWidth, height: CGFloat.greatestFiniteMagnitude)
      ).height)
    let actionsY = 64 + calendarHeight + 8
    let contentHeight = actionsY + 56
    let availableHeight = view.bounds.height - safe.top - safe.bottom - 32
    let height = min(contentHeight, availableHeight)
    panel.frame = CGRect(
      x: (view.bounds.width - width) / 2,
      y: safe.top + (view.bounds.height - safe.top - safe.bottom - height) / 2,
      width: width, height: height)
    panel.contentSize = CGSize(width: width, height: contentHeight)
    panel.viewWithTag(1)?.frame = CGRect(x: 24, y: 20, width: width - 48, height: 36)
    picker.frame = CGRect(x: 14, y: 64, width: calendarWidth, height: calendarHeight)
    panel.viewWithTag(2)?.frame = CGRect(x: width - 184, y: actionsY, width: 88, height: 44)
    panel.viewWithTag(3)?.frame = CGRect(x: width - 96, y: actionsY, width: 88, height: 44)
  }
  @objc private func confirm() {
    let formatter = DateFormatter()
    formatter.calendar = Self.calendar
    formatter.locale = Locale(identifier: "en_US_POSIX")
    formatter.dateFormat = "yyyy-MM-dd"
    finish(formatter.string(from: picker.date))
  }
  @objc func cancel() { finish(nil) }
  private func finish(_ date: String?) {
    guard !finished else { return }
    finished = true
    dismiss(animated: true) { self.completion(date) }
  }
}

@MainActor private struct DateOptions {
  let minimum: Date
  let maximum: Date
  let initial: Date
  let title: String
  let confirm: String
  let cancel: String
  let background: UIColor
  let foreground: UIColor
  init?(
    _ minText: String, _ maxText: String, _ initialText: String, _ title: String, _ confirm: String,
    _ cancel: String
  ) {
    let formatter = DateFormatter()
    formatter.calendar = Calendar(identifier: .gregorian)
    formatter.locale = Locale(identifier: "en_US_POSIX")
    formatter.dateFormat = "yyyy-MM-dd"
    formatter.isLenient = false
    guard let min = formatter.date(from: minText), let max = formatter.date(from: maxText),
      let date = formatter.date(from: initialText), min <= date, date <= max
    else { return nil }
    minimum = min
    maximum = max
    initial = date
    self.title = title
    self.confirm = confirm
    self.cancel = cancel
    background = UIColor(white: 246.0 / 255.0, alpha: 1)
    foreground = .black
  }
}
