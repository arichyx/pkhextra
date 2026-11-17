#!/bin/zsh
# 打包 “PKHeXtra.app”（Tauri 界面 + C# 后台进程，全部自带，不需要另外装 dotnet / node）
# 用法：./build-app.sh            → 生成到 ./dist/PKHeXtra.app
#       ./build-app.sh --install  → 同时复制到 /Applications（旧版还开着时会拒绝覆盖）
set -euo pipefail

ROOT="$(cd "$(dirname "$0")" && pwd)"
export DOTNET_ROOT="${DOTNET_ROOT:-/opt/homebrew/opt/dotnet/libexec}"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

APP_NAME="PKHeXtra"
OLD_NAME="PKHeX Mac"   # 改名前的名字：安装时一起换掉
DIST="$ROOT/dist"
TAURI="$ROOT/app/src-tauri"
TRIPLE="aarch64-apple-darwin"

echo "==> 编译后台进程（C# / PKHeX.Core，单文件，自带运行时）"
dotnet publish "$ROOT/sidecar/PKHeXMac.Sidecar.csproj" -c Release -r osx-arm64 --self-contained true \
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true \
  -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none \
  -o "$DIST/sidecar" >/dev/null
mkdir -p "$TAURI/binaries"
cp "$DIST/sidecar/pkhex-sidecar" "$TAURI/binaries/pkhex-sidecar-$TRIPLE"

echo "==> 生成图标"
swiftc -O "$ROOT/packaging/make-icon.swift" -o "$DIST/make-icon" 2>/dev/null
"$DIST/make-icon" "$DIST/icon1024.png"
(cd "$ROOT/app" && pnpm tauri icon "$DIST/icon1024.png" -o "$TAURI/icons" >/dev/null)
rm -f "$DIST/make-icon" "$DIST/icon1024.png"
rm -rf "$TAURI/icons/ios" "$TAURI/icons/android"   # 只要 macOS 的

echo "==> 编译界面（Tauri）"
cd "$ROOT/app"
[[ -d node_modules ]] || pnpm install --frozen-lockfile
pnpm tauri build --bundles app >/dev/null

echo "==> 整理到 dist/"
BUILT="$TAURI/target/release/bundle/macos/$APP_NAME.app"
rm -rf "$DIST/$APP_NAME.app"
cp -R "$BUILT" "$DIST/$APP_NAME.app"
codesign --force --deep --sign - "$DIST/$APP_NAME.app" >/dev/null 2>&1
echo "    $DIST/$APP_NAME.app"

if [[ "${1:-}" == "--install" ]]; then
  for name in "$APP_NAME" "$OLD_NAME"; do
    if pgrep -f "$name.app/Contents/MacOS/" >/dev/null; then
      echo "!! $name 正在运行，先退出它再安装。" >&2
      exit 1
    fi
  done
  TARGET="/Applications"
  [[ -w "$TARGET" ]] || TARGET="$HOME/Applications"
  mkdir -p "$TARGET"
  rm -rf "$TARGET/$APP_NAME.app"
  [[ -d "$TARGET/$OLD_NAME.app" ]] && rm -rf "$TARGET/$OLD_NAME.app" && echo "==> 删掉了改名前的 $TARGET/$OLD_NAME.app"
  cp -R "$DIST/$APP_NAME.app" "$TARGET/"
  echo "==> 已安装到 $TARGET/$APP_NAME.app"
fi
