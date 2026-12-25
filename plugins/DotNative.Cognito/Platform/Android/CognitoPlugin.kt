package com.dotnative.plugins

import android.app.Activity
import android.app.Application
import android.content.Intent
import android.net.Uri
import android.os.Bundle
import android.os.Handler
import android.os.Looper

/**
 * Implements the generated [CognitoHostedUiApi] (DotNative.Cognito.Contracts.g.kt, generated from
 * CognitoHostedUiContract.cs). Requests arrive on the main looper.
 */
private class CognitoHostedUiPlugin(private val activity: Activity) : CognitoHostedUiApi {
    override fun signIn(
        operationId: String,
        url: String,
        host: String,
        scheme: String,
        private: Boolean,
        result: NativeResult<String>,
    ) {
        // Managed code cancelled the call: dismiss the browser session of this operation.
        result.onCancel { HostedSignIn.cancel(operationId) }
        if (result.isCancelled) return
        HostedSignIn.start(activity, operationId, url, host, scheme) { value, error ->
            if (value != null) result.success(value)
            else result.failure(NativeChannelException(error ?: "authentication_failed", error ?: "Authentication failed"))
        }
    }

    override fun cancel(operationId: String, result: NativeResult<Unit>) {
        HostedSignIn.cancel(operationId)
        result.success(Unit)
    }
}

@Suppress("unused")
fun CognitoPlugin(activity: Activity) {
    CognitoHostedUiApiChannel.register(CognitoHostedUiPlugin(activity))
}

private object HostedSignIn {
    private var operationId: String? = null
    fun cancel(id: String) {
        if (operationId != id) return
        val activity = owner
        finish(null, "authentication_cancelled")
        if (activity != null && !activity.isFinishing)
            activity.startActivity(Intent(activity, activity.javaClass).addFlags(Intent.FLAG_ACTIVITY_REORDER_TO_FRONT))
    }
    private var callback: ((String?, String?) -> Unit)? = null
    private var owner: Activity? = null
    private var scheme: String? = null
    private var lifecycle: Application.ActivityLifecycleCallbacks? = null

    fun start(
        activity: Activity,
        id: String,
        url: String,
        host: String,
        scheme: String,
        completion: (String?, String?) -> Unit,
    ) {
        if (callback != null) {
            completion(null, "authentication_busy")
            return
        }
        val uri = Uri.parse(url)
        if (
            uri.scheme != "https" ||
                uri.host != host ||
                host.isEmpty() ||
                scheme.isEmpty() ||
                scheme == "http" ||
                scheme == "https"
        ) {
            completion(null, "invalid_authentication_url")
            return
        }
        operationId = id
        callback = completion
        owner = activity
        this.scheme = scheme
        val observer =
            object : Application.ActivityLifecycleCallbacks {
                override fun onActivityResumed(current: Activity) {
                    if (current === activity)
                        Handler(Looper.getMainLooper()).postDelayed(
                            { if (operationId == id && callback != null) finish(null, "authentication_cancelled") },
                            500,
                        )
                }

                override fun onActivityCreated(a: Activity, b: Bundle?) {}

                override fun onActivityStarted(a: Activity) {}

                override fun onActivityPaused(a: Activity) {}

                override fun onActivityStopped(a: Activity) {}

                override fun onActivitySaveInstanceState(a: Activity, b: Bundle) {}

                override fun onActivityDestroyed(a: Activity) {
                    if (a === activity) finish(null, "authentication_cancelled")
                }
            }
        lifecycle = observer
        activity.application.registerActivityLifecycleCallbacks(observer)
        try {
            activity.startActivity(Intent(Intent.ACTION_VIEW, uri))
        } catch (error: Exception) {
            finish(null, error.message ?: "authentication_failed")
        }
    }

    fun redirect(activity: Activity, uri: Uri?) {
        val expected = scheme
        val source = owner
        if (expected != null && uri?.scheme == expected) {
            finish(uri.toString(), null)
            if (source != null)
                activity.startActivity(
                    Intent(activity, source.javaClass).addFlags(Intent.FLAG_ACTIVITY_REORDER_TO_FRONT)
                )
        }
        activity.finish()
    }

    private fun finish(value: String?, error: String?) {
        val completion = callback ?: return
        val activity = owner
        val observer = lifecycle
        callback = null
        operationId = null
        owner = null
        scheme = null
        lifecycle = null
        if (activity != null && observer != null)
            activity.application.unregisterActivityLifecycleCallbacks(observer)
        completion(value, error)
    }
}

class CognitoRedirectActivity : Activity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        HostedSignIn.redirect(this, intent.data)
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        HostedSignIn.redirect(this, intent.data)
    }
}
