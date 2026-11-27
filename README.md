# PKHeXtra

A Pokémon save editor for macOS, built on PKHeX.Core 26.10.18 (the same core library as the Windows PKHeX.exe). It focuses on Chinese fan translations and ROM hacks.

## Structure
```
app/            UI: Tauri 2 + React 19 + TypeScript + Tailwind v4 + shadcn/ui
  src-tauri/    A thin Rust layer: starts the backend process, forwards requests, blocks quitting with unsaved changes
sidecar/        Backend process (C#): one JSON request/response per line; all save logic lives here
  Core/         Saves, fan-translation character tables, ROM hacks, names, DeSmuME detection…
  Resources/    Platinum fan-translation character table, ROM-hack name tables (compiled in)
tools/hackmap/  Tools that check the ROM-hack name tables
packaging/      Icon generation, sprite preparation
vendor/PKHeX/   Upstream PKHeX submodule (pinned; provides the images)
justfile        All commands: dev, build, install, check, …
```
UI → `invoke("rpc", {method, params})` → Rust → the backend's stdin; responses come back on stdout.
Every response carries `dirty` (whether there are unsaved changes).

## Features
- Opens DeSmuME `.dsv` files (the DeSmuME footer is kept) and any other save PKHeX recognizes; you can also drag a file into the window
- Party and boxes: drag to move/swap (drop on the arrows to change box), create, delete, copy/paste, import/export `.pk*`, undo changes to a single Pokémon
- Editing: species, form, nickname, level/experience, nature, ability, held item, gender, shininess, ball, friendship, IVs/EVs, moves/PP Ups, original trainer, one-click perfect build
- Bag: add items, change quantities, add every item, bulk quantity changes, sort, clear
- Trainer: name, money, coins, BP, play time
- Legality check (Chinese or English report)
- The UI switches between Simplified Chinese and English, and so do the names of species, moves, abilities and items
- Warns when DeSmuME is playing the save; every save first backs up the previous file to `~/Library/Application Support/PKHeXtra/Backups`

## Pokémon images
The app bundles PKHeX's Pokémon, shiny, item and ball images. They show right after installation, with no download and no folder to pick, and work offline.

The images come from the `vendor/PKHeX` Git submodule, whose version is pinned by this repository. The dev build reads
`PKHeX.Drawing.PokeSprite/Resources/img` from the submodule directly; when packaging, `bundle.resources` in `tauri.conf.json` puts the whole image folder into
`PKHeXtra.app/Contents/Resources/Sprites`, together with the source notices and the upstream license.

Clone with `git clone --recurse-submodules <this repository's URL>`. `just dev` and `just build`
also initialize the submodule if it hasn't been fetched; only development and packaging need this, and the app never fetches images at runtime.
To update the images, check out the wanted commit inside the submodule and commit the changed submodule reference in this repository.

## Fan translations and ROM hacks
- *Pokémon Platinum* Simplified Chinese: Chinese names are read and written with the `sidecar/Resources/pt_zh_table.txt` character table. The table comes from the Chinese editor pokesavplat's `data.dat` (table "Pl").
- Other Gen 4 fan translations (such as HeartGold/SoulSilver Chinese): their tables differ, so Chinese nicknames show as garbage. Those bytes are left untouched unless you edit the nickname, so other edits are unaffected.
- Gen 5 (Black 2 etc.): text is Unicode already, so Chinese names display normally.
- Gen 3 hacks (漆黑的魅影, based on Emerald): the move/ability/item names and IDs differ from the official games. `sidecar/Resources/hacks/漆黑的魅影.json` hard-codes the official name for every ID (following 52poke), and search by official name relies on it. After editing the file, check it against the ROM (read-only; the ROM is never modified):

  ```sh
  just check-hack "<漆黑的魅影.gba>"
  ```

## Building
Requirements: `brew install dotnet` (SDK 11 builds net10.0), Rust, Node + pnpm, [just](https://github.com/casey/just).

```sh
just build      # package dist/PKHeXtra.dmg and dist/PKHeXtra.app
just install    # build, then copy the app to /Applications (refuses while it is running)
just icon       # regenerate app/src-tauri/icons after editing app/src/assets/app-icon.svg (needs Chrome)
```
The packaged .app is self-contained (the backend is a single executable with its own .NET runtime), so other Macs need no dotnet. Only Apple silicon (arm64) is built for now.
The app is ad-hoc signed, not notarized: on another Mac, Gatekeeper may need a right-click → Open.

## Development
```sh
just dev        # build the backend and open the dev window (Tauri's own dev experience)
just sidecar    # rebuild only the backend (C#)
just check      # type-check the frontend, cargo check, build the backend
```
- Changes under app/src take effect immediately; after a page reload the page keeps showing the save still open in the backend, so unsaved edits survive.
- After a backend change (`just sidecar`), the dev window reopens the save with the new backend when there are no unsaved changes, and returns to where it was.
- Changes under app/src-tauri/src restart the dev build automatically; unsaved edits are lost.
In the dev build `window.__pk` exposes the store's actions; with the environment variable `PKHEX_EVAL_FILE=<some .js>` set,
the page runs that file every time it changes (debug builds only).
