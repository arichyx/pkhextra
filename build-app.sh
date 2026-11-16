#!/bin/zsh
# 打包成 “PKHeX Mac.app”（自带 .NET 运行时，不需要另外安装 dotnet 就能运行）
# 用法：./build-app.sh            → 生成到 ./dist/PKHeX Mac.app
#       ./build-app.sh --install  → 同时复制到 /Applications（不可写时放 ~/Applications）
set -euo pipefail

ROOT="$(cd "$(dirname "$0")" && pwd)"
export DOTNET_ROOT="${DOTNET_ROOT:-/opt/homebrew/opt/dotnet/libexec}"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

APP_NAME="PKHeX Mac"
DIST="$ROOT/dist"
APP="$DIST/$APP_NAME.app"
PUBLISH="$ROOT/src/bin/publish"
VERSION="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$ROOT/src/PKHeXMac.csproj")"

echo "==> 编译（Release, osx-arm64, 自带运行时）"
rm -rf "$PUBLISH"
dotnet publish "$ROOT/src/PKHeXMac.csproj" -c Release -r osx-arm64 --self-contained true \
  -p:UseAppHost=true -p:DebugType=None -o "$PUBLISH" >/dev/null

echo "==> 组装 .app"
rm -rf "$APP"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp -R "$PUBLISH/." "$APP/Contents/MacOS/"

# 图标
ICONSET="$DIST/icon.iconset"
rm -rf "$ICONSET" && mkdir -p "$ICONSET"
swiftc -O "$ROOT/packaging/make-icon.swift" -o "$DIST/make-icon" 2>/dev/null
"$DIST/make-icon" "$DIST/icon1024.png"
for s in 16 32 128 256 512; do
  sips -z $s $s "$DIST/icon1024.png" --out "$ICONSET/icon_${s}x${s}.png" >/dev/null
  sips -z $((s*2)) $((s*2)) "$DIST/icon1024.png" --out "$ICONSET/icon_${s}x${s}@2x.png" >/dev/null
done
iconutil -c icns "$ICONSET" -o "$APP/Contents/Resources/AppIcon.icns"
rm -rf "$ICONSET" "$DIST/make-icon" "$DIST/icon1024.png"

cat > "$APP/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleName</key><string>$APP_NAME</string>
  <key>CFBundleDisplayName</key><string>$APP_NAME</string>
  <key>CFBundleIdentifier</key><string>local.pkhexmac</string>
  <key>CFBundleExecutable</key><string>PKHeXMac</string>
  <key>CFBundleIconFile</key><string>AppIcon</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>$VERSION</string>
  <key>CFBundleVersion</key><string>$VERSION</string>
  <key>LSMinimumSystemVersion</key><string>12.0</string>
  <key>NSHighResolutionCapable</key><true/>
  <key>LSApplicationCategoryType</key><string>public.app-category.utilities</string>
</dict>
</plist>
PLIST

echo "==> 本机签名（ad-hoc）"
codesign --force --deep --sign - "$APP" >/dev/null 2>&1

if [[ "${1:-}" == "--install" ]]; then
  DEST="/Applications"
  [[ -w "$DEST" ]] || DEST="$HOME/Applications"
  mkdir -p "$DEST"
  rm -rf "$DEST/$APP_NAME.app"
  cp -R "$APP" "$DEST/"
  echo "==> 已安装到 $DEST/$APP_NAME.app"
else
  echo "==> 完成：$APP"
fi
