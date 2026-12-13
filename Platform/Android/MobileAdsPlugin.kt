package com.dotnative.plugins

import android.app.Activity
import android.content.pm.PackageManager
import android.view.Gravity
import android.view.ViewGroup
import android.widget.FrameLayout
import com.google.android.gms.ads.AdError
import com.google.android.gms.ads.AdListener
import com.google.android.gms.ads.AdRequest
import com.google.android.gms.ads.AdSize
import com.google.android.gms.ads.AdView
import com.google.android.gms.ads.FullScreenContentCallback
import com.google.android.gms.ads.LoadAdError
import com.google.android.gms.ads.MobileAds
import com.google.android.gms.ads.appopen.AppOpenAd

/**
 * Implements the generated [AdsApi] (DotNative.GoogleMobileAds.Contracts.g.kt, generated from AdsContracts.cs). Requests
 * arrive on the main looper and the Google SDK calls back on it.
 */
class MobileAdsPlugin(private val activity: Activity) : AdsApi {
    private var appOpen: AppOpenAd? = null
    private var banner: AdView? = null

    init {
        PlacementAdsPlugin(activity)
        AdsApiChannel.register(this)
    }

    override fun initialize(applicationId: String?, result: NativeResult<Unit>) {
        if (applicationId != null) {
            @Suppress("DEPRECATION")
            val actual =
                activity.packageManager
                    .getApplicationInfo(activity.packageName, PackageManager.GET_META_DATA)
                    .metaData
                    ?.getString("com.google.android.gms.ads.APPLICATION_ID")
            if (actual != applicationId) {
                result.failure(
                    NativeChannelException(
                        "configuration_mismatch",
                        "AddAdMobAds application ID does not match AndroidManifest.xml",
                    )
                )
                return
            }
        }
        MobileAds.initialize(activity) { activity.runOnUiThread { result.success(Unit) } }
    }

    override fun loadAppOpen(adUnitId: String, result: NativeResult<Unit>) {
        if (adUnitId.isBlank()) {
            result.failure(NativeChannelException("invalid_argument", "An ad unit id is required"))
            return
        }
        AppOpenAd.load(
            activity,
            adUnitId,
            AdRequest.Builder().build(),
            object : AppOpenAd.AppOpenAdLoadCallback() {
                override fun onAdLoaded(ad: AppOpenAd) {
                    appOpen = ad
                    activity.runOnUiThread { result.success(Unit) }
                }

                override fun onAdFailedToLoad(error: LoadAdError) {
                    activity.runOnUiThread {
                        result.failure(NativeChannelException("ad_failed", error.message))
                    }
                }
            },
        )
    }

    override fun showAppOpen(result: NativeResult<Unit>) {
        val ad = appOpen
        if (ad == null) {
            result.failure(NativeChannelException("unavailable", "No app-open ad is loaded"))
            return
        }
        appOpen = null
        ad.fullScreenContentCallback =
            object : FullScreenContentCallback() {
                override fun onAdDismissedFullScreenContent() {
                    result.success(Unit)
                }

                override fun onAdFailedToShowFullScreenContent(error: AdError) {
                    result.failure(NativeChannelException("ad_failed", error.message))
                }
            }
        ad.show(activity)
    }

    override fun showBanner(adUnitId: String, result: NativeResult<Unit>) {
        if (adUnitId.isBlank()) {
            result.failure(NativeChannelException("invalid_argument", "An ad unit id is required"))
            return
        }
        activity.runOnUiThread {
            removeBanner()
            val view = AdView(activity)
            view.adUnitId = adUnitId
            view.setAdSize(AdSize.LARGE_BANNER)
            val content = activity.window.decorView.findViewById<ViewGroup>(android.R.id.content)
            content.addView(
                view,
                FrameLayout.LayoutParams(
                    FrameLayout.LayoutParams.WRAP_CONTENT,
                    FrameLayout.LayoutParams.WRAP_CONTENT,
                    Gravity.BOTTOM or Gravity.CENTER_HORIZONTAL,
                ),
            )
            view.adListener =
                object : AdListener() {
                    override fun onAdLoaded() {
                        result.success(Unit)
                    }

                    override fun onAdFailedToLoad(error: LoadAdError) {
                        removeBanner()
                        result.failure(NativeChannelException("ad_failed", error.message))
                    }
                }
            banner = view
            view.loadAd(AdRequest.Builder().build())
        }
    }

    override fun hideBanner(result: NativeResult<Unit>) {
        activity.runOnUiThread {
            removeBanner()
            result.success(Unit)
        }
    }

    private fun removeBanner() {
        val view = banner ?: return
        (view.parent as? ViewGroup)?.removeView(view)
        view.destroy()
        banner = null
    }
}
