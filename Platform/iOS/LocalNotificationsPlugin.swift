import Foundation
@preconcurrency import UserNotifications

@MainActor final class LocalNotificationsPlugin: NotificationApi {
    static func register() { NotificationApiChannel.register(LocalNotificationsPlugin()) }

    func show(id: Int32, title: String, body: String) async throws {
        guard id >= 0, !title.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty,
            !body.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty,
            title.utf16.count <= 256, body.utf16.count <= 4096
        else {
            throw ChannelFailure("invalid_argument", "Invalid notification id, title or body")
        }
        try Task.checkCancellation()
        let center = UNUserNotificationCenter.current()
        let granted: Bool
        do {
            granted = try await center.requestAuthorization(options: [.alert, .sound, .badge])
        } catch { throw ChannelFailure("permission_denied", error.localizedDescription) }
        try Task.checkCancellation()
        guard granted else {
            throw ChannelFailure("permission_denied", "Notification permission was denied")
        }
        let content = UNMutableNotificationContent()
        content.title = title
        content.body = body
        let request = UNNotificationRequest(
            identifier: "dotnative.\(id)", content: content, trigger: nil)
        do { try await center.add(request) } catch {
            throw ChannelFailure("notification_failed", error.localizedDescription)
        }
    }
}
