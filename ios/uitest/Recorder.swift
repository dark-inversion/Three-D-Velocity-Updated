// Records what a Mac without a screen or sound card plays, through BlackHole, a pretend sound card:
//   swiftc Recorder.swift -o recorder && ./recorder sound.wav &     then make a file called stop-recording to end it.
import AVFoundation
import CoreAudio

func address(_ s: AudioObjectPropertySelector) -> AudioObjectPropertyAddress {
	AudioObjectPropertyAddress(mSelector: s, mScope: kAudioObjectPropertyScopeGlobal, mElement: kAudioObjectPropertyElementMain)
}

let system = AudioObjectID(kAudioObjectSystemObject)
var devices = address(kAudioHardwarePropertyDevices)
var size: UInt32 = 0
AudioObjectGetPropertyDataSize(system, &devices, 0, nil, &size)
var ids = [AudioDeviceID](repeating: 0, count: Int(size) / MemoryLayout<AudioDeviceID>.size)
AudioObjectGetPropertyData(system, &devices, 0, nil, &size, &ids)
var found = false
for var id in ids {
	var name: Unmanaged<CFString>?
	var nameSize = UInt32(MemoryLayout<Unmanaged<CFString>?>.size)
	var a = address(kAudioObjectPropertyName)
	AudioObjectGetPropertyData(id, &a, 0, nil, &nameSize, &name)
	let text = (name?.takeRetainedValue() as String?) ?? "?"
	print("Sound device:", id, text)
	if text.contains("BlackHole") {
		found = true
		for s in [kAudioHardwarePropertyDefaultOutputDevice, kAudioHardwarePropertyDefaultInputDevice, kAudioHardwarePropertyDefaultSystemOutputDevice] {
			var d = address(s)
			print("Made the default:", AudioObjectSetPropertyData(system, &d, 0, nil, UInt32(MemoryLayout<AudioDeviceID>.size), &id))
		}
	}
}
guard found else { print("No BlackHole."); exit(1) }
print("Microphone permission:", AVCaptureDevice.authorizationStatus(for: .audio).rawValue) // 3 is given
let recorder = try AVAudioRecorder(url: URL(fileURLWithPath: CommandLine.arguments[1]), settings: [
	AVFormatIDKey: kAudioFormatLinearPCM, AVSampleRateKey: 44100, AVNumberOfChannelsKey: 2, AVLinearPCMBitDepthKey: 16])
print("Recording:", recorder.record())
fflush(stdout)
let end = Date().addingTimeInterval(1200)
while Date() < end && !FileManager.default.fileExists(atPath: "stop-recording") {
	RunLoop.current.run(until: Date().addingTimeInterval(0.2))
}
recorder.stop()
