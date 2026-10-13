package com.dotnative.plugins

import android.app.Activity
import android.app.Application
import android.content.Intent
import android.net.Uri
import android.os.Bundle
import android.os.Handler
import android.os.Looper

@Suppress("unused")
fun CognitoPlugin(activity: Activity) {
    NativeChannels.channel("dotnative.cognito").handle("cancel") { arguments, reply ->
        val id = (arguments as? Map<*, *>)?.get("operationId") as? String
        if (id != null) HostedSignIn.cancel(id)
        reply.success(null)
    }
    NativeChannels.channel("dotnative.cognito").handle("signIn") { arguments, reply ->
        val fields = arguments as? Map<*, *>
        val id = fields?.get("operationId") as? String
        val url = fields?.get("url") as? String
        val host = fields?.get("host") as? String
        val scheme = fields?.get("scheme") as? String
        if (id == null || url == null || host == null || scheme == null) {
            reply.failure("invalid_arguments", "Expected authentication URL, host and scheme")
            return@handle
        }
        HostedSignIn.start(activity, id, url, host, scheme) { value, error ->
            if (value != null) reply.success(value)
            else reply.failure(error ?: "authentication_failed", error ?: "Authentication failed")
        }
    }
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
