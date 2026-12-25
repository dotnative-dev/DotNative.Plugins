package com.dotnative.plugins

import android.Manifest.permission.*
import android.app.Activity
import android.content.pm.PackageManager
import android.os.Build

class PermissionsPlugin(private val activity: Activity) : PermissionApi {
    private data class Request(val code: Int, val name: String, val result: NativeResult<String>)
    private var pending: Request? = null
    private val asked = mutableSetOf<String>()
    private var nextCode = 0x6100
    private val listener: (Int, Array<String>, IntArray) -> Boolean = { code, names, grants ->
        val request = pending
        if (request == null || request.code != code) false
        else {
            pending = null
            if (names.isNotEmpty() && grants.isNotEmpty()) asked.add(request.name)
            request.result.success(status(request.name))
            true
        }
    }

    init {
        PermissionApiChannel.register(this)
        NativeChannels.permissionResultListeners.add(listener)
        NativeChannels.channel(PermissionApiChannel.contract.name).onDetach = {
            NativeChannels.permissionResultListeners.remove(listener)
            pending = null
        }
    }

    private fun name(kind: String) = when (kind) {
        "camera" -> CAMERA
        "microphone" -> RECORD_AUDIO
        "location" -> ACCESS_FINE_LOCATION
        "notifications" -> if (Build.VERSION.SDK_INT >= 33) POST_NOTIFICATIONS else ""
        else -> throw NativeChannelException("invalid_permission", "Unknown permission")
    }

    private fun status(name: String): String {
        if (name.isEmpty() || Build.VERSION.SDK_INT < 23 ||
            activity.checkSelfPermission(name) == PackageManager.PERMISSION_GRANTED ||
            (name == ACCESS_FINE_LOCATION &&
                activity.checkSelfPermission(ACCESS_COARSE_LOCATION) == PackageManager.PERMISSION_GRANTED)
        ) return "granted"
        if (name in asked && !activity.shouldShowRequestPermissionRationale(name)) return "permanentlyDenied"
        return "denied"
    }

    override fun check(permission: String, result: NativeResult<String>) {
        result.success(status(name(permission)))
    }

    override fun request(permission: String, result: NativeResult<String>) {
        val key = name(permission)
        if (status(key) == "granted") {
            result.success("granted")
            return
        }
        if (pending != null) throw NativeChannelException("busy", "A permission request is pending")
        val names = if (key == ACCESS_FINE_LOCATION) arrayOf(ACCESS_COARSE_LOCATION, key) else arrayOf(key)
        val code = nextCode++
        if (nextCode > 0x7fff) nextCode = 0x6100
        pending = Request(code, key, result)
        result.onCancel { if (pending?.code == code) pending = null }
        try {
            NativeChannels.requestPermissions(activity, code, names)
        } catch (error: Exception) {
            pending = null
            throw NativeChannelException("permission_unavailable", error.message ?: "Cannot request permission")
        }
    }
}

// Older DotNative hosts deliver results via Activity. In the shared SDK the
// NativeChannels member takes precedence and routes through its result fragment.
private fun NativeChannels.requestPermissions(activity: Activity, code: Int, names: Array<String>) {
    activity.requestPermissions(names, code)
}
