#!/usr/bin/env bash
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

PY=""
if command -v python3 >/dev/null 2>&1; then PY="python3";
elif command -v python >/dev/null 2>&1; then PY="python";
fi

if [[ -z "$PY" ]]; then
  echo "[GoOS Portable] Python 3.10+ was not found."
  echo "Install Python and try again."
  if command -v xdg-open >/dev/null 2>&1; then xdg-open "$ROOT" >/dev/null 2>&1 || true; fi
  exit 1
fi

exec "$PY" "$ROOT/goos/launcher.py" "$@"
