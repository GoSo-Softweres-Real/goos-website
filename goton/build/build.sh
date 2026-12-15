#!/usr/bin/env bash
# GoTon build orchestrator
# Usage: ./build/build.sh [docker|native]
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
MODE="${1:-docker}"
VERSION="$(cat "$ROOT/VERSION")"

log() { echo "[goton-build] $*"; }

build_native() {
  log "Native build: assembling GoTon $VERSION dist (uses system Wine at runtime)"
  bash "$ROOT/tools/make-dist.sh" "$ROOT/dist"
  log "Done. Dist: $ROOT/dist"
}

build_docker() {
  command -v docker >/dev/null 2>&1 || { echo "Docker is required for docker build." >&2; exit 1; }
  local image="goso/goton-builder:$VERSION"
  log "Building Docker image $image"
  docker build -t "$image" -f "$ROOT/build/Dockerfile" "$ROOT"
  log "Assembling dist inside container"
  mkdir -p "$ROOT/dist"
  docker run --rm -v "$ROOT:/work" -w /work "$image" bash /work/tools/make-dist.sh /work/dist
  log "Done. Dist: $ROOT/dist"
}

case "$MODE" in
  native) build_native ;;
  docker) build_docker ;;
  *)
    echo "Usage: $0 [docker|native]" >&2
    exit 2
    ;;
esac
