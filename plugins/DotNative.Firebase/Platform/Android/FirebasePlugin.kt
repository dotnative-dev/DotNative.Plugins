package com.dotnative.plugins

import android.app.Activity
import android.content.pm.PackageManager
import android.os.Build
import android.os.Bundle
import com.google.firebase.FirebaseApp
import com.google.firebase.FirebaseOptions
import com.google.firebase.analytics.FirebaseAnalytics
import com.google.firebase.crashlytics.FirebaseCrashlytics
import com.google.firebase.messaging.FirebaseMessaging
import com.google.firebase.remoteconfig.FirebaseRemoteConfig

/**
 * Implements the generated [FirebaseBridge] (DotNative.Firebase.Contracts.g.kt, generated from FirebaseContract.cs).
 * The notification stream stays an untyped event channel: its wire name
 * `dotnative.firebase.messages` differs from a typed stream's `dotnative.firebase#messages`.
 */
class FirebasePlugin(private val activity: Activity) : FirebaseBridge {
    private var notificationCode = 52000
    private val notificationResults = mutableMapOf<Int, NativeResult<String>>()
    private val permissionListener: (Int, Array<String>, IntArray) -> Boolean = { code, _, grants ->
        val result = notificationResults.remove(code)
        if (result == null) false
        else {
            val granted = grants.firstOrNull() == PackageManager.PERMISSION_GRANTED
            result.success(if (granted) "authorized" else "denied")
            true
        }
    }

    init {
        NativeChannels.permissionResultListeners.add(permissionListener)
        FirebaseBridgeChannel.register(this)
        val contract = FirebaseBridgeChannel.contract
        val channel = NativeChannels.channel(contract.name, contract.version)
        // Pending permission requests are cancelled by the SDK on detach (each one removes
        // itself through its cancellation hook); this releases the listener and any leftovers.
        channel.onDetach = {
            NativeChannels.permissionResultListeners.remove(permissionListener)
            notificationResults.clear()
        }
        NativeEventChannel("dotnative.firebase.messages", { _, sink -> FirebaseMessages.sink = sink }, { _ ->
            FirebaseMessages.sink = null
        })
    }

    override fun initialize(
        apiKey: String,
        applicationId: String,
        projectId: String,
        messagingSenderId: String,
        storageBucket: String,
        bundleId: String,
        result: NativeResult<Unit>,
    ) {
        activity.runOnUiThread {
            try {
                if (apiKey.isBlank() || applicationId.isBlank() || projectId.isBlank() ||
                    messagingSenderId.isBlank() || storageBucket.isBlank()
                ) {
                    result.failure(NativeChannelException("invalid_argument", "Firebase options are incomplete"))
                    return@runOnUiThread
                }
                if (FirebaseApp.getApps(activity).isEmpty()) {
                    val options =
                        FirebaseOptions.Builder()
                            .setApiKey(apiKey)
                            .setApplicationId(applicationId)
                            .setProjectId(projectId)
                            .setGcmSenderId(messagingSenderId)
                            .setStorageBucket(storageBucket)
                            .build()
                    FirebaseApp.initializeApp(activity, options)
                }
                result.success(Unit)
            } catch (error: Exception) {
                result.failure(NativeChannelException("firebase", error.message ?: "Firebase could not start"))
            }
        }
    }

    override fun logEvent(name: String, parameters: Map<String, String>, result: NativeResult<Unit>) {
        if (name.isBlank()) {
            result.failure(NativeChannelException("invalid_argument", "An event name is required"))
            return
        }
        val bundle = Bundle()
        parameters.forEach { (key, value) -> bundle.putString(key, value) }
        FirebaseAnalytics.getInstance(activity).logEvent(name, bundle)
        result.success(Unit)
    }

    override fun log(message: String, result: NativeResult<Unit>) {
        if (message.isBlank()) {
            result.failure(NativeChannelException("invalid_argument", "A message is required"))
            return
        }
        FirebaseCrashlytics.getInstance().log(message)
        result.success(Unit)
    }

    override fun recordError(message: String, result: NativeResult<Unit>) {
        if (message.isBlank()) {
            result.failure(NativeChannelException("invalid_argument", "An error message is required"))
            return
        }
        FirebaseCrashlytics.getInstance().recordException(IllegalStateException(message))
        result.success(Unit)
    }

    override fun setCustomKey(key: String, value: String, result: NativeResult<Unit>) {
        if (key.isBlank()) {
            result.failure(NativeChannelException("invalid_argument", "A key and a value are required"))
            return
        }
        FirebaseCrashlytics.getInstance().setCustomKey(key, value)
        result.success(Unit)
    }

    override fun getToken(result: NativeResult<String>) {
        FirebaseMessaging.getInstance().token.addOnCompleteListener { task ->
            activity.runOnUiThread {
                val token = task.result
                if (task.isSuccessful && !token.isNullOrBlank()) result.success(token)
                else result.failure(NativeChannelException("unavailable", task.exception?.message ?: "Token request failed"))
            }
        }
    }

    override fun requestNotificationPermission(result: NativeResult<String>) {
        if (Build.VERSION.SDK_INT < 33) {
            result.success("authorized")
            return
        }
        val permission = android.Manifest.permission.POST_NOTIFICATIONS
        if (activity.checkSelfPermission(permission) == PackageManager.PERMISSION_GRANTED) {
            result.success("authorized")
            return
        }
        if (notificationCode > 65535) {
            result.failure(NativeChannelException("busy", "Permission request identifiers are exhausted"))
            return
        }
        val code = notificationCode++
        notificationResults[code] = result
        result.onCancel { notificationResults.remove(code) }
        try {
            NativeChannels.requestPermissions(activity, code, arrayOf(permission))
        } catch (error: Exception) {
            notificationResults.remove(code)
            result.failure(NativeChannelException("permission_unavailable", error.message ?: "Could not request permission"))
        }
    }

    override fun fetchRemoteConfig(result: NativeResult<Unit>) {
        FirebaseRemoteConfig.getInstance().fetchAndActivate().addOnCompleteListener { task ->
            activity.runOnUiThread {
                if (task.isSuccessful) result.success(Unit)
                else result.failure(NativeChannelException("firebase", task.exception?.message ?: "Remote Config fetch failed"))
            }
        }
    }

    override fun getRemoteString(key: String, result: NativeResult<String>) {
        if (key.isBlank()) {
            result.failure(NativeChannelException("invalid_argument", "A Remote Config key is required"))
            return
        }
        result.success(FirebaseRemoteConfig.getInstance().getString(key))
    }
}

// Older DotNative hosts deliver results via Activity. In the shared SDK the
// NativeChannels member takes precedence and routes through its result fragment.
private fun NativeChannels.requestPermissions(activity: Activity, code: Int, names: Array<String>) {
    activity.requestPermissions(names, code)
}
