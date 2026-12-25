package com.dotnative.plugins

import android.app.Activity
import android.view.View
import android.view.ViewGroup
import android.widget.FrameLayout
import com.dotnative.runtime.NativeHost
import com.google.android.gms.ads.AdView

internal fun registerBannerViews(activity: Activity, count: Int, bannerAt: (Int) -> AdView?) {
    for (slot in 0 until count) NativeHost.registerPlatformView(
        "dotnative.ads.banner.$slot",
        object : NativeHost.PlatformViewFactory {
            override fun create(nodeId: Int): View {
                val container = FrameLayout(activity)
                bannerAt(slot)?.let { banner ->
                    (banner.parent as? ViewGroup)?.removeView(banner)
                    container.addView(banner, FrameLayout.LayoutParams(-1, -1))
                    banner.resume()
                }
                return container
            }

            override fun detach(child: View, nodeId: Int) {
                (child as? ViewGroup)?.let { group ->
                    (group.getChildAt(0) as? AdView)?.pause()
                    group.removeAllViews()
                }
            }
        },
    )
}
