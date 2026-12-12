# Qwentex Mobile 2.2 build status

- Android 2.1 source was adapted to target both `net10.0-android` and `net10.0-ios`.
- iOS source path uses LLamaSharp 0.30.0 patched at build preparation time to resolve P/Invoke against an embedded `llama.framework`.
- The Mac-side native builder pins llama.cpp to the matching revision and enables Metal + MTMD.
- The shared inference engine requests Metal acceleration on iOS and streams output tokens to the chat UI.
- `BUILD-IPA.ps1` prepares the LLamaSharp source, optionally builds/retrieves the native framework over SSH, and runs `dotnet publish` through a Pair-to-Mac host.

Not yet verified in this environment: NuGet/source restore, the Mac native build, IPA compilation/signing, or real-device inference. A Mac with Xcode and a valid signing setup remains required.
