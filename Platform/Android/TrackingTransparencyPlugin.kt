package com.dotnative.plugins

import android.app.Activity

// The package entry point is shared by all mobile hosts. ATT is Apple-only.
class TrackingTransparencyPlugin(@Suppress("UNUSED_PARAMETER") activity: Activity) : TrackingApi {
    init {
        TrackingApiChannel.register(this)
    }

    override fun status(result: NativeResult<String>) = result.success("notSupported")
    override fun request(result: NativeResult<String>) = result.success("notSupported")
    override fun advertisingIdentifier(result: NativeResult<String>) =
        result.success("00000000-0000-0000-0000-000000000000")
}
