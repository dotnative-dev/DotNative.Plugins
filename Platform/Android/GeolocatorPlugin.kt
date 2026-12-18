package com.dotnative.plugins

import android.Manifest
import android.app.Activity
import android.app.Application
import android.content.pm.PackageManager
import android.location.Location
import android.location.LocationListener
import android.location.LocationManager
import android.os.Bundle
import android.os.Looper
import com.dotnative.geolocator.LocationFix
import com.dotnative.geolocator.PositionApi
import com.dotnative.geolocator.PositionApiChannel

class GeolocatorPlugin(private val activity: Activity) : PositionApi {
    private val manager = activity.getSystemService(LocationManager::class.java)
    private var pending: Request? = null

    init {
        PositionApiChannel.register(this)
    }

    override fun getCurrentPosition(highAccuracy: Boolean, result: NativeResult<LocationFix>) {
        if (pending != null) throw NativeChannelException("busy", "Position request pending")
        val request = Request(true, result::success, result::failure)
        pending = request
        result.onCancel { request.stop() }
        request.start(highAccuracy)
    }

    override fun watch(highAccuracy: Boolean, sink: NativeStreamSink<LocationFix>): NativeCancellable {
        val request = Request(false, sink::success, sink::failure)
        request.start(highAccuracy)
        return NativeCancellable { request.stop() }
    }

    // A callback queued for an old request must never complete or stop its replacement.
    private inner class Request(
        val once: Boolean,
        val success: (LocationFix) -> Unit,
        val failure: (Throwable) -> Unit,
    ) : LocationListener, Application.ActivityLifecycleCallbacks {
        private var stopped = false

        fun start(highAccuracy: Boolean) {
            if (stopped) return
            try {
                val fine = activity.checkSelfPermission(Manifest.permission.ACCESS_FINE_LOCATION) ==
                    PackageManager.PERMISSION_GRANTED
                val coarse = activity.checkSelfPermission(Manifest.permission.ACCESS_COARSE_LOCATION) ==
                    PackageManager.PERMISSION_GRANTED
                if (!fine && (highAccuracy || !coarse)) {
                    fail("permission_denied", "Grant the requested location accuracy first")
                    return
                }
                val providers = manager.getProviders(true)
                val provider = when {
                    highAccuracy && LocationManager.GPS_PROVIDER in providers -> LocationManager.GPS_PROVIDER
                    LocationManager.NETWORK_PROVIDER in providers -> LocationManager.NETWORK_PROVIDER
                    fine && LocationManager.GPS_PROVIDER in providers -> LocationManager.GPS_PROVIDER
                    else -> {
                        fail("location_unavailable", "No suitable location provider is enabled")
                        return
                    }
                }
                if (once) {
                    val last = manager.getLastKnownLocation(provider)
                    if (last != null && System.currentTimeMillis() - last.time in 0L until 30_000L) {
                        onLocationChanged(last)
                        return
                    }
                }
                activity.application.registerActivityLifecycleCallbacks(this)
                manager.requestLocationUpdates(provider, if (once) 0L else 1000L, 0f, this, Looper.getMainLooper())
            } catch (error: SecurityException) {
                fail("permission_denied", error.message ?: "Location permission denied")
            } catch (error: RuntimeException) {
                fail("location_unavailable", error.message ?: "Cannot start location")
            }
        }

        fun stop() {
            if (stopped) return
            stopped = true
            if (pending === this) pending = null
            activity.application.unregisterActivityLifecycleCallbacks(this)
            try {
                manager.removeUpdates(this)
            } catch (_: SecurityException) {
                // Permission may have been revoked during an active request.
            }
        }

        private fun fail(code: String, message: String) {
            if (stopped) return
            stop()
            failure(NativeChannelException(code, message))
        }

        override fun onLocationChanged(location: Location) {
            if (stopped) return
            if (once) stop()
            success(LocationFix(location.latitude, location.longitude, location.accuracy.toDouble(),
                location.altitude, location.time))
        }

        override fun onProviderDisabled(provider: String) =
            fail("provider_disabled", "Location provider was disabled")
        override fun onProviderEnabled(provider: String) = Unit
        @Deprecated("Deprecated by Android")
        override fun onStatusChanged(provider: String?, status: Int, extras: Bundle?) = Unit

        override fun onActivityStopped(owner: Activity) {
            if (owner === activity) fail("background", "Location requires a foreground activity")
        }
        override fun onActivityDestroyed(owner: Activity) = onActivityStopped(owner)
        override fun onActivityCreated(owner: Activity, state: Bundle?) = Unit
        override fun onActivityStarted(owner: Activity) = Unit
        override fun onActivityResumed(owner: Activity) = Unit
        override fun onActivityPaused(owner: Activity) = Unit
        override fun onActivitySaveInstanceState(owner: Activity, state: Bundle) = Unit
    }
}
