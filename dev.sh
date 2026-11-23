#!/bin/zsh
# 开发模式：界面（app/src）改了马上生效；后台（C#）改了用 ./dev.sh sidecar 重新编译，
# 下次在窗口里打开存档时自动换上新版后台（这时没有没保存的修改）。
# 用法：./dev.sh          → 编译后台 + 启动开发版窗口
#       ./dev.sh sidecar  → 只重新编译后台
set -euo pipefail

ROOT="$(cd "$(dirname "$0")" && pwd)"
export DOTNET_ROOT="${DOTNET_ROOT:-/opt/homebrew/opt/dotnet/libexec}"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_ROLL_FORWARD=Major
DEV="$ROOT/dist/dev-sidecar"

build_sidecar() {
  local out="$DEV/$(date +%Y%m%d-%H%M%S)"
  mkdir -p "$DEV"
  dotnet build "$ROOT/sidecar/PKHeXtra.Sidecar.csproj" -c Debug -o "$out" -v q >/dev/null
  ln -sfn "$out" "$DEV/current"
  # 只留最近 5 份（还在运行的旧后台可能在用）
  local old=("$DEV"/2*(N/On[6,-1]))
  (( ${#old} )) && rm -rf "${old[@]}"
  echo "后台已编译：$out"
}

"$ROOT/packaging/prepare-sprites.sh"
build_sidecar
[[ "${1:-}" == "sidecar" ]] && exit 0

cd "$ROOT/app"
[[ -d node_modules ]] || pnpm install --frozen-lockfile
PKHEX_SIDECAR="$DEV/current/pkhex-sidecar.dll" exec pnpm tauri dev
