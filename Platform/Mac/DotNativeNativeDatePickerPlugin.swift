import AppKit

@MainActor final class DotNativeNativeDatePickerPlugin: NSObject, DateDialogApi {
  private var window: NSWindow?
  private var pending: CheckedContinuation<String?, Never>?
  private let picker = NSDatePicker()
  private var request: UUID?
  private func reset() { finish(nil) }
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

    guard pending == nil, let parent = NativeChannels.window else {
      throw ChannelFailure("picker_unavailable", "No active window or a picker is open")
    }
    let formatter = DateFormatter()
    formatter.calendar = Calendar(identifier: .gregorian)
    formatter.locale = Locale(identifier: "en_US_POSIX")
    formatter.dateFormat = "yyyy-MM-dd"
    formatter.isLenient = false
    guard let minimum = formatter.date(from: minimumDate),
      let maximum = formatter.date(from: maximumDate),
      let initial = formatter.date(from: initialDate), minimum <= initial, initial <= maximum
    else { throw ChannelFailure("invalid_arguments", "Expected valid date picker options") }
    picker.datePickerStyle = .clockAndCalendar
    picker.datePickerElements = [.yearMonthDay]
    picker.calendar = Calendar(identifier: .gregorian)
    picker.minDate = minimum
    picker.maxDate = maximum
    picker.dateValue = initial
    picker.sizeToFit()
    let calendarSize = picker.fittingSize
    let width = max(280, calendarSize.width + 48)
    let height = calendarSize.height + 88
    let sheet = NSWindow(
      contentRect: NSRect(x: 0, y: 0, width: width, height: height), styleMask: [.titled],
      backing: .buffered, defer: false)
    sheet.title = title
    picker.frame = NSRect(
      x: (width - calendarSize.width) / 2, y: 64,
      width: calendarSize.width, height: calendarSize.height)
    sheet.contentView?.addSubview(picker)
    let saveButton = NSButton(title: confirmText, target: self, action: #selector(confirmDate))
    saveButton.bezelStyle = .rounded
    saveButton.keyEquivalent = "\r"
    saveButton.frame = NSRect(x: width - 140, y: 20, width: 116, height: 32)
    let cancelButton = NSButton(title: cancelText, target: self, action: #selector(cancelDate))
    cancelButton.bezelStyle = .rounded
    cancelButton.keyEquivalent = "\u{1b}"
    cancelButton.frame = NSRect(x: width - 264, y: 20, width: 116, height: 32)
    sheet.contentView?.addSubview(saveButton)
    sheet.contentView?.addSubview(cancelButton)
    window = sheet
    let id = UUID()
    request = id
    return await withTaskCancellationHandler {
      await withCheckedContinuation { continuation in
        pending = continuation
        parent.beginSheet(sheet)
      }
    } onCancel: {
      Task { @MainActor in if self.request == id { self.reset() } }
    }
  }
  @objc private func confirmDate() {
    let formatter = DateFormatter()
    formatter.calendar = Calendar(identifier: .gregorian)
    formatter.locale = Locale(identifier: "en_US_POSIX")
    formatter.dateFormat = "yyyy-MM-dd"
    finish(formatter.string(from: picker.dateValue))
  }
  @objc private func cancelDate() { finish(nil) }
  private func finish(_ date: String?) {
    let reply = pending
    pending = nil
    if let window {
      window.sheetParent?.endSheet(window)
      window.orderOut(nil)
    }
    window = nil
    request = nil
    reply?.resume(returning: date)
  }
}
