#!/usr/bin/env bash
# Assemble a GoTon distribution directory.
# Usage: ./tools/make-dist.sh [output_dir]
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
OUT="${1:-$ROOT/dist}"
VERSION="$(cat "$ROOT/VERSION")"

echo "==> Building GoTon $VERSION dist at $OUT"
rm -rf "$OUT"
mkdir -p "$OUT"/{bin,lib64,wine,share/dxvk,share/vkd3d-proton,docs}

# Core launcher
cp "$ROOT/src/goton" "$OUT/goton"
cp "$ROOT/src/goton-env.sh" "$OUT/goton-env.sh"
cp "$ROOT/src/compatibilitytool.vdf" "$OUT/compatibilitytool.vdf"
cp "$ROOT/src/toolmanifest.vdf" "$OUT/toolmanifest.vdf"
cp "$ROOT/VERSION" "$OUT/version"
cp "$ROOT/README.md" "$OUT/docs/README.md"
cp "$ROOT/src/config/goton.conf" "$OUT/goton.conf.default"

chmod +x "$OUT/goton"

# Bundle system wine references (optional copy if present)
# In a full build, Wine/DXVK/VKD3D artifacts are placed into build/cache/
CACHE="$ROOT/build/cache"
if [[ -d "$CACHE/wine" ]]; then
  echo "==> Bundling Wine from cache"
  cp -a "$CACHE/wine/." "$OUT/"
fi
if [[ -d "$CACHE/dxvk" ]]; then
  echo "==> Bundling DXVK from cache"
  cp -a "$CACHE/dxvk/." "$OUT/share/dxvk/"
fi
if [[ -d "$CACHE/vkd3d-proton" ]]; then
  echo "==> Bundling VKD3D-Proton from cache"
  cp -a "$CACHE/vkd3d-proton/." "$OUT/share/vkd3d-proton/"
fi

# Metadata
cat > "$OUT/build-info.txt" <<EOF
GoTon $VERSION
Built: $(date -u +"%Y-%m-%dT%H:%M:%SZ")
Builder: GoSo Softwares
Host: $(uname -srmo 2>/dev/null || echo unknown)
EOF

echo "==> GoTon $VERSION dist ready: $OUT"
echo "    Install: copy dist/ to ~/.steam/steam/compatibilitytools.d/GoTon-$VERSION/"
