package com.dotnative.plugins

import android.app.Activity
import android.content.Context
import android.util.Base64

/**
 * Implements the generated `PreferencesApi` (see DotNative.Preferences.Contracts.g.kt, generated from
 * PreferencesContract.cs). Each value is stored as the Base64 of its plugin codec bytes in a
 * per-application SharedPreferences file, so the type of a stored value is recoverable.
 */
class PreferencesPlugin(private val activity: Activity) : PreferencesApi {
    init {
        PreferencesApiChannel.register(this)
    }

    private fun preferences(applicationId: String?): android.content.SharedPreferences {
        val app = applicationId?.takeIf { it.isNotEmpty() } ?: activity.packageName
        if (!app.matches(Regex("[A-Za-z0-9_.-]{1,128}"))) {
            throw NativeChannelException("invalid_arguments", "Invalid preference namespace")
        }
        return activity.getSharedPreferences("dotnative.preferences.$app", Context.MODE_PRIVATE)
    }

    private fun checked(key: String): String {
        if (key.isBlank() || key.length > 1024 || key.contains('\u0000')) {
            throw NativeChannelException("invalid_arguments", "Invalid preference key")
        }
        return key
    }

    private fun load(key: String, applicationId: String?): Any? {
        val encoded = preferences(applicationId).getString(checked(key), null) ?: return null
        return try {
            PluginCodec.decode(Base64.decode(encoded, Base64.NO_WRAP))
        } catch (_: Exception) {
            throw NativeChannelException("invalid_value", "Invalid preference value")
        }
    }

    private fun mismatch(): Nothing =
        throw PreferenceTypeMismatchException("Preference type mismatch")

    override fun getString(key: String, applicationId: String?): String? =
        when (val value = load(key, applicationId)) {
            null -> null
            is String -> value
            else -> mismatch()
        }

    override fun getBool(key: String, applicationId: String?): Boolean? =
        when (val value = load(key, applicationId)) {
            null -> null
            is Boolean -> value
            else -> mismatch()
        }

    override fun getInteger(key: String, applicationId: String?): Long? =
        when (val value = load(key, applicationId)) {
            null -> null
            is Long -> value
            else -> mismatch()
        }

    override fun getDouble(key: String, applicationId: String?): Double? =
        when (val value = load(key, applicationId)) {
            null -> null
            is Double -> value
            else -> mismatch()
        }

    override fun getStringList(key: String, applicationId: String?): List<String>? =
        when (val value = load(key, applicationId)) {
            null -> null
            is List<*> -> value.map { it as? String ?: mismatch() }
            else -> mismatch()
        }

    override fun contains(key: String, applicationId: String?): Boolean =
        preferences(applicationId).contains(checked(key))

    private fun edit(
        result: NativeResult<Unit>,
        applicationId: String?,
        change: (android.content.SharedPreferences.Editor) -> Unit,
    ) {
        try {
            val editor = preferences(applicationId).edit()
            change(editor)
            if (editor.commit()) result.success(Unit)
            else result.failure(NativeChannelException("preferences_failed", "Could not persist preferences"))
        } catch (error: NativeChannelException) {
            result.failure(error)
        } catch (error: IllegalArgumentException) {
            result.failure(NativeChannelException("invalid_value", "Preference exceeds size limit"))
        }
    }

    private fun put(key: String, value: Any): (android.content.SharedPreferences.Editor) -> Unit {
        val name = checked(key)
        return { it.putString(name, Base64.encodeToString(PluginCodec.encode(value), Base64.NO_WRAP)) }
    }

    override fun setString(key: String, value: String, applicationId: String?, result: NativeResult<Unit>) =
        edit(result, applicationId) { put(key, value)(it) }

    override fun setBool(key: String, value: Boolean, applicationId: String?, result: NativeResult<Unit>) =
        edit(result, applicationId) { put(key, value)(it) }

    override fun setInteger(key: String, value: Long, applicationId: String?, result: NativeResult<Unit>) =
        edit(result, applicationId) { put(key, value)(it) }

    override fun setDouble(key: String, value: Double, applicationId: String?, result: NativeResult<Unit>) =
        edit(result, applicationId) {
            if (!value.isFinite()) throw NativeChannelException("invalid_value", "Unsupported preference type")
            put(key, value)(it)
        }

    override fun setStringList(key: String, value: List<String>, applicationId: String?, result: NativeResult<Unit>) =
        edit(result, applicationId) { put(key, value)(it) }

    override fun remove(key: String, applicationId: String?, result: NativeResult<Unit>) =
        edit(result, applicationId) { it.remove(checked(key)) }

    override fun clear(applicationId: String?, result: NativeResult<Unit>) =
        edit(result, applicationId) { it.clear() }
}
