package com.dotnative.plugins

import android.app.Activity
import android.hardware.Sensor
import android.hardware.SensorEvent
import android.hardware.SensorEventListener
import android.hardware.SensorManager

class SensorsPlugin(activity: Activity) : SensorApi {
    private val manager = activity.getSystemService(SensorManager::class.java)

    init {
        SensorApiChannel.register(this)
    }

    override fun watch(gyroscope: Boolean, sink: NativeStreamSink<SensorSample>): NativeCancellable {
        val type = if (gyroscope) Sensor.TYPE_GYROSCOPE else Sensor.TYPE_ACCELEROMETER
        val sensor = manager?.getDefaultSensor(type)
            ?: throw NativeChannelException("sensor_unavailable", "Requested sensor is not available")
        val listener = object : SensorEventListener {
            override fun onSensorChanged(event: SensorEvent) {
                val v = event.values
                sink.success(SensorSample(v[0].toDouble(), v[1].toDouble(), v[2].toDouble(),
                    event.timestamp / 1_000_000L))
            }

            override fun onAccuracyChanged(sensor: Sensor?, accuracy: Int) = Unit
        }
        if (!manager.registerListener(listener, sensor, SensorManager.SENSOR_DELAY_NORMAL, NativeChannels.main)) {
            throw NativeChannelException("sensor_unavailable", "Cannot start the requested sensor")
        }
        return NativeCancellable { manager.unregisterListener(listener) }
    }
}
