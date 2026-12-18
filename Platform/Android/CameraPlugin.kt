package com.dotnative.plugins

import android.app.Activity
import android.content.Intent
import android.graphics.Bitmap
import java.io.ByteArrayOutputStream

class CameraPlugin(private val activity: Activity) : CameraApi {
    private var pending: NativeResult<ByteArray?>? = null

    init {
        CameraApiChannel.register(this)
    }

    override fun capturePhoto(result: NativeResult<ByteArray?>) {
        if (pending != null) {
            result.failure(NativeChannelException("busy", "A camera capture is already open"))
            return
        }
        val intent = Intent("android.media.action.IMAGE_CAPTURE")
        if (intent.resolveActivity(activity.packageManager) == null) {
            result.failure(NativeChannelException("unavailable", "No camera app is installed"))
            return
        }
        try {
            pending = result
            val code =
                NativeChannels.launch(activity, intent) { status, data ->
                    if (pending !== result) return@launch
                    pending = null
                    if (status != Activity.RESULT_OK) {
                        result.success(null)
                        return@launch
                    }
                    val bitmap = data?.extras?.get("data") as? Bitmap
                    if (bitmap == null) {
                        result.failure(NativeChannelException("capture_failed", "Camera returned no image"))
                        return@launch
                    }
                    val output = ByteArrayOutputStream()
                    bitmap.compress(Bitmap.CompressFormat.JPEG, 75, output)
                    val bytes = output.toByteArray()
                    if (bytes.size > 900_000)
                        result.failure(NativeChannelException(
                            "capture_failed",
                            "Camera thumbnail exceeded the channel size limit",
                        ))
                    else result.success(bytes)
                }
            result.onCancel {
                if (pending !== result) return@onCancel
                NativeChannels.cancelResult(code)
                runCatching {
                    activity.finishActivity(code)
                }
                pending = null
            }
        } catch (error: Exception) {
            pending = null
            result.failure(NativeChannelException("capture_failed", error.message ?: "Could not launch camera"))
        }
    }
}
