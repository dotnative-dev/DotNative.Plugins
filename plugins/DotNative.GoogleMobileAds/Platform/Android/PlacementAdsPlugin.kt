package com.dotnative.plugins

import android.app.Activity
import android.app.Application
import android.os.Bundle
import android.view.View
import android.view.ViewGroup
import android.widget.FrameLayout
import com.dotnative.runtime.NativeHost
import com.google.android.gms.ads.*
import com.google.android.gms.ads.appopen.AppOpenAd
import com.google.android.ump.*

/**
 * Implements the generated [AdsPlacementsApi] (DotNative.GoogleMobileAds.Contracts.g.kt, generated from AdsContracts.cs).
 * Requests and Google SDK callbacks run on the main looper. The banner platform views
 * (`dotnative.ads.banner.N`) are registered here by hand: they are not part of the contract.
 */
class PlacementAdsPlugin(private val activity: Activity) : AdsPlacementsApi {
    private class Entry(val id: String, val slot: Int = -1) {
        var banner: AdView? = null
        var appOpen: AppOpenAd? = null
        var showing = false
        var showReply: NativeResult<Unit>? = null
        var loadReply: NativeResult<*>? = null
        val disposals = mutableListOf<NativeResult<Unit>>()
    }

    private val entries = mutableMapOf<String, Entry>()
    private val slots = arrayOfNulls<Entry>(16)
    private val consent = UserMessagingPlatform.getConsentInformation(activity)
    private var underAge = false
    private var configured = false
    private var consentBusy = false
    private var consentUpdated = false
    private var initialized = false
    private var destroyed = false

    init {
        for (slot in slots.indices) NativeHost.registerPlatformView(
            "dotnative.ads.banner.$slot",
            object : NativeHost.PlatformViewFactory {
                override fun create(nodeId: Int): View {
                    val container = FrameLayout(activity)
                    slots[slot]?.banner?.let { banner ->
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
        AdsPlacementsApiChannel.register(this)
        activity.application.registerActivityLifecycleCallbacks(
            object : Application.ActivityLifecycleCallbacks {
                override fun onActivityStopped(a: Activity) {
                    if (a === activity)
                        entries.values.filter { !it.showing }.toList().forEach(::remove)
                }

                override fun onActivityDestroyed(a: Activity) {
                    if (a === activity) {
                        destroyed = true
                        entries.values.toList().forEach {
                            it.showing = false
                            it.showReply?.failure(
                                NativeChannelException("unavailable", "Activity destroyed")
                            )
                            remove(it)
                        }
                        activity.application.unregisterActivityLifecycleCallbacks(this)
                    }
                }

                override fun onActivityCreated(a: Activity, state: Bundle?) {}

                override fun onActivityStarted(a: Activity) {}

                override fun onActivityResumed(a: Activity) {}

                override fun onActivityPaused(a: Activity) {}

                override fun onActivitySaveInstanceState(a: Activity, state: Bundle) {}
            }
        )
    }

    override fun configure(
        testDevices: List<String>,
        underAge: Boolean,
        result: NativeResult<Unit>,
    ) {
        if (entries.isNotEmpty() || consentBusy) {
            result.failure(
                NativeChannelException("busy", "Configure before consent and ad loading")
            )
            return
        }
        this.underAge = underAge
        MobileAds.setRequestConfiguration(
            RequestConfiguration.Builder()
                .setTestDeviceIds(testDevices)
                .setTagForUnderAgeOfConsent(
                    if (underAge) RequestConfiguration.TAG_FOR_UNDER_AGE_OF_CONSENT_TRUE
                    else RequestConfiguration.TAG_FOR_UNDER_AGE_OF_CONSENT_UNSPECIFIED
                )
                .build()
        )
        configured = true
        result.success(Unit)
    }

    override fun consentStatus(result: NativeResult<AdConsentStatus>) = status(result)

    override fun gatherConsent(result: NativeResult<AdConsentStatus>) {
        if (!configured || consentBusy) {
            result.failure(
                NativeChannelException("busy", "Configure first; consent flow must be exclusive")
            )
            return
        }
        consentBusy = true
        var cancelled = false
        result.onCancel { cancelled = true }
        consent.requestConsentInfoUpdate(
            activity,
            ConsentRequestParameters.Builder().setTagForUnderAgeOfConsent(underAge).build(),
            {
                if (destroyed) {
                    consentBusy = false
                    result.failure(NativeChannelException("unavailable", "Activity destroyed"))
                    return@requestConsentInfoUpdate
                }
                consentUpdated = true
                if (cancelled) {
                    consentBusy = false
                    return@requestConsentInfoUpdate
                }
                UserMessagingPlatform.loadAndShowConsentFormIfRequired(activity) { error ->
                    consentBusy = false
                    if (!cancelled) {
                        if (error != null)
                            result.failure(NativeChannelException("consent_failed", error.message))
                        else status(result)
                    }
                }
            },
            { error ->
                consentBusy = false
                if (!cancelled)
                    result.failure(NativeChannelException("consent_failed", error.message))
            },
        )
    }

    override fun privacyOptions(result: NativeResult<AdConsentStatus>) {
        if (!consentUpdated || consentBusy) {
            result.failure(NativeChannelException("busy", "Gather consent first"))
            return
        }
        if (
            consent.privacyOptionsRequirementStatus !=
                ConsentInformation.PrivacyOptionsRequirementStatus.REQUIRED
        ) {
            status(result)
            return
        }
        consentBusy = true
        var cancelled = false
        result.onCancel { cancelled = true }
        UserMessagingPlatform.showPrivacyOptionsForm(activity) { error ->
            consentBusy = false
            if (!cancelled) {
                if (error != null)
                    result.failure(NativeChannelException("consent_failed", error.message))
                else status(result)
            }
        }
    }

    override fun initialize(result: NativeResult<Unit>) {
        if (!allowed(result)) return
        MobileAds.initialize(activity) {
            activity.runOnUiThread {
                if (destroyed)
                    result.failure(NativeChannelException("unavailable", "Activity destroyed"))
                else {
                    initialized = true
                    result.success(Unit)
                }
            }
        }
    }

    override fun loadBanner(id: String, adUnitId: String, result: NativeResult<Long>) {
        if (!ready(result) || !valid(id, adUnitId, result)) return
        val slot = slots.indexOfFirst { it == null }
        if (slot < 0) {
            result.failure(
                NativeChannelException("capacity", "At most 16 live banner placements are supported")
            )
            return
        }
        val entry = Entry(id, slot)
        entry.loadReply = result
        entries[id] = entry
        slots[slot] = entry
        val banner = AdView(activity)
        entry.banner = banner
        banner.adUnitId = adUnitId
        banner.setAdSize(AdSize.LARGE_BANNER)
        result.onCancel { remove(entry) }
        banner.adListener =
            object : AdListener() {
                private var loaded = false

                override fun onAdLoaded() {
                    if (entries[id] === entry && !loaded) {
                        loaded = true
                        entry.loadReply = null
                        result.success(slot.toLong())
                    }
                }

                override fun onAdFailedToLoad(error: LoadAdError) {
                    if (entries[id] === entry && !loaded) {
                        entry.loadReply = null
                        remove(entry)
                        result.failure(NativeChannelException("ad_failed", error.message))
                    }
                }
            }
        banner.loadAd(AdRequest.Builder().build())
    }

    override fun loadAppOpen(id: String, adUnitId: String, result: NativeResult<Unit>) {
        if (!ready(result) || !valid(id, adUnitId, result)) return
        if (entries.values.count { it.slot < 0 } >= 4) {
            result.failure(
                NativeChannelException("capacity", "At most four cached app-open ads are supported")
            )
            return
        }
        val entry = Entry(id)
        entry.loadReply = result
        entries[id] = entry
        result.onCancel { remove(entry) }
        AppOpenAd.load(
            activity,
            adUnitId,
            AdRequest.Builder().build(),
            object : AppOpenAd.AppOpenAdLoadCallback() {
                override fun onAdLoaded(ad: AppOpenAd) {
                    if (entries[id] === entry) {
                        entry.appOpen = ad
                        entry.loadReply = null
                        result.success(Unit)
                    }
                }

                override fun onAdFailedToLoad(error: LoadAdError) {
                    if (entries[id] === entry) {
                        entry.loadReply = null
                        remove(entry)
                        result.failure(NativeChannelException("ad_failed", error.message))
                    }
                }
            },
        )
    }

    override fun showAppOpen(id: String, result: NativeResult<Unit>) {
        if (!ready(result)) return
        val entry = entries[id]
        val ad = entry?.appOpen
        if (entry == null || ad == null || entries.values.any { it.showing }) {
            result.failure(NativeChannelException("unavailable", "No eligible app-open ad"))
            return
        }
        entry.showing = true
        entry.showReply = result
        // Google owns fullscreen UI: cancellation suppresses completion; disposal waits for
        // dismissal.
        result.onCancel { entry.showReply = null }
        ad.fullScreenContentCallback =
            object : FullScreenContentCallback() {
                override fun onAdDismissedFullScreenContent() {
                    entry.showing = false
                    entry.showReply?.success(Unit)
                    remove(entry)
                }

                override fun onAdFailedToShowFullScreenContent(error: AdError) {
                    entry.showing = false
                    entry.showReply?.failure(NativeChannelException("ad_failed", error.message))
                    remove(entry)
                }
            }
        ad.show(activity)
    }

    override fun dispose(id: String, result: NativeResult<Unit>) {
        val entry = entries[id]
        if (entry == null) result.success(Unit)
        else if (entry.showing) entry.disposals.add(result)
        else {
            remove(entry)
            result.success(Unit)
        }
    }

    private fun valid(id: String, unit: String, result: NativeResult<*>): Boolean {
        if (id.isBlank() || id.length > 64 || unit.isBlank() || entries.containsKey(id)) {
            result.failure(NativeChannelException("invalid_argument", "Unique id and ad unit required"))
            return false
        }
        return true
    }

    private fun status(result: NativeResult<AdConsentStatus>) =
        result.success(
            AdConsentStatus(
                canRequestAds = consentUpdated && consent.canRequestAds(),
                privacyOptionsRequired =
                    consent.privacyOptionsRequirementStatus ==
                        ConsentInformation.PrivacyOptionsRequirementStatus.REQUIRED,
            )
        )

    private fun allowed(result: NativeResult<*>): Boolean {
        if (
            destroyed || !configured || !consentUpdated || consentBusy || !consent.canRequestAds()
        ) {
            result.failure(
                NativeChannelException("consent_required", "Gather consent before requesting ads")
            )
            return false
        }
        return true
    }

    private fun ready(result: NativeResult<*>): Boolean {
        if (!allowed(result)) return false
        if (!initialized) {
            result.failure(
                NativeChannelException("not_initialized", "Initialize after gathering consent")
            )
            return false
        }
        return true
    }

    private fun remove(entry: Entry) {
        if (entries[entry.id] !== entry) return
        entries.remove(entry.id)
        entry.loadReply?.failure(NativeChannelException("cancelled", "Ad load disposed"))
        entry.loadReply = null
        entry.banner?.let {
            (it.parent as? ViewGroup)?.removeView(it)
            it.adListener = object : AdListener() {}
            it.destroy()
        }
        entry.banner = null
        entry.appOpen = null
        if (entry.slot >= 0) slots[entry.slot] = null
        entry.disposals.forEach { it.success(Unit) }
        entry.disposals.clear()
        entry.showReply = null
    }
}
