package com.dotnative.plugins

import android.app.Activity
import android.app.AlertDialog
import android.net.Uri
import android.widget.MediaController
import android.widget.VideoView

class VideoPlayerPlugin(private val activity: Activity) : VideoApi {
    private var dialog: AlertDialog? = null

    init {
        VideoApiChannel.register(this)
        NativeChannels.channel(VideoApiChannel.contract.name).onReset = { dismiss() }
    }

    override fun open(uri: String, result: NativeResult<Unit>) {
        val source = Uri.parse(uri)
        if (source.scheme !in setOf("file", "http", "https")) {
            result.failure(NativeChannelException("invalid_uri", "A file, HTTP or HTTPS URI is required"))
            return
        }
        try {
            dismiss()
            val video = VideoView(activity)
            video.setVideoURI(source)
            video.setMediaController(MediaController(activity).also { it.setAnchorView(video) })
            val current = AlertDialog.Builder(activity).setView(video).create()
            current.setOnDismissListener {
                video.stopPlayback()
                if (dialog === current) dialog = null
            }
            dialog = current
            current.show()
            video.start()
            result.success(Unit)
        } catch (error: Exception) {
            dismiss()
            result.failure(NativeChannelException("playback_failed", error.message ?: "Could not open video"))
        }
    }

    override fun close(result: NativeResult<Unit>) {
        dismiss()
        result.success(Unit)
    }

    private fun dismiss() {
        dialog?.dismiss()
        dialog = null
    }
}
