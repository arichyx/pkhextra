# AGENTS.md

PKHeXtra is a Pokémon save editor for macOS built on PKHeX.Core. It focuses on Chinese fan translations and ROM hacks.
The user runs the dev build every day, usually with an emulator open at the same time.
**Talk to the user in Simplified Chinese.** The UI is bilingual (Simplified Chinese and English); see "Languages" below.

## Hard rules

- **Test on copies only.** Never touch the user's saves (`.sav`, `.dsv`) or ROMs (`.gba`) directly. Copy them to a temp folder first.
- **Every test that runs the backend sets `HOME=<temp folder>`.** Otherwise the test writes to the user's real settings (the recent-files list). This has happened before: the user later mistook a test copy for their real save and edited it.
- **Don't quit programs the user is running**: the PKHeXtra dev build, DeSmuME, mGBA.
- **Don't steal focus.** To look at the UI, capture only the app window: find the window number by pid, then `screencapture -x -o -l <window number>`. Don't activate the window or capture the whole screen.
- **Tell the user before changing Rust, `tauri.conf.json`, `Cargo.toml` or the icon.** These restart the dev build, and unsaved edits are lost. Before that, take a window screenshot to confirm it is on the welcome page or the sidebar doesn't say there are unsaved changes.
- **Don't reinstall the copy in `/Applications`** unless the user asks. Before installing, run `pgrep -fl "PKHeXtra.app"` to make sure it isn't running.
- **Sprites ship with the app, as explicitly requested by the user.** Use the pinned `vendor/PKHeX` submodule; development reads its image folder and `bundle.resources` in `tauri.conf.json` puts it into `Contents/Resources/Sprites` together with source notices and licenses (`prepare-sprites.sh` only prepares the source files). No runtime download or user-selected folder is required. The app icon is original.
- **Chinese names of Pokémon, moves, abilities and items follow the Simplified Chinese version of 52poke (wiki.52poke.com).** See "Names and data".

## Layout

```
app/                Tauri 2 + React 19 + TypeScript + Vite + Tailwind v4 + shadcn/ui (radix-nova, lucide icons)
  src/lib/api.ts    backend request types and wrapper
  src/lib/store.ts  zustand state; dev-build backend hot swap (devUpdateBackend); setLanguage
  src/lib/i18n.ts   UI language, t("中文", "English")
  src/views/        welcome, Pokémon editor, boxes, bag, trainer, dialogs
  src/assets/app-icon.svg  the only icon source file
  src/lib/emulator.ts  asks the Rust layer about emulators and words the advice (the UI text lives here)
  src-tauri/        Rust layer: starts the backend, forwards JSON lines, blocks quitting with unsaved changes
    src/emulators/  optional emulator support (see "Saves and emulators"): mod.rs (trait, registry, detection), desmume.rs, mgba.rs
sidecar/            C# backend process (net10.0); every .cs under it is compiled in
  Program.cs        stdin/stdout loop: reads a request line, runs it, writes a response line
  Api.cs            Dispatch lists every request method; turns PKHeX objects into JSON for the UI
  Sprites.cs        settings.json and the user's sprite folder
  Core/             save logic on top of PKHeX.Core:
    Session.cs          open/save, automatic backups, detecting that the file changed on disk
    PkmEdit.cs          field edits on one Pokémon (Gen 3–5 PID-linked nature/gender/ability/shiny, suggested moves)
    Gen3Rom.cs          reads Gen 3 ROM hacks (moves, abilities, items, species data, text encoding)
    Gen3Hack.cs         Pokémon in Gen 3 ROM-hack saves
    HackMap.cs          hack ID → official name tables (Resources/hacks/*.json)
    HackNames.cs        each hack species/move/ability/item → its official Chinese and English name
    FanNames.cs         fan-translated names → official IDs (fallback when the table has no entry)
    Names.cs            official names (PKHeX zh-Hans plus item fixes from 52poke, and en)
    L.cs                backend UI language, L.T("中文", "English")
    Gen4ChineseCodec.cs Platinum fan-translation character table (Resources/pt_zh_table.txt)
    AppData.cs          data folder ~/Library/Application Support/PKHeXtra
  Resources/        embedded into the backend: pt_zh_table.txt, hacks/*.json
tools/hackmap/      tools that check the hack name tables (dump/ compiles sidecar/Core/*.cs too)
packaging/make-icon.sh  regenerates app/src-tauri/icons/* from the SVG
```

Requests are one JSON object per line: `{"id":1,"method":"open","params":{...}}`. Responses are `{"id":1,"result":...,"dirty":bool}`, or carry `error` on failure. Methods listed in `Api.IsConcurrent` may run concurrently; all others run in order.

## Commands

Building needs `brew install dotnet` (SDK 11 builds net10.0), Rust, and Node + pnpm.
The packaged `.app` needs none of them: `just build` publishes the backend as one self-contained executable (with its own .NET runtime) inside the bundle. It is built for Apple silicon (arm64) only.
The justfile sets `DOTNET_ROOT=/opt/homebrew/opt/dotnet/libexec` itself. Running a net10 program on its own needs `DOTNET_ROLL_FORWARD=Major`.

```sh
just dev        # build the backend and open the dev window (this is how the user keeps it running)
just sidecar    # rebuild only the backend into dist/dev-sidecar/<timestamp>/; the current link points at the newest
just build      # package dist/PKHeXtra.dmg and dist/PKHeXtra.app
just install    # build, then replace the copy in /Applications
just icon       # run after editing app-icon.svg (needs Chrome)
just check      # tsc, cargo check, and a C# build into a temp folder
just release 0.3.0  # bump the version (Cargo.toml is the only place it lives), commit, tag; then `git push origin main v0.3.0` makes GitHub Actions build and publish the release
just --list     # every recipe (the justfile is the only place commands live)
just check-hack "<hack.gba>" [table.json]   # read-only, never modifies the ROM (runs tools/hackmap/check.py)
```

Checks:
- Frontend: `cd app && pnpm exec tsc --noEmit`
- Rust: `cd app/src-tauri && cargo check`
- C#: `dotnet build sidecar/PKHeXtra.Sidecar.csproj -o <temp folder>`. Don't output into `dist/dev-sidecar`, or the dev build swaps to it right away.
- Backend on its own (keep HOME isolated):

```sh
printf '{"id":1,"method":"listSaves","params":{}}\n' | HOME=<temp folder> DOTNET_ROLL_FORWARD=Major dotnet <output folder>/pkhex-sidecar.dll
```

## How changes reach the dev build

- The process is `app/src-tauri/target/debug/PKHeXtra`. Its backend is `dotnet .../dist/dev-sidecar/<timestamp>/pkhex-sidecar.dll`.
- **Frontend** (`app/src`): hot-reloads immediately. After a page reload the page reattaches to the save still open in the backend, so unsaved edits survive.
  - A non-component module (`lib/*.ts`) triggers a full page reload. If at that moment another file still imports something that no longer exists, the page stays blank and later hot updates can't fix it. Change an export and its importers in one go. If the page is already blank, make a real edit to any `lib/` file to force a full reload.
- **C#**: run `just sidecar`.
  - With a save open and no unsaved edits, the window switches to the new backend within about 4 seconds and returns to where it was.
  - On the welcome page it switches the next time the user opens a save.
  - With unsaved edits it doesn't switch until the user saves.
  - Check the backend process path with `ps` to confirm the switch.
- **Rust / Tauri config / icon**: the dev build restarts completely; see "Hard rules". For changes that move the executable (such as renaming the Cargo package), stop `just dev` first and start it again afterwards.
- Debugging: in the dev build, `window.__pk` exposes the store and api. With `PKHEX_EVAL_FILE=<some .js>` set, the page runs that file every time it changes (debug builds only).

## Languages

- **Everything in the repository is English** — code, comments, scripts, docs, commit messages. Chinese appears only in (a) the `t("中文", "English")` / `L.T("中文", "English")` strings, (b) data: name tables, the Platinum character table, fan-translation names, and (c) the `ROM 原版` backup folder name. Don't add Chinese anywhere else.
- The UI language is `"zh"` or `"en"`. The backend is the source of truth: `settings.json` stores `language` once the user picks one in Settings; until then it follows the macOS preferred language (`AppleLanguages`, see `L.SystemLanguage`). `navigator.language` in the WebView is unreliable, so don't use it for this.
- Every user-facing string is written inline in both languages:
  - frontend: `t("中文", "English")`; in components call `const t = useT()` so they re-render on switch.
  - backend: `L.T("中文", "English")` for errors, notes and labels.
  - Don't add strings in only one language, and don't add a separate translation file.
- Game names (species, moves, abilities, items, natures, locations, legality text) come from the backend in the current language. Don't translate them in the frontend.
  - Official games: `Names.S` is the current language's PKHeX `GameStrings`. `Names.Zh` and `Names.En` are always available; matching a hack's names to official IDs always uses `Names.Zh`.
  - Gen 3 ROM hacks: `Gen3Hack.Labels` (`HackNames`). The Chinese UI shows the ROM's own name with the official name as a search alias. The English UI shows the official English name, or the ROM's Chinese name for hack-original entries, with the ROM name as the alias.
  - Data the player typed (nicknames, OT names, box names, save file names) is shown as stored. Exception: in the English UI a Pokémon without a nickname shows its English species name (`shownName` in `lib/pokemon.ts`).
- Switching the language calls `setLanguage` in the store: the backend switches `GameInfo.Strings` and rebuilds `FilteredSources` for the open save (`Session.RefreshSources`), then the frontend refetches everything.
- English wording follows the official English games (Poké Ball, Sp. Atk, Secret ID, Key Items).

## Names and data

- Official Chinese names come from PKHeX's bundled zh-Hans, which matches 52poke's Simplified Chinese. Only 9 item names differ; `Names.ItemFixes` corrects them.
  - When checking 52poke, request `/zh-hans/...` pages. The default address shows Traditional-Chinese wording and can't be used as is.
- **Gen 3 hack name mapping is defined only by `sidecar/Resources/hacks/<hack>.json`.**
  - Each entry `[hack name, official name]` is keyed by ID. An empty string means the entry is hack-original with no official counterpart.
  - An entry applies only when the ROM's name at that ID matches the table.
  - After editing a table, run `tools/hackmap/check.py`; it must report 0 problems.
  - Reference data: the effect of every vanilla ID in pret/pokeemerald, plus power, type, accuracy and PP of each generation's official moves in pokeemerald-expansion.
- **Never guess a mapping from names or types.** Hacks replace a move with another move of the same type (e.g. 无理取闹 → 诡计), and fan names collide with other official names (the hack's "报复" is actually Payback). This went wrong before: a fix was declared "complete" based on types alone, and it was wrong. Verify against the data in full before claiming completeness.
- Hack species are recognized by base stats and types (`Gen3Rom.National`). When it matches an alternate form, the English name includes the form, e.g. "Kyurem (White)".

## Saves and emulators

- **DeSmuME**: `.dsv` files end with a DeSmuME footer, which must be kept as is when saving.
  - Save folder: `~/Library/Application Support/DeSmuME/<version>/Battery/`.
- **mGBA**: recent games are in the `[mru]` section of `~/.config/mgba/qt.ini`; non-ASCII characters are written as `\xHHHH`.
  - The save sits next to the ROM: a `.sav` with the same name.
  - After a game is shut down, mGBA still maps the `.gba`, so that alone doesn't mean it is being played.
- **The editor is emulator-independent.** Any save file opens and saves; emulator support is only a convenience (finding saves for the home page, warning before a save that a running game would overwrite). Never word the UI or docs as if a particular emulator were required.
- Saving while an emulator is playing that save gets overwritten by the emulator, so warn. Two layers:
  - **Emulator detection is in the Rust layer** (`app/src-tauri/src/emulators/`), because it is host/OS work that needs nothing from PKHeX: process names and CPU use via `sysinfo`, and which processes have the file open via libproc's `proc_listpidspath` (the kernel matches the file itself, so path aliases and Unicode forms don't matter). It is a heuristic. The frontend (`lib/emulator.ts`) asks before saving and before editing a ROM, and shows the dialog; the backend is not involved.
  - `Session.ChangedOnDisk` (C#) is the emulator-independent net: the file's size and modification time are recorded on open and after each save, and a save asks for confirmation if they differ. It stays in C# because it needs the session's own record of what it read and wrote.
- **Adding an emulator**: add a file in `app/src-tauri/src/emulators/` with a unit struct implementing `Emulator` (name, how to recognize its process, whether it releases the save file when the game closes, where its saves live, how to close the game in it, texts in both languages) and list it in `all()`. Nothing else needs to change.
- **Gen 3 ROM hacks** (e.g. 漆黑的魅影, based on Emerald): data is read from the `.gba` with the same name next to the save.
  - A Pokémon stores only which ability slot it uses. Giving it an ability its species doesn't have means changing that species' second ability in the ROM. The original ROM is backed up first to `Backups/ROM 原版/` (folder name kept in Chinese on purpose: it already exists on disk); listing and reverting ROM edits compare against that backup.
  - When PKHeX writes species added by the hack, it lowers the party count (it treats them as species 0). `Session` restores the count via reflection.
  - Ultra Emerald changed the save format and isn't supported.
- **Gen 4**: the Platinum fan translation uses the `pt_zh_table.txt` character table. The HeartGold/SoulSilver fan translation's table is unknown, so Chinese nicknames show as garbage. If the nickname isn't edited, those bytes stay untouched.
- **Gen 5 and later**: text is Unicode, so there's no character-table problem.

## Frontend conventions

- Use the shadcn components already in `components/ui`, the shadcn way:
  - semantic colors, never hard-coded color values;
  - `gap-*` for spacing, not `space-*`;
  - `data-icon` on icons inside buttons.
- Color variables live in `app/src/index.css`. The UI has a dark theme only.
- UI text is plain and direct, in both languages (see "Languages"). Chinese game terms follow 52poke; English ones follow the official English games.

## Commits

- Develop on `main`.
- Commit messages are in English: the first line says what changed, the body says why.
- Don't commit build output (`dist/`, `target/`, `bin/`, `obj/`, `app/src-tauri/binaries/`).
- Do commit `app/src-tauri/icons/`: they are generated by `just icon` and not regenerated when packaging.
