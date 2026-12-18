package com.dotnative.plugins

import android.app.Activity
import android.app.DatePickerDialog
import android.app.Dialog
import java.util.Calendar
import java.util.GregorianCalendar

class DotNativeNativeDatePickerPlugin(private val activity: Activity) : DateDialogApi {
    private var activeNativeDatePicker: Dialog? = null

    init {
        DateDialogApiChannel.register(this)
        NativeChannels.channel(DateDialogApiChannel.contract.name).onReset = { activeNativeDatePicker?.dismiss() }
    }

    override fun show(minimumDate: String, maximumDate: String, initialDate: String,
                      title: String, confirmText: String, cancelText: String, result: NativeResult<String?>) {
        fun date(text: String): Calendar? {
            val parts = text.split("-")
            if (parts.size != 3) return null
            return try {
                GregorianCalendar().apply {
                    isLenient = false
                    clear()
                    set(parts[0].toInt(), parts[1].toInt() - 1, parts[2].toInt())
                    timeInMillis
                }
            } catch (_: Exception) {
                null
            }
        }
        val minimum = date(minimumDate)
        val maximum = date(maximumDate)
        val initial = date(initialDate)
        if (minimum == null || maximum == null || initial == null ||
            initial.before(minimum) || initial.after(maximum)) {
            throw NativeChannelException("invalid_arguments", "Expected valid date picker options")
        } else if (activeNativeDatePicker != null || activity.isFinishing || activity.isDestroyed) {
            throw NativeChannelException(
                "picker_unavailable",
                "A picker is already open or the activity is unavailable",
            )
        } else {
            var finished = false
            fun finish(value: String?) {
                if (!finished) {
                    finished = true
                    activeNativeDatePicker = null
                    result.success(value)
                }
            }
            val dialog =
                DatePickerDialog(
                    activity,
                    { _, year, month, day ->
                        finish(
                            String.format(
                                java.util.Locale.ROOT,
                                "%04d-%02d-%02d",
                                year,
                                month + 1,
                                day,
                            )
                        )
                    },
                    initial.get(Calendar.YEAR),
                    initial.get(Calendar.MONTH),
                    initial.get(Calendar.DAY_OF_MONTH),
                )
            dialog.setTitle(title)
            dialog.datePicker.minDate = minimum.timeInMillis
            dialog.datePicker.maxDate = maximum.timeInMillis
            dialog.setButton(Dialog.BUTTON_POSITIVE, confirmText, dialog)
            dialog.setButton(Dialog.BUTTON_NEGATIVE, cancelText) { _, _ -> finish(null) }
            dialog.setOnCancelListener { finish(null) }
            dialog.setOnDismissListener { finish(null) }
            activeNativeDatePicker = dialog
            result.onCancel { dialog.dismiss(); finish(null) }
            if (!finished) {
                try { dialog.show() }
                catch (error: Exception) {
                    activeNativeDatePicker = null
                    throw NativeChannelException("picker_unavailable", error.message ?: "Cannot present picker")
                }
            }
        }
    }

    override fun cancel(result: NativeResult<Unit>) {
        activeNativeDatePicker?.dismiss()
        result.success(Unit)
    }
}
