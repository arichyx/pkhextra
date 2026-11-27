# PKHeXtra

**A Pokémon save editor for macOS, built on [PKHeX.Core](https://github.com/kwsch/PKHeX) — with first-class support for Chinese fan translations and ROM hacks.**

![PKHeXtra editing a Black 2 save](docs/screenshot-en.png)

PKHeX is a Windows program. PKHeXtra puts the same core library behind a native-feeling Mac app, and goes further where PKHeX stops: games translated by fans, whose text encodings and data tables differ from the official releases, and Gen 3 ROM hacks, whose species, moves and abilities are not the vanilla ones.

## Features

**Party and boxes**
- Drag to move or swap Pokémon; drop on the arrows to change box
- Create, delete, copy and paste; import and export `.pk*` files
- Undo the changes made to a single Pokémon

**Editing a Pokémon**
- Species, form, nickname, level and experience, nature, ability, held item, gender, shininess, ball, friendship
- IVs, EVs, moves and PP Ups, original trainer
- Nature, gender, ability and shininess in Gen 3–5 are all tied to the PID; PKHeXtra recomputes it so changing one keeps the others
- One-click "Max Out"

**Bag and trainer**
- Add items, change quantities, add every item, bulk edits, sort, clear
- Trainer name, money, coins, BP, play time

**Checks and safety**
- Legality check, reported in Chinese or English
- Every save first copies the previous file to `~/Library/Application Support/PKHeXtra/Backups` (the newest 3 are kept by default)
- Notices when something else wrote to the save file after you opened it (an emulator, a sync tool) and asks before overwriting it
- Optionally recognizes running emulators and warns before you save a game that is being played (see [Using with emulators](#using-with-emulators))

**Chinese and English**
- The whole UI switches between Simplified Chinese and English; names of species, moves, abilities and items switch with it
- Chinese names follow [52poke](https://wiki.52poke.com); English wording follows the official games

**Pokémon images** are bundled, so everything shows right after installation, offline.

## Supported saves

PKHeXtra edits save files, wherever they came from: an emulator, a flash cart, a dump from real hardware. Anything PKHeX.Core can read opens directly, and you can drag a file into the window. It is developed and tested mostly against Generation 3–5 saves, including DeSmuME `.dsv` files (their footer is kept intact when saving).

## Using with emulators

PKHeXtra does not depend on any emulator. The one thing to watch is that a running game keeps its own copy of the save and writes it back later, which would silently undo your edit. So close the game in the emulator before saving, and reload it afterwards. If you forget, PKHeXtra tries to catch it in two ways:

- **Any emulator**: PKHeXtra remembers the file's size and modification time when you open or save it. If they differ at the next save, something else has written to the file, and it asks before overwriting it (the previous file is backed up first either way).
- **Known emulators** (currently DeSmuME and mGBA): PKHeXtra also recognizes the running emulator and whether it is playing this save, warns up front with advice for closing the game in that emulator, and lists their saves on the home page. This is a heuristic (process name, open files, CPU use), so it is a convenience, not a guarantee.

Support for another emulator is one small file in `app/src-tauri/src/emulators/`; see `AGENTS.md`.

## Chinese fan translations and ROM hacks

- **Pokémon Platinum, Simplified Chinese fan translation**: Chinese names are read and written with a character table (`sidecar/Resources/pt_zh_table.txt`, taken from the Chinese editor pokesavplat's `data.dat`).
- **Other Gen 4 fan translations** (for example HeartGold/SoulSilver Chinese): the character table is not known, so Chinese nicknames show as garbage. Those bytes are left untouched unless you edit the nickname, so other edits are safe.
- **Gen 5 and later**: text is Unicode, so Chinese names just work.
- **Gen 3 ROM hacks** (for example *漆黑的魅影*, based on Emerald): species, moves, abilities and items are read from the `.gba` file next to the save, so levels, stats, moves and names are computed from the hack's own data.
  - A Pokémon stores only which ability *slot* it uses. To give one an ability its species doesn't have, PKHeXtra edits the species' second ability in the ROM. The original ROM is backed up first, and every ROM edit can be listed and reverted.
  - Each hack's names are mapped to the official ones by a table (`sidecar/Resources/hacks/*.json`), so you can search for an official name and find the hack's entry. The tables are checked against the ROM data with `just check-hack`.
  - Ultra Emerald changed the save format and is not supported.

## Install

Download the latest `PKHeXtra_*_aarch64.dmg` from the [Releases page](https://github.com/arichyx/pkhextra/releases), open it and drag the app to *Applications*. It needs no .NET, Node or Rust at run time. You can also build it from source (below).

Requirements: macOS 13 or later on Apple silicon (arm64). The app is ad-hoc signed and not notarized, so the first time you may need to right-click it and choose *Open* (or run `xattr -cr /Applications/PKHeXtra.app`).

## Build from source

You need `brew install dotnet` (SDK 11 builds the net10.0 backend), Rust, Node with pnpm, and [just](https://github.com/casey/just).

```sh
git clone --recurse-submodules https://github.com/arichyx/pkhextra.git
cd pkhextra

just build      # package dist/PKHeXtra.dmg and dist/PKHeXtra.app
just install    # build, then copy the app to /Applications
```

The submodule (`vendor/PKHeX`) provides the images. `just dev` and `just build` fetch it if you cloned without `--recurse-submodules`.

## Development

```sh
just dev        # build the backend and open the dev window (Tauri's hot-reloading dev mode)
just sidecar    # rebuild only the C# backend
just check      # type-check the frontend, cargo check and test, build the backend
just --list     # every recipe
```

- UI changes under `app/src` apply immediately. After a page reload the UI reattaches to the save still open in the backend, so unsaved edits survive.
- After a backend change (`just sidecar`), the dev window switches to the new backend as soon as there are no unsaved changes, and returns to where it was.
- Rust changes restart the dev build, and unsaved edits are lost.
- In the dev build `window.__pk` exposes the store's actions; with `PKHEX_EVAL_FILE=<some .js>` set, the page runs that file whenever it changes (debug builds only).

`AGENTS.md` describes the conventions used in this repository in more detail.

## How it works

The UI is a Tauri app; all save logic lives in a separate C# process. They talk with one JSON object per line over stdin/stdout: `{"id":1,"method":"open","params":{...}}` goes in, `{"id":1,"result":...,"dirty":false}` comes back. Every response carries `dirty`, which lets the Rust layer block quitting while there are unsaved changes.

```
app/            UI: Tauri 2 + React 19 + TypeScript + Tailwind v4 + shadcn/ui
  src-tauri/    Rust layer: starts the backend, forwards requests, blocks quitting with unsaved changes, detects emulators
sidecar/        Backend process (C#, net10.0): all save logic
  Core/         Saves, fan-translation character tables, ROM hacks, names…
  Resources/    Platinum character table and ROM-hack name tables (compiled in)
tools/hackmap/  Tools that check the ROM-hack name tables
packaging/      Icon generation, sprite preparation
vendor/PKHeX/   Upstream PKHeX submodule, pinned (provides the images)
justfile        All commands
```

## Credits and license

PKHeXtra is licensed under the [GNU GPL v3](LICENSE), like the project it builds on.

- [PKHeX](https://github.com/kwsch/PKHeX) by Kurt (kwsch) and contributors (GPL-3.0): the save-editing engine, and the Pokémon, item and ball images bundled with the app (credits for them are in the app's `PKHeX-Notices` folder).
- [pokesprite](https://github.com/msikma/pokesprite): the shiny sprites that PKHeX uses.
- [52poke](https://wiki.52poke.com): the reference for Simplified Chinese names.
- [pret/pokeemerald](https://github.com/pret/pokeemerald) and [pokeemerald-expansion](https://github.com/rh-hideout/pokeemerald-expansion): reference data for checking the ROM-hack name tables.

PKHeXtra's own icon is original. This is a fan project and is not affiliated with Nintendo, Game Freak or The Pokémon Company; Pokémon and its names and artwork belong to their owners. Edit saves at your own risk, and keep backups of the ones you care about.
