import UIKit

/// Implements the generated `WheelDatePickerApi` (see DotNative.WheelDatePicker.Contracts.g.swift, generated from
/// WheelDatePickerContract.cs). The dialog runs on the main actor; cancelling the call (or a
/// session reset) dismisses it.
@MainActor final class DotNativeWheelDatePickerPlugin: WheelDatePickerApi {
  private static var active: NativeDateDialog?
  private static var instance: DotNativeWheelDatePickerPlugin?

  static func register() {
    guard instance == nil else { return }
    let plugin = DotNativeWheelDatePickerPlugin()
    instance = plugin
    WheelDatePickerApiChannel.register(plugin)
    let contract = WheelDatePickerApiChannel.contract
    NativeChannels.channel(contract.name, version: contract.version).onReset = { active?.cancel() }
  }

  /// Resumes the pending `show` at most once, by whichever of confirmation, dismissal,
  /// `cancel` or task cancellation comes first.
  @MainActor private final class Pending {
    var continuation: CheckedContinuation<String?, Never>?
    func finish(_ value: String?) {
      guard let continuation = continuation else { return }
      self.continuation = nil
      continuation.resume(returning: value)
    }
  }

  func show(
    minimumDate: String, maximumDate: String, initialDate: String, title: String,
    confirmText: String, cancelText: String, locale: String?, looping: Bool
  ) async throws -> String? {
    guard
      let options = DateOptions(
        minimum: minimumDate, maximum: maximumDate, initial: initialDate, title: title,
        confirm: confirmText, cancel: cancelText, locale: locale, looping: looping)
    else { throw ChannelFailure("invalid_arguments", "Expected valid date picker options") }
    guard Self.active == nil, let presenter = NativeChannels.presenter,
      presenter.presentedViewController == nil
    else { throw ChannelFailure("picker_unavailable", "Another dialog is already presented") }
    let pending = Pending()
    let dialog = NativeDateDialog(options: options) { date in
      Self.active = nil
      pending.finish(date)
    }
    return await withTaskCancellationHandler {
      await withCheckedContinuation { continuation in
        pending.continuation = continuation
        // The call was cancelled (or the session reset) before this task started.
        if Task.isCancelled {
          pending.finish(nil)
          return
        }
        dialog.started = true
        Self.active = dialog
        presenter.present(dialog, animated: true)
      }
    } onCancel: {
      Task { @MainActor in dialog.cancel() }
    }
  }

  func cancel() async throws { Self.active?.cancel() }
}

@MainActor private final class NativeDateDialog: UIViewController {
  private let picker = UIDatePicker()
  private let panel = UIView()
  private let completion: (String?) -> Void
  private let titleText: String
  private let saveText: String
  private let cancelText: String
  private var year: Int
  private var month: Int
  private var day: Int
  private var finished = false
  /// Set once the dialog is being presented; a cancel before that has nothing to dismiss.
  var started = false
  private let minimum: DateComponents
  private let maximum: DateComponents
  private let looping: Bool
  private let background: UIColor
  private let foreground: UIColor
  private let locale: Locale?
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
    looping = options.looping
    background = options.background
    foreground = options.foreground
    locale = options.locale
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
    picker.preferredDatePickerStyle = .wheels
    picker.calendar = Self.calendar
    picker.locale = locale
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
    let width = min(328, view.bounds.width - 80)
    panel.frame = CGRect(
      x: (view.bounds.width - width) / 2, y: (view.bounds.height - 276) / 2, width: width,
      height: 276)
    panel.viewWithTag(1)?.frame = CGRect(x: 24, y: 20, width: width - 48, height: 36)
    picker.frame = CGRect(x: 14, y: 64, width: width - 28, height: 160)
    panel.viewWithTag(2)?.frame = CGRect(x: width - 184, y: 224, width: 88, height: 44)
    panel.viewWithTag(3)?.frame = CGRect(x: width - 96, y: 224, width: 88, height: 44)
  }
  @objc private func confirm() {
    let formatter = DateFormatter()
    formatter.calendar = Self.calendar
    formatter.locale = Locale(identifier: "en_US_POSIX")
    formatter.dateFormat = "yyyy-MM-dd"
    finish(formatter.string(from: picker.date))
  }
  @objc func cancel() { if started { finish(nil) } }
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
  let looping: Bool
  let background = UIColor(red: 246 / 255, green: 246 / 255, blue: 246 / 255, alpha: 1)
  let foreground = UIColor.black
  let locale: Locale?
  init?(
    minimum minText: String, maximum maxText: String, initial initialText: String, title: String,
    confirm: String, cancel: String, locale: String?, looping: Bool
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
    self.looping = looping
    self.locale = locale.map { Locale(identifier: $0) }
  }
}
