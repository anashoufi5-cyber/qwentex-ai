#!/usr/bin/env bash
set -euo pipefail

# Run on a Mac with Xcode command-line tools, CMake and Git installed.
# Produces a Metal-enabled iOS device XCFramework that includes MTMD (vision).
ROOT_DIR="$(cd "$(dirname "$0")/../.." && pwd)"
WORK_DIR="${HOME}/qwentex-build/llama.cpp"
LLAMA_COMMIT="815a2a5915f22ce6a760c676389c5dfe8535c08f"

if ! xcode-select -p >/dev/null 2>&1; then
  echo "ERROR: Xcode is not installed or selected. Install Xcode and run xcode-select -s /Applications/Xcode.app/Contents/Developer."
  exit 1
fi
command -v cmake >/dev/null || { echo "ERROR: CMake is required."; exit 1; }
command -v git >/dev/null || { echo "ERROR: Git is required."; exit 1; }

mkdir -p "$(dirname "$WORK_DIR")"
if [ ! -d "$WORK_DIR/.git" ]; then
  git clone https://github.com/ggml-org/llama.cpp.git "$WORK_DIR"
fi
git -C "$WORK_DIR" fetch --depth 1 origin "$LLAMA_COMMIT"
git -C "$WORK_DIR" checkout --detach "$LLAMA_COMMIT"
git -C "$WORK_DIR" submodule update --init --recursive

cd "$WORK_DIR"
# At this pinned revision the script builds GGML Metal and the MTMD image encoder
# into the llama.framework for iOS device (arm64).
./build-xcframework.sh ios-device

DEST="$ROOT_DIR/Platforms/iOS/native"
mkdir -p "$DEST"
rm -rf "$DEST/llama.xcframework"
cp -R "$WORK_DIR/build-apple/llama.xcframework" "$DEST/llama.xcframework"

echo "Built: $DEST/llama.xcframework"
echo "This contains the iOS-device slice. Simulator builds are intentionally omitted."
