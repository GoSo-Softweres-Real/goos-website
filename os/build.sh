#!/usr/bin/env bash
# GoOS ISO build script
# Usage: ./build.sh [docker|native]
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
MODE="${1:-docker}"
PROFILE="$ROOT/profile"
OUT="$ROOT/out"
WORK="$ROOT/work"

log() { echo "[goos-build] $*"; }

build_native() {
  command -v mkarchiso >/dev/null 2>&1 || { echo "mkarchiso (archiso) is required. Install with: sudo pacman -S archiso" >&2; exit 1; }
  log "Building GoOS ISO (native archiso)"
  mkdir -p "$OUT"
  sudo mkarchiso -v -w "$WORK" -o "$OUT" "$PROFILE"
  log "ISO output: $OUT"
}

build_docker() {
  command -v docker >/dev/null 2>&1 || { echo "Docker is required." >&2; exit 1; }
  local image="goso/goos-builder:latest"
  log "Building Docker image $image"
  docker build -t "$image" -f "$ROOT/docker/Dockerfile" "$ROOT"
  log "Running archiso build in container (privileged required for loop mounts)"
  mkdir -p "$OUT" "$WORK"
  docker run --rm --privileged \
    -v "$ROOT:/work" \
    -w /work \
    "$image" \
    bash -lc "mkarchiso -v -w /work/work -o /work/out /work/profile"
  log "ISO output: $OUT"
}

case "$MODE" in
  native) build_native ;;
  docker) build_docker ;;
  *) echo "Usage: $0 [docker|native]" >&2; exit 2 ;;
esac
