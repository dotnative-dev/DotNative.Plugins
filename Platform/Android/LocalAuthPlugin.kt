package com.dotnative.plugins

import android.app.Activity
import android.app.KeyguardManager

class LocalAuthPlugin(private val activity: Activity) : AuthenticationApi {
    init {
        AuthenticationApiChannel.register(this)
    }

    private val keyguard = activity.getSystemService(KeyguardManager::class.java)

    override fun canAuthenticate(allowDeviceCredential: Boolean, result: NativeResult<Boolean>) {
        result.success(allowDeviceCredential && keyguard?.isDeviceSecure == true)
    }

    @Suppress("DEPRECATION")
    override fun authenticate(reason: String, allowDeviceCredential: Boolean, result: NativeResult<Boolean>) {
        if (reason.isBlank() || reason.length > 512) {
            throw NativeChannelException("invalid_argument", "An authentication reason is required")
        }
        if (!allowDeviceCredential || keyguard?.isDeviceSecure != true) {
            throw NativeChannelException("not_available", "A secure device credential is required")
        }
        val intent = keyguard.createConfirmDeviceCredentialIntent("Authenticate", reason)
            ?: throw NativeChannelException("not_available", "The system credential screen is unavailable")
        try {
            val code = NativeChannels.launch(activity, intent) { status, _ ->
                result.success(status == Activity.RESULT_OK)
            }
            result.onCancel {
                NativeChannels.cancelResult(code)
                runCatching { activity.finishActivity(code) }
            }
        } catch (error: Exception) {
            result.failure(NativeChannelException("authentication_failed", error.message ?: "Cannot start authentication"))
        }
    }
}
