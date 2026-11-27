#!/bin/zsh
# Generates the app icon from app/src/assets/app-icon.svg (app/src-tauri/icons/*, committed to the repo). Only needed after the icon changes.
# Renders the SVG to a 1024×1024 PNG with headless Chrome: 100px transparent margin plus a shadow (the macOS icon template size), then hands it to tauri icon.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
CHROME="/Applications/Google Chrome.app/Contents/MacOS/Google Chrome"
[[ -x "$CHROME" ]] || { echo "!! Google Chrome is needed to render the SVG" >&2; exit 1; }

tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
cp "$ROOT/app/src/assets/app-icon.svg" "$tmp/icon.svg"
cat > "$tmp/icon.html" <<'HTML'
<!doctype html><html><body style="margin:0;background:transparent">
<img src="icon.svg" style="position:absolute;left:100px;top:100px;width:824px;height:824px;filter:drop-shadow(0 10px 12px rgb(0 0 0/.35))">
</body></html>
HTML
"$CHROME" --headless=new --disable-gpu --hide-scrollbars --force-device-scale-factor=1 \
  --default-background-color=00000000 --window-size=1024,1024 --user-data-dir="$tmp/profile" \
  --screenshot="$tmp/icon1024.png" "file://$tmp/icon.html" >/dev/null 2>&1
[[ "$(sips -g pixelWidth "$tmp/icon1024.png" | awk '/pixelWidth/{print $2}')" == 1024 ]] || { echo "!! The rendered size is wrong" >&2; exit 1; }

ICONS="$ROOT/app/src-tauri/icons"
(cd "$ROOT/app" && pnpm tauri icon "$tmp/icon1024.png" -o "$ICONS" >/dev/null 2>&1)
rm -rf "$ICONS/ios" "$ICONS/android"   # macOS only
echo "Icons updated: $ICONS"
