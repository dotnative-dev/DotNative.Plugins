package com.dotnative.plugins

import android.app.Activity
import com.google.android.gms.ads.AdView

// Embedded placements are rejected by the public API before a slot can be allocated.
// The independent native banner and full-screen ad APIs need no renderer factories.
internal fun registerBannerViews(activity: Activity, count: Int, bannerAt: (Int) -> AdView?) = Unit
