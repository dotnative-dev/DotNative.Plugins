import AppKit

@MainActor final class DesktopShellPlugin: NSObject {
  private static let shared = DesktopShellPlugin()
  private var commands: [Int64] = []
  private var waiting: PluginReply?
  private var panel: NSOpenPanel?
  private var installed: [NSMenuItem] = []
  private var roles: [Int: String] = [:]

  static func register() {
    let channel = NativeChannels.channel("dotnative.desktop-shell")
    channel.onReset = { shared.reset() }
    channel.handle("install") { value, reply in
      guard case .list(let items) = value, let menu = NSApp.mainMenu else {
        reply.failure("unavailable", "No application menu.")
        return
      }
      shared.install(items, in: menu)
      reply.success()
    }
    channel.handle("next") { _, reply in
      if shared.waiting != nil {
        reply.failure("busy", "Only one menu listener is supported.")
      } else if !shared.commands.isEmpty {
        reply.success(.integer(shared.commands.removeFirst()))
      } else {
        shared.waiting = reply
        reply.onCancel = { shared.waiting = nil }
      }
    }
    channel.handle("choose") { value, reply in
      guard let window = NativeChannels.window, shared.panel == nil else {
        reply.failure("unavailable", "No available desktop window.")
        return
      }
      let panel = NSOpenPanel()
      panel.canChooseDirectories = true
      if case .bool(true) = value.fields["folders"] { panel.canChooseFiles = false }
      panel.prompt = value.fields["prompt"]?.string
      shared.panel = panel
      reply.onCancel = { [weak panel] in panel?.cancel(nil) }
      panel.beginSheetModal(for: window) { result in
        if shared.panel === panel { shared.panel = nil }
        if result == .OK, let url = panel.url { reply.success(.string(url.path)) }
        else { reply.success() }
      }
    }
  }

  private func reset() {
    panel?.cancel(nil)
    panel = nil
    waiting?.success()
    waiting = nil
    commands.removeAll()
    roles.removeAll()
    for item in installed { item.menu?.removeItem(item) }
    installed.removeAll()
  }

  @objc private func selected(_ sender: NSMenuItem) {
    let role = roles[sender.tag]
    if let editor = NSApp.keyWindow?.firstResponder as? NSText {
      if role == "undo" || role == "redo" {
        _ = editor.tryToPerform(NSSelectorFromString(role == "undo" ? "undo:" : "redo:"), with: sender)
        return
      }
      if role == "layout" { return }
    }
    let id = Int64(sender.tag)
    if let reply = waiting {
      waiting = nil
      reply.success(.integer(id))
    } else if commands.count < 64 { commands.append(id) }
  }

  private func install(_ items: [PluginValue], in bar: NSMenu) {
    reset()
    var groups: [String: NSMenu] = [:]
    for data in items {
      let entry = data.fields
      guard let group = entry["group"]?.string, let title = entry["label"]?.string,
        let id = entry["id"]?.integer else { continue }
      let menu: NSMenu
      if group.isEmpty, let application = bar.items.first?.submenu {
        menu = application
      } else if let existing = groups[group] { menu = existing }
      else {
        let top = bar.addItem(withTitle: group, action: nil, keyEquivalent: "")
        installed.append(top)
        menu = NSMenu(title: group)
        top.submenu = menu
        groups[group] = menu
      }
      let item = NSMenuItem(title: title, action: #selector(selected(_:)), keyEquivalent: entry["key"]?.string ?? "")
      item.target = self
      item.tag = Int(id)
      roles[item.tag] = entry["role"]?.string
      if case .bool(true) = entry["option"] { item.keyEquivalentModifierMask = [.command, .option] }
      if group.isEmpty { menu.insertItem(item, at: 0); installed.append(item) }
      else { menu.addItem(item) }
    }
    if let edit = groups["Edit"] {
      edit.addItem(.separator())
      for (label, key, selector) in [("Cut","x","cut:"),("Copy","c","copy:"),("Paste","v","paste:"),("Select All","a","selectAll:")] {
        edit.addItem(withTitle: label, action: NSSelectorFromString(selector), keyEquivalent: key)
      }
    }
  }
}
