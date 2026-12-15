#!/usr/bin/env bash
# Copy GoOS Portable to a USB mount point (non-bootable).
# Usage: ./setup-usb.sh /media/$USER/YOUR_USB
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SRC="$ROOT/GoOS-Portable"
TARGET="${1:-}"

if [[ -z "$TARGET" ]]; then
  echo "Usage: $0 /path/to/usb-mount" >&2
  exit 2
fi
if [[ ! -d "$TARGET" ]]; then
  echo "Target not found: $TARGET" >&2
  exit 1
fi

DEST="$TARGET/GoOS-Portable"
echo "[GoOS Portable] Copying to $DEST ..."

if [[ -d "$DEST" ]]; then
  echo "[GoOS Portable] Existing install found. Updating (preserving data/)..."
  mkdir -p "$DEST"
  # copy everything except data
  rsync -a --exclude 'data/' "$SRC/" "$DEST/" 2>/dev/null || {
    # fallback without rsync
    for item in "$SRC"/*; do
      base="$(basename "$item")"
      [[ "$base" == "data" ]] && continue
      cp -a "$item" "$DEST/"
    done
  }
else
  cp -a "$SRC" "$DEST"
fi

mkdir -p "$DEST/data/logs" "$DEST/data/profiles"
chmod +x "$DEST/GoOS-Portable.sh" "$DEST/goos/launcher.py" 2>/dev/null || true

echo ""
echo "[GoOS Portable] Done."
echo "USB: $DEST"
echo "Run: $DEST/GoOS-Portable.sh (Linux) or GoOS-Portable.bat (Windows)"
echo "NOTE: This is a portable (non-bootable) package. It does not modify boot sectors."
