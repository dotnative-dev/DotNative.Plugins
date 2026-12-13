package com.dotnative.plugins

import android.app.Activity
import android.app.AlertDialog
import android.app.Dialog
import android.content.Context
import android.content.res.Configuration
import android.view.ContextThemeWrapper
import android.widget.LinearLayout
import android.widget.NumberPicker
import java.text.DateFormatSymbols
import java.util.Locale

/**
 * Implements the generated [WheelTimePickerApi] (DotNative.WheelTimePicker.Contracts.g.kt, generated from
 * WheelTimePickerContract.cs). Requests arrive on the main looper; cancelling the C# token runs
 * the [NativeResult.onCancel] hook, which dismisses the dialog.
 */
class DotNativeWheelTimePickerPlugin(private val activity: Activity) : WheelTimePickerApi {
    private var active: Dialog? = null

    init {
        WheelTimePickerApiChannel.register(this)
        val contract = WheelTimePickerApiChannel.contract
        NativeChannels.channel(contract.name, contract.version).onReset = { active?.dismiss() }
    }

    override fun show(
        initialTime: String,
        minuteInterval: Int,
        is24Hour: Boolean,
        locale: String?,
        title: String,
        confirmText: String,
        cancelText: String,
        looping: Boolean,
        result: NativeResult<String?>,
    ) {
        val initial = initialTime.split(":")
        val hour = initial.getOrNull(0)?.toIntOrNull()
        val minute = initial.getOrNull(1)?.toIntOrNull()
        if (
            initial.size != 2 ||
                hour == null ||
                minute == null ||
                hour !in 0..23 ||
                minute !in 0..59 ||
                minuteInterval !in 1..30 ||
                60 % minuteInterval != 0 ||
                minute % minuteInterval != 0
        ) {
            result.failure(NativeChannelException("invalid_arguments", "Expected valid time picker options"))
            return
        }
        val tag =
            try {
                locale?.let { Locale.forLanguageTag(it) }
            } catch (_: Exception) {
                result.failure(NativeChannelException("invalid_arguments", "Expected a valid locale tag"))
                return
            }
        if (active != null || activity.isFinishing || activity.isDestroyed) {
            result.failure(
                NativeChannelException(
                    "picker_unavailable",
                    "A picker is already open or the activity is unavailable",
                ),
            )
            return
        }
        var finished = false
        fun finish(value: String?) {
            if (!finished) {
                finished = true
                active = null
                result.success(value)
            }
        }
        val context = ContextThemeWrapper(activity, android.R.style.Theme_Holo_Light_Dialog)
        if (tag != null) {
            context.applyOverrideConfiguration(
                Configuration(activity.resources.configuration).apply { setLocale(tag) },
            )
        }
        val wheels =
            TimeWheels(
                context,
                hour,
                minute,
                minuteInterval,
                is24Hour,
                tag ?: context.resources.configuration.locales[0],
                looping,
            )
        val dialog =
            AlertDialog.Builder(context)
                .setTitle(title)
                .setView(wheels)
                .setPositiveButton(confirmText) { _, _ -> finish(wheels.time()) }
                .setNegativeButton(cancelText) { _, _ -> finish(null) }
                .create()
        dialog.setOnCancelListener { finish(null) }
        dialog.setOnDismissListener { finish(null) }
        result.onCancel { dialog.dismiss() }
        active = dialog
        dialog.show()
    }

    override fun cancel(result: NativeResult<Unit>) {
        active?.dismiss()
        result.success(Unit)
    }
}

private class TimeWheels(
    context: Context,
    hour: Int,
    minute: Int,
    private val interval: Int,
    private val is24Hour: Boolean,
    private val locale: Locale,
    private val looping: Boolean,
) : LinearLayout(context) {
    private var hourIndex = if (is24Hour) hour else (hour + 11) % 12
    private var minuteIndex = minute / interval
    private var periodIndex = if (hour >= 12) 1 else 0
    private val hours = NumberPicker(context)
    private val minutes = NumberPicker(context)
    private val period = if (is24Hour) null else NumberPicker(context)

    init {
        orientation = HORIZONTAL
        val padding = (16 * resources.displayMetrics.density).toInt()
        setPadding(padding, 0, padding, 0)
        val hourLabels =
            if (is24Hour) (0..23).map { "%02d".format(Locale.ROOT, it) }
            else (1..12).map { "%02d".format(Locale.ROOT, it) }
        val minuteLabels = (0 until 60 step interval).map { "%02d".format(Locale.ROOT, it) }
        addWheel(hours, hourLabels, hourIndex) { hourIndex = it }
        addWheel(minutes, minuteLabels, minuteIndex) { minuteIndex = it }
        val periodNames = DateFormatSymbols(locale).amPmStrings
        val morning = periodNames.getOrNull(0)?.takeIf { it.isNotBlank() } ?: "AM"
        val evening = periodNames.getOrNull(1)?.takeIf { it.isNotBlank() } ?: "PM"
        period?.let {
            addWheel(it, listOf(morning, evening), periodIndex) { index -> periodIndex = index }
        }
    }

    private fun addWheel(
        picker: NumberPicker,
        labels: List<String>,
        value: Int,
        changed: (Int) -> Unit,
    ) {
        picker.descendantFocusability = NumberPicker.FOCUS_BLOCK_DESCENDANTS
        picker.displayedValues = null
        picker.minValue = 0
        picker.maxValue = labels.size - 1
        picker.displayedValues = labels.toTypedArray()
        picker.value = value
        picker.wrapSelectorWheel = looping
        picker.setOnValueChangedListener { _, _, next -> changed(next) }
        addView(picker, LayoutParams(0, LayoutParams.WRAP_CONTENT, 1f))
    }

    fun time(): String {
        val minute = minuteIndex * interval
        val hour =
            if (is24Hour) hourIndex
            else {
                val base = (hourIndex + 1) % 12
                if (periodIndex == 1) base + 12 else base
            }
        return String.format(Locale.ROOT, "%02d:%02d", hour, minute)
    }
}
