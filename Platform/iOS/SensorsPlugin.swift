import CoreMotion
import Foundation

@MainActor final class SensorsPlugin: SensorApi {
    static func register() { SensorApiChannel.register(SensorsPlugin()) }

    func watch(gyroscope: Bool, sink: NativeStreamSink<SensorSample>) throws
        -> NativeStreamCancellation
    {
        let motion = CMMotionManager()
        guard gyroscope ? motion.isGyroAvailable : motion.isAccelerometerAvailable else {
            throw ChannelFailure("sensor_unavailable", "Requested sensor is not available")
        }
        if gyroscope {
            motion.gyroUpdateInterval = 0.1
            motion.startGyroUpdates(to: .main) { data, error in
                Task { @MainActor in
                    if let error {
                        sink.failure(ChannelFailure("sensor_failed", error.localizedDescription))
                        return
                    }
                    guard let data else { return }
                    let v = data.rotationRate
                    sink.success(
                        SensorSample(
                            x: v.x, y: v.y, z: v.z,
                            monotonicMilliseconds: Int64(data.timestamp * 1000)))
                }
            }
            return NativeStreamCancellation { motion.stopGyroUpdates() }
        }
        motion.accelerometerUpdateInterval = 0.1
        motion.startAccelerometerUpdates(to: .main) { data, error in
            Task { @MainActor in
                if let error {
                    sink.failure(ChannelFailure("sensor_failed", error.localizedDescription))
                    return
                }
                guard let data else { return }
                let v = data.acceleration
                sink.success(
                    SensorSample(
                        x: v.x * 9.80665, y: v.y * 9.80665, z: v.z * 9.80665,
                        monotonicMilliseconds: Int64(data.timestamp * 1000)))
            }
        }
        return NativeStreamCancellation { motion.stopAccelerometerUpdates() }
    }
}
