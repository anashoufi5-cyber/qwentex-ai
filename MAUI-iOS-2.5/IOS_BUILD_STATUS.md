# iOS build status

- [x] Multi-target MAUI project definition for net10.0-android and net10.0-ios.
- [x] iOS entry point, AppDelegate and Info.plist.
- [x] Token streaming in the shared chat UI.
- [x] iOS Metal inference parameters and MTMD GPU path are configured in the managed engine.
- [x] PowerShell IPA publish script included.
- [x] Mac-side script included to build the matching llama.cpp Metal + MTMD XCFramework.
- [ ] LLamaSharp source download/patch verified by running PREPARE-IOS.ps1 on Windows.
- [ ] llama.xcframework built with Xcode on a Mac.
- [ ] IPA compiled and signed on a paired Mac.
- [ ] App installed and tested on a real iPhone.

This archive does not contain the iOS native framework or multi-gigabyte model weights. Those must be built/downloaded on the target systems.
