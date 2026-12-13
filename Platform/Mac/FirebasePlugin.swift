import Darwin
import FirebaseAnalytics
import FirebaseCore
import FirebaseCrashlytics
import FirebaseMessaging
import FirebaseRemoteConfig
import ObjectiveC
import AppKit
import UserNotifications

/// Implements the generated `FirebaseBridge` (see DotNative.Firebase.Contracts.g.swift, generated from
/// FirebaseContract.cs). The notification stream stays an untyped event channel: its wire name
/// `dotnative.firebase.messages` differs from a typed stream's `dotnative.firebase#messages`.
@MainActor final class FirebasePlugin: FirebaseBridge {
    private static var instance: FirebasePlugin?
    static func register() {
        guard instance == nil else { return }
        let plugin = FirebasePlugin()
        instance = plugin
        FirebaseBridgeChannel.register(plugin)
        _ = NativeEventChannel(
            "dotnative.firebase.messages",
            onListen: { _, sink in FirebaseMessages.sink = sink },
            onCancel: { _ in FirebaseMessages.sink = nil }
        )
        UNUserNotificationCenter.current().delegate = FirebaseNotificationCenter.shared
    }

    func initialize(
        apiKey: String, applicationId: String, projectId: String, messagingSenderId: String,
        storageBucket: String, bundleId: String
    ) async throws {
        guard !apiKey.isEmpty, !applicationId.isEmpty, !projectId.isEmpty,
            !messagingSenderId.isEmpty, !storageBucket.isEmpty
        else {
            throw ChannelFailure("invalid_argument", "Firebase options are incomplete")
        }
        if FirebaseApp.app() == nil {
            let options = FirebaseOptions(googleAppID: applicationId, gcmSenderID: messagingSenderId)
            options.apiKey = apiKey
            options.projectID = projectId
            options.storageBucket = storageBucket
            if !bundleId.isEmpty { options.bundleID = bundleId }
            FirebaseApp.configure(options: options)
        }
    }

    func logEvent(name: String, parameters: [String: String]) async throws {
        guard !name.isEmpty else {
            throw ChannelFailure("invalid_argument", "An event name is required")
        }
        Analytics.logEvent(name, parameters: parameters)
    }

    func log(message: String) async throws {
        guard !message.isEmpty else {
            throw ChannelFailure("invalid_argument", "A message is required")
        }
        Crashlytics.crashlytics().log(message)
    }

    func recordError(message: String) async throws {
        guard !message.isEmpty else {
            throw ChannelFailure("invalid_argument", "An error message is required")
        }
        Crashlytics.crashlytics().record(
            error: NSError(
                domain: "DotNative.Firebase", code: 1,
                userInfo: [NSLocalizedDescriptionKey: message]))
    }

    func setCustomKey(key: String, value: String) async throws {
        guard !key.isEmpty else {
            throw ChannelFailure("invalid_argument", "A key and a value are required")
        }
        Crashlytics.crashlytics().setCustomValue(value, forKey: key)
    }

    func getToken() async throws -> String {
        let failure: String? = await withCheckedContinuation { continuation in
            ApnsRegistration.prepare { continuation.resume(returning: $0) }
        }
        if let failure { throw ChannelFailure("unavailable", failure) }
        return try await withCheckedThrowingContinuation { continuation in
            Messaging.messaging().token { token, error in
                if let token, !token.isEmpty {
                    continuation.resume(returning: token)
                } else {
                    continuation.resume(
                        throwing: ChannelFailure(
                            "unavailable", error?.localizedDescription ?? "Token request failed"))
                }
            }
        }
    }

    func requestNotificationPermission() async throws -> String {
        let granted: Bool = await withCheckedContinuation { continuation in
            UNUserNotificationCenter.current().requestAuthorization(options: [
                .alert, .badge, .sound,
            ]) { granted, _ in continuation.resume(returning: granted) }
        }
        if granted { ApnsRegistration.register() }
        return granted ? "authorized" : "denied"
    }

    func fetchRemoteConfig() async throws {
        try await withCheckedThrowingContinuation { (continuation: CheckedContinuation<Void, Error>) in
            RemoteConfig.remoteConfig().fetchAndActivate { _, error in
                if let error {
                    continuation.resume(
                        throwing: ChannelFailure("firebase", error.localizedDescription))
                } else {
                    continuation.resume()
                }
            }
        }
    }

    func getRemoteString(key: String) async throws -> String {
        guard !key.isEmpty else {
            throw ChannelFailure("invalid_argument", "A Remote Config key is required")
        }
        return RemoteConfig.remoteConfig().configValue(forKey: key).stringValue
    }
}

private final class FirebaseNotificationCenter: NSObject, UNUserNotificationCenterDelegate {
    static let shared = FirebaseNotificationCenter()

    func userNotificationCenter(
        _ center: UNUserNotificationCenter,
        willPresent notification: UNNotification,
        withCompletionHandler completionHandler:
            @escaping (UNNotificationPresentationOptions) -> Void
    ) {
        let title = notification.request.content.title
        let body = notification.request.content.body
        Task { @MainActor in FirebaseMessages.emit(title: title, body: body) }
        completionHandler([.banner, .sound])
    }

    func userNotificationCenter(
        _ center: UNUserNotificationCenter,
        didReceive response: UNNotificationResponse,
        withCompletionHandler completionHandler: @escaping () -> Void
    ) {
        let content = response.notification.request.content
        Task { @MainActor in
            FirebaseMessages.emit(title: content.title, body: content.body)
            // Optional runtime ABI keeps this plugin compatible with older hosts.
            // Only taps emit activations; foreground delivery must not navigate.
            var payload: [String: String] = [:]
            for (key, value) in content.userInfo {
                if let key = key as? String, let value = value as? String { payload[key] = value }
            }
            if payload["gcm.message_id"] == nil && payload["google.message_id"] == nil {
                payload["deliveryId"] = response.notification.request.identifier
            }
            guard let data = try? JSONSerialization.data(withJSONObject: payload),
                data.count <= 16384,
                let symbol = dlsym(
                    UnsafeMutableRawPointer(bitPattern: -2), "dotnative_open_activation")
            else { return }
            let publish = unsafeBitCast(
                symbol, to: (@convention(c) (UInt32, UnsafeRawPointer?, UInt) -> Void).self)
            data.withUnsafeBytes { publish(21, $0.baseAddress, UInt($0.count)) }
        }
        completionHandler()
    }
}

/// The host AppDelegate does not implement the APNs callbacks. Forward the device
/// token into Firebase, then let an existing implementation run.
private enum ApnsRegistration {
    private static var installed = false
    private static var registerOriginal: IMP?
    private static var failureOriginal: IMP?
    private static var waiters: [Waiter] = []

    private final class Waiter {
        var finished = false
        let finish: (String?) -> Void
        init(_ finish: @escaping (String?) -> Void) { self.finish = finish }
        func complete(_ result: String?) {
            guard !finished else { return }
            finished = true
            finish(result)
        }
    }

    static func register() {
        install()
        NSApplication.shared.registerForRemoteNotifications()
    }

    static func prepare(_ done: @escaping (String?) -> Void) {
        Task { @MainActor in
            install()
            if Messaging.messaging().apnsToken != nil {
                done(nil)
                return
            }
            let waiter = Waiter(done)
            waiters.append(waiter)
            NSApplication.shared.registerForRemoteNotifications()
            Task { @MainActor in
                try? await Task.sleep(nanoseconds: 12_000_000_000)
                guard !waiter.finished else { return }
                waiters.removeAll { $0 === waiter }
                waiter.complete("APNs registration did not complete")
            }
        }
    }

    private static func install() {
        guard !installed, let delegate = NSApplication.shared.delegate else { return }
        let cls: AnyClass = object_getClass(delegate)!
        hook(
            cls, "application:didRegisterForRemoteNotificationsWithDeviceToken:", "v@:@@",
            { original in registerOriginal = original },
            { (obj: AnyObject, app: NSApplication, token: Data) in
                let previous = registerOriginal
                let sel = sel_registerName(
                    "application:didRegisterForRemoteNotificationsWithDeviceToken:")
                Task { @MainActor in
                    Messaging.messaging().apnsToken = token
                    finish(nil)
                }
                if let previous {
                    unsafeBitCast(
                        previous,
                        to: (@convention(c) (AnyObject, Selector, NSApplication, Data) -> Void).self
                    )(obj, sel, app, token)
                }
            } as @convention(block) (AnyObject, NSApplication, Data) -> Void as AnyObject)
        hook(
            cls, "application:didFailToRegisterForRemoteNotificationsWithError:", "v@:@@",
            { original in failureOriginal = original },
            { (obj: AnyObject, app: NSApplication, error: NSError) in
                let previous = failureOriginal
                let sel = sel_registerName(
                    "application:didFailToRegisterForRemoteNotificationsWithError:")
                let message = error.localizedDescription
                Task { @MainActor in finish(message) }
                if let previous {
                    unsafeBitCast(
                        previous,
                        to: (@convention(c) (AnyObject, Selector, NSApplication, NSError) -> Void)
                            .self
                    )(obj, sel, app, error)
                }
            } as @convention(block) (AnyObject, NSApplication, NSError) -> Void as AnyObject)
        installed = true
    }

    private static func hook(
        _ cls: AnyClass, _ name: String, _ encoding: String,
        _ remember: (IMP?) -> Void,
        _ block: AnyObject
    ) {
        let sel = sel_registerName(name)
        let imp = imp_implementationWithBlock(block)
        let added = encoding.withCString { class_addMethod(cls, sel, imp, $0) }
        if added {
            remember(nil)
        } else if let method = class_getInstanceMethod(cls, sel) {
            remember(method_getImplementation(method))
            method_setImplementation(method, imp)
        }
    }

    private static func finish(_ result: String?) {
        let pending = waiters
        waiters.removeAll()
        pending.forEach { $0.complete(result) }
    }
}

private enum FirebaseMessages {
    static var sink: NativeEventSink?
    @MainActor static func emit(title: String, body: String) {
        sink?.success(.map(["title": .string(title), "body": .string(body)]))
    }
}
