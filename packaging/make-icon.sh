#!/bin/zsh
# 从 app/src/assets/app-icon.svg 生成程序图标（app/src-tauri/icons/*，提交进仓库）。只有改了图标才需要跑。
# 用 Chrome 无头模式把 SVG 画成 1024×1024 PNG：四周留 100px 透明边并加阴影（macOS 图标模板的尺寸），再交给 tauri icon。
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
CHROME="/Applications/Google Chrome.app/Contents/MacOS/Google Chrome"
[[ -x "$CHROME" ]] || { echo "!! 需要 Google Chrome 来渲染 SVG" >&2; exit 1; }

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
[[ "$(sips -g pixelWidth "$tmp/icon1024.png" | awk '/pixelWidth/{print $2}')" == 1024 ]] || { echo "!! 渲染出来的尺寸不对" >&2; exit 1; }

ICONS="$ROOT/app/src-tauri/icons"
(cd "$ROOT/app" && pnpm tauri icon "$tmp/icon1024.png" -o "$ICONS" >/dev/null 2>&1)
rm -rf "$ICONS/ios" "$ICONS/android"   # 只要 macOS 的
echo "图标已更新：$ICONS"
