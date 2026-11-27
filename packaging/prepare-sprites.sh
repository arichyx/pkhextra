#!/bin/zsh
# Shared by dev and packaging: on first build, fetches the pinned upstream assets automatically; nothing is downloaded when the app runs.
# The images and licenses are put into the .app by bundle.resources in tauri.conf.json; this script only prepares the source files.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
UPSTREAM="$ROOT/vendor/PKHeX"
IMAGES="$UPSTREAM/PKHeX.Drawing.PokeSprite/Resources/img"

if [[ ! -f "$IMAGES/Big Pokemon Sprites/b_1.png" || ! -f "$UPSTREAM/LICENSE" ]]; then
  echo "==> Initializing the PKHeX image submodule"
  git -C "$ROOT" submodule update --init --depth 1 -- vendor/PKHeX
fi

for image in "Big Pokemon Sprites/b_1.png" "Big Shiny Sprites/b_1s.png" "Big Items/bitem_1.png" "ball/_ball4.png"; do
  if [[ ! -f "$IMAGES/$image" ]]; then
    echo "!! PKHeX image resources are incomplete: $image" >&2
    exit 1
  fi
done

# Records which upstream commit the images come from; bundle.resources in tauri.conf.json puts it into PKHeX-Notices/REVISION.
mkdir -p "$ROOT/app/src-tauri/gen"
git -C "$UPSTREAM" rev-parse HEAD > "$ROOT/app/src-tauri/gen/REVISION"
