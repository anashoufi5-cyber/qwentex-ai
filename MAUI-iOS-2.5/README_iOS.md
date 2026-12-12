# Qwentex Mobile 2.2 — iPhone / iOS MAUI project

This is the iOS port of the Qwentex 2.1 on-device app. It keeps the MAUI chat screen and the Qwen2.5-VL 3B model downloader. Once the two model files are installed, the design goal is fully on-device chat and image understanding with no PC, Ollama, Termux, or LAN server.

## Faster iPhone inference

- iOS native backend is built from `llama.cpp` with **Metal enabled** and MTMD enabled for vision.
- The iOS build offloads transformer layers to Metal (`GpuLayerCount=99`) and requests GPU use for the vision encoder.
- Flash Attention is requested for iOS.
- Chat answers are streamed token-by-token into the UI instead of appearing only after the whole response has completed.
- The context is capped at 2,048 tokens and answers at 160 new tokens as a speed/memory trade-off.

Actual speed depends on the iPhone generation and available RAM. The first model load is slower than later turns. The Q4 model plus vision projector still need about 3.27 GB of storage.

## Important: Windows + Mac requirement

PowerShell can orchestrate the build, but **Windows alone cannot compile or sign an iPhone IPA**. Apple requires Xcode on macOS for the native iOS toolchain, framework build, archive and signing. You need either:

- a Mac paired in Visual Studio's **Tools → iOS → Pair to Mac**, or
- access to a remote Mac with Xcode and SSH enabled.

The `BUILD-IPA.ps1` script can optionally build the native iOS framework on a remote Mac if you pass `-MacSshTarget user@mac-host`. It then runs `dotnet publish` from Windows, using the Mac build host parameters if supplied. If you already have Pair to Mac configured in Visual Studio, you can try it without the host parameters.

## Prerequisites

Windows PC:
- Visual Studio 2026 with `.NET Multi-platform App UI development` workload.
- .NET 10 SDK and iOS workload tooling.
- OpenSSH client (only needed for the automatic remote framework build).
- An Apple signing identity and provisioning profile accessible to the Mac/Xcode host for device installation.

Mac build host:
- macOS with Xcode selected (`xcode-select -p` succeeds).
- Xcode command-line tools, CMake, Git.
- Apple signing identity / provisioning configured in Xcode for an installable IPA.

## Build with PowerShell

1. Extract the ZIP.
2. Open PowerShell in the extracted `QwentexMobile_iOS_2.2` folder.
3. If you have a Mac with SSH, run (replace the example address and Mac account username):

```powershell
.\BUILD-IPA.ps1 -MacSshTarget "youruser@your-mac-address" -MacBuildHost "your-mac-address" -MacBuildUser "youruser" -MacBuildPassword "YOUR_MAC_PASSWORD"
```

If the native framework has already been built and copied into `Platforms\iOS\native\llama.xcframework`, pass your Pair-to-Mac details and run:

```powershell
.\BUILD-IPA.ps1 -MacBuildHost "your-mac-address" -MacBuildUser "youruser" -MacBuildPassword "YOUR_MAC_PASSWORD"
```

If your Apple signing settings are not the defaults, set them:

```powershell
$env:QWENTEX_IOS_CODESIGN_KEY = "Apple Development: Your Name (TEAMID)"
$env:QWENTEX_IOS_PROVISIONING_PROFILE = "Your provisioning profile name or UUID"
.\BUILD-IPA.ps1
```

The script prepares the patched LLamaSharp 0.30.0 source, optionally builds / retrieves the iOS native framework over SSH, publishes `net10.0-ios` for `ios-arm64` through the Mac build host, and copies the newest IPA to your Desktop as `Qwentex-iOS-2.2.ipa`. It also passes the Visual Studio 2026 Pair-to-Mac remote SDK path and port.

## Native runtime integration

- Android continues to use the NuGet `LLamaSharp.Backend.Cpu.Android` backend.
- iOS compiles a patched LLamaSharp 0.30.0 source project. Its P/Invoke resolver maps `llama`, `mtmd`, `ggml`, and `ggml-base` to the embedded `llama.framework` binary.
- `Platforms/iOS/build-native.sh` pins llama.cpp to commit `815a2a5915f22ce6a760c676389c5dfe8535c08f`, builds `ios-device`, and generates `llama.xcframework` with Metal and MTMD.
- The model weights are not embedded in the IPA. Qwentex downloads the 1.93 GB Qwen Q4 model and 1.34 GB vision projector into app-private storage on first setup, then can run offline.

## Testing status and limitations

This ZIP has been assembled and statically inspected. **It has not been compiled with Xcode or tested on an iPhone in this environment.** A full iOS native build and signing step must be completed on a Mac before an IPA can be considered successful. The iOS voice-input button currently displays a not-yet-enabled notice; text-to-speech and photo picking use MAUI APIs.

The PowerShell build is an automation wrapper, not a Mac replacement. Do not upload the IPA as a release until you have installed it on a real iPhone and verified model loading, text generation, and image understanding.

## Model and licenses

Model: https://huggingface.co/ggml-org/Qwen2.5-VL-3B-Instruct-GGUF
LLamaSharp: MIT license. llama.cpp: MIT license. Model card/license should be retained when distributing model weights. This project downloads model files from Hugging Face and does not bundle them in the source ZIP.
