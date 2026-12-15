#!/usr/bin/env bash
# Package a GoTon runtime bundle for Android (to be copied to device).
# This creates a bundle directory structure that the GoTon Android app expects.
#
# Usage: ./build-runtime-bundle.sh
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO="$(cd "$ROOT/../.." && pwd)"
GOTON_DIST="$REPO/goton/dist"
OUT="$ROOT/runtime-bundle/goton-runtime-1.0.5"

echo "[goton-runtime] Building GoTon Android runtime bundle"
mkdir -p "$OUT"

# Include GoTon dist (launcher/config/metadata)
if [[ -d "$GOTON_DIST" ]]; then
  cp -a "$GOTON_DIST/." "$OUT/goton/"
else
  echo "[goton-runtime] WARNING: goton/dist not found. Run goton/build/build.sh first."
  mkdir -p "$OUT/goton"
  echo "1.0.5" > "$OUT/goton/version"
fi

# Runtime layout (placeholders for device-side components)
mkdir -p "$OUT/wine" "$OUT/box64" "$OUT/dxvk" "$OUT/vkd3d" "$OUT/config"

cat > "$OUT/config/runtime.json" <<'JSON'
{
  "name": "GoTon Android Runtime",
  "version": "1.0.5",
  "vendor": "GoSo Softwares",
  "arch": "arm64-v8a",
  "components": {
    "wine": "wine-android-arm64 (provide build)",
    "box64": "box64 (provide build)",
    "dxvk": "dxvk",
    "vkd3d": "vkd3d-proton"
  },
  "notes": "Copy this bundle to /sdcard/GoTon/runtime or the app's configured runtime path."
}
JSON

cat > "$OUT/README.txt" <<'TXT'
GoTon Android Runtime Bundle 1.0.5 (GoSo Softwares)

Copy this folder to your Android device at:
  /sdcard/GoTon/runtime  (or the path configured in the GoTon app)

This bundle must include arm64 builds of:
- wine/    (Wine build for Android)
- box64/   (Box64 emulator)
- dxvk/    (DXVK DLLs/package)
- vkd3d/   (VKD3D-Proton DLLs/package)

The GoTon app (APK) manages settings and launches games using this runtime.
TXT

echo "[goton-runtime] Bundle created: $OUT"
