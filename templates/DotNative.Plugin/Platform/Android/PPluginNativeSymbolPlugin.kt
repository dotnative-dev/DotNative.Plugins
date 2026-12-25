package com.dotnative.plugins

import android.app.Activity
import android.os.Build

class PPluginNativeSymbolPlugin(activity: Activity) : PPluginNativeSymbolInfo {
    init {
        PPluginNativeSymbolInfoChannel.register(this)
    }

    override fun read(): String = "Android: " + Build.MODEL
}
