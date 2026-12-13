package com.dotnative.plugins

import android.app.Activity
import android.content.Intent
import android.net.Uri

/** Implements the generated [MapLauncherApi] (DotNative.MapLauncher.Contracts.g.kt, generated from MapLauncherContract.cs). */
class MapLauncherPlugin(private val activity: Activity) : MapLauncherApi {
    init {
        MapLauncherApiChannel.register(this)
    }

    override fun installed(result: NativeResult<List<String>>) {
        val maps = mutableListOf<String>()
        if (activity.packageManager.getLaunchIntentForPackage("com.google.android.apps.maps") != null)
            maps.add("google")
        result.success(maps)
    }

    override fun showMarker(
        map: String,
        latitude: Double,
        longitude: Double,
        title: String,
        result: NativeResult<Unit>
    ) {
        if (map != "google" || title.isBlank()) {
            result.failure(
                NativeChannelException("invalid_argument", "Google Maps marker coordinates and a title are required")
            )
            return
        }
        val label = Uri.encode(title)
        val intent =
            Intent(
                Intent.ACTION_VIEW,
                Uri.parse("geo:$latitude,$longitude?q=$latitude,$longitude($label)")
            ).apply { setPackage("com.google.android.apps.maps") }
        try {
            activity.startActivity(intent)
            result.success(Unit)
        } catch (error: Exception) {
            result.failure(
                NativeChannelException("map_unavailable", error.message ?: "Google Maps is not available")
            )
        }
    }
}
