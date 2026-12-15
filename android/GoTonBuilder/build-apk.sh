#!/usr/bin/env bash
# Build GoTon Android APK
# Usage: ./build-apk.sh [docker|native]
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
MODE="${1:-docker}"

log() { echo "[goton-apk] $*"; }

build_native() {
  command -v gradle >/dev/null 2>&1 || { echo "Gradle not found. Install Gradle or use docker mode." >&2; exit 1; }
  cd "$ROOT"
  log "Building debug APK (native gradle)"
  gradle assembleDebug
  log "APK: $ROOT/app/build/outputs/apk/debug/app-debug.apk"
}

build_docker() {
  command -v docker >/dev/null 2>&1 || { echo "Docker is required." >&2; exit 1; }
  local image="goso/goton-android-builder:1.0.5"
  log "Building Docker image $image (this may take a while the first time)"
  docker build -t "$image" -f "$ROOT/Dockerfile.build" "$ROOT"
  log "Building APK in container"
  docker run --rm -v "$ROOT:/app" -w /app "$image" gradle assembleDebug
  log "APK: $ROOT/app/build/outputs/apk/debug/app-debug.apk"
}

case "$MODE" in
  native) build_native ;;
  docker) build_docker ;;
  *) echo "Usage: $0 [docker|native]" >&2; exit 2 ;;
esac
