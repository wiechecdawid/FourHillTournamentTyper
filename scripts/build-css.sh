#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
ARCH="$(uname -m)"
if [ "$ARCH" = "aarch64" ]; then
  TW_BIN="tailwindcss-linux-arm64"
else
  TW_BIN="tailwindcss-linux-x64"
fi

TW_PATH="/tmp/${TW_BIN}"
if [ ! -x "$TW_PATH" ]; then
  curl -fsSL "https://github.com/tailwindlabs/tailwindcss/releases/latest/download/${TW_BIN}" -o "$TW_PATH"
  chmod +x "$TW_PATH"
fi

"$TW_PATH" -i "$ROOT_DIR/frontend/input.css" -o "$ROOT_DIR/src/FourHillTyper/wwwroot/css/app.css" --minify
echo "Built $ROOT_DIR/src/FourHillTyper/wwwroot/css/app.css"
