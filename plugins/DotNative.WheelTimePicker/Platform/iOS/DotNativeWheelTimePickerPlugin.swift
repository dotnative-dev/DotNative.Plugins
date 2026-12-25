import UIKit

/// Implements the generated `WheelTimePickerApi` (DotNative.WheelTimePicker.Contracts.g.swift, generated from
/// WheelTimePickerContract.cs). `show` suspends until the dialog finishes; cancelling the Swift
/// task (C# cancelled the token, or the session was reset) dismisses the dialog.
@MainActor enum DotNativeWheelTimePickerPlugin {
  private static var instance: Implementation?
  static func register() {
    guard instance == nil else { return }
    let implementation = Implementation()
    instance = implementation
    WheelTimePickerApiChannel.register(implementation)
    let contract = WheelTimePickerApiChannel.contract
    NativeChannels.channel(contract.name, version: contract.version).onReset = {
      implementation.active?.cancel()
    }
  }

  @MainActor private final class Implementation: WheelTimePickerApi {
    var active: NativeTimeDialog?

    func show(
      initialTime: String, minuteInterval: Int32, is24Hour: Bool, locale: String?, title: String,
      confirmText: String, cancelText: String, looping: Bool
    ) async throws -> String? {
      guard
        let options = TimeOptions(
          initialTime: initialTime, interval: Int(minuteInterval), is24Hour: is24Hour,
          locale: locale, title: title, confirm: confirmText, cancel: cancelText)
      else { throw ChannelFailure("invalid_arguments", "Expected valid time picker options") }
      guard active == nil, let presenter = NativeChannels.presenter,
        presenter.presentedViewController == nil
      else { throw ChannelFailure("picker_unavailable", "Another dialog is already presented") }
      if Task.isCancelled { return nil }
      var dialog: NativeTimeDialog?
      return await withTaskCancellationHandler {
        await withCheckedContinuation { (continuation: CheckedContinuation<String?, Never>) in
          let created = NativeTimeDialog(options: options) { [weak self] time in
            self?.active = nil
            continuation.resume(returning: time)
          }
          dialog = created
          active = created
          presenter.present(created, animated: true)
        }
      } onCancel: {
        Task { @MainActor in dialog?.cancel() }
      }
    }

    func cancel() async throws { active?.cancel() }
  }
}

@MainActor private final class NativeTimeDialog: UIViewController {
  private let picker = UIDatePicker()
  private let panel = UIView()
  private let completion: (String?) -> Void
  private let titleText: String
  private let saveText: String
  private let cancelText: String
  private let initial: Date
  private let interval: Int
  private let is24Hour: Bool
  private let locale: Locale?
  private var finished = false
  private let background: UIColor
  private let foreground: UIColor
  private let font: UIFont

  init(options: TimeOptions, completion: @escaping (String?) -> Void) {
    titleText = options.title
    saveText = options.confirm
    cancelText = options.cancel
    initial = options.initial
    interval = options.interval
    is24Hour = options.is24Hour
    locale = options.locale
    background = options.background
    foreground = options.foreground
    font = options.font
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
    title.numberOfLines = 2
    title.textColor = foreground
    panel.addSubview(title)
    picker.datePickerMode = .time
    picker.preferredDatePickerStyle = .wheels
    picker.minuteInterval = interval
    picker.locale = locale ?? Locale(identifier: is24Hour ? "en_GB" : "en_US")
    picker.date = initial
    panel.addSubview(picker)
    let save = UIButton(type: .system)
    save.tag = 2
    save.setTitle(saveText, for: .normal)
    save.titleLabel?.font = font
    save.setTitleColor(foreground, for: .normal)
    save.addTarget(self, action: #selector(confirm), for: .touchUpInside)
    panel.addSubview(save)
    let cancel = UIButton(type: .system)
    cancel.tag = 3
    cancel.setTitle(cancelText, for: .normal)
    cancel.titleLabel?.font = font
    cancel.setTitleColor(foreground, for: .normal)
    cancel.addTarget(self, action: #selector(self.cancel), for: .touchUpInside)
    panel.addSubview(cancel)
  }

  override func viewDidLayoutSubviews() {
    super.viewDidLayoutSubviews()
    let width = min(328, view.bounds.width - 80)
    panel.frame = CGRect(
      x: (view.bounds.width - width) / 2, y: (view.bounds.height - 276) / 2, width: width,
      height: 312)
    panel.viewWithTag(1)?.frame = CGRect(x: 24, y: 20, width: width - 48, height: 64)
    picker.frame = CGRect(x: 14, y: 92, width: width - 28, height: 160)
    panel.viewWithTag(2)?.frame = CGRect(x: width - 184, y: 260, width: 88, height: 44)
    panel.viewWithTag(3)?.frame = CGRect(x: width - 96, y: 260, width: 88, height: 44)
  }

  @objc private func confirm() {
    let formatter = DateFormatter()
    formatter.calendar = Calendar(identifier: .gregorian)
    formatter.locale = Locale(identifier: "en_US_POSIX")
    formatter.dateFormat = "HH:mm"
    finish(formatter.string(from: picker.date))
  }
  @objc func cancel() { finish(nil) }
  private func finish(_ time: String?) {
    guard !finished else { return }
    finished = true
    dismiss(animated: true) { self.completion(time) }
  }
}

@MainActor private struct TimeOptions {
  let initial: Date
  let interval: Int
  let is24Hour: Bool
  let locale: Locale?
  let title: String
  let confirm: String
  let cancel: String
  // The wire contract carries no colors or font: the dialog always used these defaults.
  let background = UIColor(red: 246 / 255, green: 246 / 255, blue: 246 / 255, alpha: 1)
  let foreground = UIColor.black
  let font = UIFont.systemFont(ofSize: 16)

  init?(
    initialTime: String, interval: Int, is24Hour: Bool, locale: String?, title: String,
    confirm: String, cancel: String
  ) {
    let formatter = DateFormatter()
    formatter.calendar = Calendar(identifier: .gregorian)
    formatter.locale = Locale(identifier: "en_US_POSIX")
    formatter.dateFormat = "HH:mm"
    formatter.isLenient = false
    guard let date = formatter.date(from: initialTime), (1...30).contains(interval),
      60 % interval == 0,
      Calendar(identifier: .gregorian).component(.minute, from: date) % interval == 0
    else { return nil }
    self.interval = interval
    initial = date
    self.is24Hour = is24Hour
    self.locale = locale.map { Locale(identifier: $0) }
    self.title = title
    self.confirm = confirm
    self.cancel = cancel
  }
}
