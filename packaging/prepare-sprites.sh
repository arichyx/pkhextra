#!/bin/zsh
# 开发和打包共用：首次构建自动获取固定版本的上游资源，运行应用时无需下载。
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
UPSTREAM="$ROOT/vendor/PKHeX"
IMAGES="$UPSTREAM/PKHeX.Drawing.PokeSprite/Resources/img"

if [[ ! -f "$IMAGES/Big Pokemon Sprites/b_1.png" || ! -f "$UPSTREAM/LICENSE" ]]; then
  echo "==> 初始化 PKHeX 图片子模块"
  git -C "$ROOT" submodule update --init --depth 1 -- vendor/PKHeX
fi

for image in "Big Pokemon Sprites/b_1.png" "Big Shiny Sprites/b_1s.png" "Big Items/bitem_1.png" "ball/_ball4.png"; do
  if [[ ! -f "$IMAGES/$image" ]]; then
    echo "!! PKHeX 图片资源不完整：$image" >&2
    exit 1
  fi
done

# 可选参数为 .app 路径。先复制全部图片，再由 build-app.sh 统一签名。
if [[ $# -gt 0 ]]; then
  RESOURCES="$1/Contents/Resources"
  mkdir -p "$RESOURCES/PKHeX-Notices"
  rm -rf "$RESOURCES/Sprites"
  cp -R "$IMAGES" "$RESOURCES/Sprites"
  cp "$UPSTREAM/LICENSE" "$RESOURCES/PKHeX-Notices/PKHeX-LICENSE.txt"
  cp "$UPSTREAM/README.md" "$RESOURCES/PKHeX-Notices/PKHeX-README.md"
  cp "$ROOT/packaging/PKHeX-images-notice.md" "$RESOURCES/PKHeX-Notices/README.md"
  cp "$ROOT/packaging/pokesprite-license.md" "$RESOURCES/PKHeX-Notices/pokesprite-license.md"
  git -C "$UPSTREAM" rev-parse HEAD > "$RESOURCES/PKHeX-Notices/REVISION"
fi
