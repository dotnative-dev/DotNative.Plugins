package com.dotnative.plugins

import android.app.Activity
import android.graphics.Color
import android.graphics.drawable.GradientDrawable
import android.view.Gravity
import android.widget.TextView
import android.widget.Toast

/** Implements the generated [ToastApi] (DotNative.Toast.Contracts.g.kt, generated from ToastContract.cs). */
class ToastPlugin(private val activity: Activity) : ToastApi {
    init {
        ToastApiChannel.register(this)
    }

    override fun show(message: String, result: NativeResult<Unit>) {
        if (message.isBlank() || message.length > 2_000) {
            result.failure(
                NativeChannelException(
                    "invalid_argument",
                    "A message of at most 2000 characters is required",
                )
            )
            return
        }
        activity.runOnUiThread {
            show(message)
            result.success(Unit)
        }
    }

    @Suppress("DEPRECATION")
    private fun show(message: String) {
        val density = activity.resources.displayMetrics.density
        val background =
            GradientDrawable().apply {
                setColor(Color.rgb(246, 246, 246))
                cornerRadius = 40 * density
            }
        val text =
            TextView(activity).apply {
                this.text = message
                textSize = 16f
                setTextColor(Color.rgb(128, 128, 128))
                gravity = Gravity.CENTER
                maxLines = 8
                setPadding(
                    (16 * density).toInt(),
                    (10 * density).toInt(),
                    (16 * density).toInt(),
                    (10 * density).toInt(),
                )
                this.background = background
            }
        Toast(activity).apply {
            duration = Toast.LENGTH_SHORT
            view = text
            setGravity(Gravity.CENTER, 0, 0)
            show()
        }
    }
}
