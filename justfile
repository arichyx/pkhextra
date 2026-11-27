# PKHeXtra task runner. Run `just` to list recipes.
set shell := ["bash", "-euo", "pipefail", "-c"]

export DOTNET_ROOT := env("DOTNET_ROOT", "/opt/homebrew/opt/dotnet/libexec")
export DOTNET_CLI_TELEMETRY_OPTOUT := "1"
export DOTNET_NOLOGO := "1"

root := justfile_directory()
dist := root / "dist"
dev_dir := dist / "dev-sidecar"
tauri := root / "app/src-tauri"
app_name := "PKHeXtra"
triple := "aarch64-apple-darwin"

default:
    @just --list

# Run the dev build: backend rebuilt, then `tauri dev` (frontend hot reload)
dev: sidecar
    cd app && { [ -d node_modules ] || pnpm install --frozen-lockfile; }
    cd app && DOTNET_ROLL_FORWARD=Major PKHEX_SIDECAR="{{dev_dir}}/current/pkhex-sidecar.dll" exec pnpm tauri dev

# Rebuild only the backend into dist/dev-sidecar/<timestamp>/; a running dev build swaps to it
sidecar: sprites
    #!/usr/bin/env bash
    set -euo pipefail
    out="{{dev_dir}}/$(date +%Y%m%d-%H%M%S)"
    mkdir -p "{{dev_dir}}"
    dotnet build "{{root}}/sidecar/PKHeXtra.Sidecar.csproj" -c Debug -o "$out" -v q >/dev/null
    ln -sfn "$out" "{{dev_dir}}/current"
    # keep the newest 5 (an older running backend may still use one)
    ls -1d "{{dev_dir}}"/2* | sort -r | tail -n +6 | while read -r old; do rm -rf "$old"; done
    echo "Backend built: $out"

# Package the release build: dist/PKHeXtra.dmg and dist/PKHeXtra.app
build: sprites
    @echo "==> Building backend (C# / PKHeX.Core, single file, self-contained runtime)"
    dotnet publish "{{root}}/sidecar/PKHeXtra.Sidecar.csproj" -c Release -r osx-arm64 --self-contained true \
      -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true \
      -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none \
      -o "{{dist}}/sidecar" >/dev/null
    mkdir -p "{{tauri}}/binaries"
    cp "{{dist}}/sidecar/pkhex-sidecar" "{{tauri}}/binaries/pkhex-sidecar-{{triple}}"
    @echo "==> Building UI (Tauri)"
    cd app && { [ -d node_modules ] || pnpm install --frozen-lockfile; }
    rm -rf "{{tauri}}/target/release/bundle/macos" "{{tauri}}/target/release/bundle/dmg"
    cd app && pnpm tauri build --bundles app,dmg >/dev/null
    @echo "==> Collecting into dist/"
    rm -rf "{{dist}}/{{app_name}}.app" "{{dist}}/{{app_name}}.dmg"
    cp -R "{{tauri}}/target/release/bundle/macos/{{app_name}}.app" "{{dist}}/{{app_name}}.app"
    cp "{{tauri}}"/target/release/bundle/dmg/*.dmg "{{dist}}/{{app_name}}.dmg"
    @echo "    {{dist}}/{{app_name}}.app"
    @echo "    {{dist}}/{{app_name}}.dmg"

# Build, then copy the app to /Applications (refuses while it is running)
install: build
    #!/usr/bin/env bash
    set -euo pipefail
    if pgrep -f "{{app_name}}.app/Contents/MacOS/" >/dev/null; then
      echo "!! {{app_name}} is running. Quit it before installing." >&2
      exit 1
    fi
    target=/Applications
    [[ -w "$target" ]] || target="$HOME/Applications"
    mkdir -p "$target"
    rm -rf "$target/{{app_name}}.app"
    cp -R "{{dist}}/{{app_name}}.app" "$target/"
    echo "==> Installed to $target/{{app_name}}.app"

# Fetch the pinned PKHeX submodule and check the sprites (shared by dev and build)
sprites:
    packaging/prepare-sprites.sh

# Regenerate app/src-tauri/icons/* from app-icon.svg (needs Chrome)
icon:
    packaging/make-icon.sh

# Type-check the frontend, check and test the Rust layer, build the backend into a temp folder
check: sprites
    cd app && pnpm exec tsc --noEmit
    cd app/src-tauri && cargo check && cargo test --lib
    dotnet build sidecar/PKHeXtra.Sidecar.csproj -o "$(mktemp -d)" -v q

# Release: bump the version (Cargo.toml is the only place it lives), commit, tag. Pushing the tag publishes it (see .github/workflows/release.yml)
release version:
    #!/usr/bin/env bash
    set -euo pipefail
    v="{{version}}"; v="${v#v}"
    [[ "$v" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || { echo "!! Version must look like 1.2.3" >&2; exit 1; }
    [[ "$(git branch --show-current)" == main ]] || { echo "!! Release from main" >&2; exit 1; }
    [[ -z "$(git status --porcelain)" ]] || { echo "!! Commit or stash your changes first" >&2; exit 1; }
    ! git rev-parse "v$v" >/dev/null 2>&1 || { echo "!! Tag v$v already exists" >&2; exit 1; }
    perl -pi -e 'BEGIN { $v = shift } if (!$done && s/^version = ".*?"/version = "$v"/) { $done = 1 }' "$v" "{{tauri}}/Cargo.toml"
    (cd "{{tauri}}" && cargo check -q)   # refreshes Cargo.lock
    git add "{{tauri}}/Cargo.toml" "{{tauri}}/Cargo.lock"
    git commit -q -m "Release v$v"
    git tag -a "v$v" -m "PKHeXtra v$v"
    echo "==> Tagged v$v. Publish it with:  git push origin main v$v"

# Verify a Gen 3 hack's name table against the ROM (read-only)
check-hack rom table="":
    python3 -I tools/hackmap/check.py "{{rom}}" {{table}}
