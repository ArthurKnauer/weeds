// Prints macOS's thermal state (nominal, fair, serious, critical) and
// whether Low Power Mode is on, for tools/metal_bench.sh.
// Run: xcrun swift tools/thermal_state.swift
import Foundation

let names = ["nominal", "fair", "serious", "critical"]
let info = ProcessInfo.processInfo
print(names[info.thermalState.rawValue], info.isLowPowerModeEnabled ? "lowpower" : "normalpower")
