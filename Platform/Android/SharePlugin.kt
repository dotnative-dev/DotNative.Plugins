package com.dotnative.plugins

import android.app.Activity
import android.content.Intent

/**
 * Implements the generated [ShareApi] (DotNative.Share.Contracts.g.kt, generated from ShareContract.cs). The
 * chooser is started from the main looper; the call completes once it has been presented.
 */
class SharePlugin(private val activity: Activity) : ShareApi {

    init {
        ShareApiChannel.register(this)
    }

    override fun shareText(text: String, subject: String?, result: NativeResult<Unit>) {
        if (text.isBlank() || text.length > 256_000) {
            result.failure(
                NativeChannelException(
                    "invalid_argument",
                    "Text is required and must be at most 256 KB",
                )
            )
            return
        }
        try {
            val title = subject?.takeIf { it.isNotBlank() }
            val intent =
                Intent(Intent.ACTION_SEND).apply {
                    type = "text/plain"
                    putExtra(Intent.EXTRA_TEXT, text)
                    if (title != null) putExtra(Intent.EXTRA_SUBJECT, title)
                }
            activity.startActivity(Intent.createChooser(intent, title ?: "Share"))
            result.success(Unit)
        } catch (error: Exception) {
            result.failure(
                NativeChannelException(
                    "share_unavailable",
                    error.message ?: "No share target is available",
                )
            )
        }
    }
}
