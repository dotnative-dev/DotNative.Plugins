package com.dotnative.plugins

import android.app.Activity
import android.app.NotificationChannel
import android.app.NotificationManager
import android.os.Build

@Suppress("DEPRECATION")
class LocalNotificationsPlugin(private val activity: Activity) : NotificationApi {
    init {
        NotificationApiChannel.register(this)
    }

    override fun show(id: Int, title: String, body: String, result: NativeResult<Unit>) {
        if (id < 0 || title.isBlank() || body.isBlank() || title.length > 256 || body.length > 4096) {
            result.failure(NativeChannelException("invalid_argument", "Invalid notification id, title or body"))
            return
        }
        try {
            val manager = activity.getSystemService(NotificationManager::class.java)
            if (Build.VERSION.SDK_INT >= 26)
                manager.createNotificationChannel(
                    NotificationChannel(
                        "dotnative.default",
                        "Notifications",
                        NotificationManager.IMPORTANCE_DEFAULT,
                    ),
                )
            val notification =
                if (Build.VERSION.SDK_INT >= 26)
                    android.app.Notification.Builder(activity, "dotnative.default")
                else android.app.Notification.Builder(activity)
            notification
                .setSmallIcon(android.R.drawable.ic_dialog_info)
                .setContentTitle(title)
                .setContentText(body)
                .setAutoCancel(true)
            manager.notify(id, notification.build())
            result.success(Unit)
        } catch (error: SecurityException) {
            result.failure(NativeChannelException(
                "permission_denied",
                error.message ?: "Notification permission is required",
            ))
        } catch (error: Exception) {
            result.failure(NativeChannelException("notification_failed", error.message ?: "Could not show notification"))
        }
    }
}
