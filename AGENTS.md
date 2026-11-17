# AGENTS.md

PKHeXtra（原名 PKHeX Mac）：基于 PKHeX.Core 的 Mac 宝可梦存档编辑器，重点支持中文汉化版和改版存档。
用户本人每天在用（开发版），同时开着模拟器玩游戏。用户能看到的说明和回复都用简体中文。

## 硬性规则

- **只在副本上测试。** 用户的存档（`.sav`、`.dsv`）和 ROM（`.gba`）一律不直接改。要试，先复制到临时目录。
- **跑后台进程的测试一律设 `HOME=<临时目录>`。** 否则测试会写进用户真实的设置（`最近打开` 列表）。这件事发生过：用户误把测试副本当成正式存档改了。
- **不要结束用户正在运行的程序**：开发版 PKHeXtra、DeSmuME、mGBA。
- **不要抢焦点。** 需要看界面时只截程序窗口：先按 pid 查窗口号，再 `screencapture -x -o -l <窗口号>`。不要激活窗口，也不要截全屏。
- **改 Rust、`tauri.conf.json`、`Cargo.toml` 或图标之前先告诉用户。** 这些改动会让开发版整个重启，没保存的修改会丢。重启前截图确认：窗口停在首页，或者侧栏没有显示"有修改未保存"。
- **不要重新安装 `/Applications` 里的版本**，除非用户要求。安装前先 `pgrep -fl "PKHeXtra.app"`，确认它没在运行。
- **不打包任何任天堂/宝可梦官方图片。** 精灵图由用户在"设置"里选自己电脑上的 kwsch/PKHeX 源码目录，程序原地读取。程序图标是原创的。
- **宝可梦、招式、特性、道具的中文名以神奇宝贝百科（wiki.52poke.com）的简体版本为准。** 详见下文"名字和数据"。

## 结构

```
app/                Tauri 2 + React 19 + TypeScript + Vite + Tailwind v4 + shadcn/ui（radix-nova，lucide 图标）
  src/lib/api.ts    后台请求的类型和封装
  src/lib/store.ts  zustand 状态；开发版自动换后台的逻辑（devUpdateBackend）
  src/views/        首页、宝可梦编辑、盒子、背包、训练家、各种对话框
  src/assets/app-icon.svg  唯一的图标源文件
  src-tauri/        很薄的 Rust 层：拉起后台进程、按行转发 JSON、没保存时拦住退出
sidecar/            C# 后台进程（net10.0）。Api.cs 的 Dispatch 列出所有请求方法
src/Core/           后台和旧版界面共用的 C# 代码
  Session.cs        打开/保存存档、自动备份、找 DeSmuME 和 mGBA 的存档
  DeSmuMEMonitor.cs 判断模拟器是不是正在玩这个存档
  Gen3Rom.cs        读三代改版 ROM（招式、特性、道具、种族数据、文字编码）
  Gen3Hack.cs       三代改版存档里的宝可梦
  HackMap.cs        改版编号 → 官方名字的对照表（src/Resources/hacks/*.json）
  FanNames.cs       民间译名 → 官方编号（对照表之外的兜底）
  Names.cs          官方中文名（PKHeX zh-Hans，再加上按百科改正的道具名）
  Gen4ChineseCodec.cs  白金汉化版码表（src/Resources/pt_zh_table.txt）
  AppData.cs        数据文件夹 ~/Library/Application Support/PKHeXtra
src/                旧版 Avalonia 界面，只留着备用，不再开发
tools/hackmap/      核对改版对照表的工具
packaging/make-icon.sh  从 SVG 重新生成 app/src-tauri/icons/*
```

请求格式：`{"id":1,"method":"open","params":{...}}`，一行一个。响应是 `{"id":1,"result":...,"dirty":bool}`，出错时带 `error`。`Api.IsConcurrent` 里列出的方法可以并发，其余方法按顺序执行。

## 常用命令

需要 `brew install dotnet`（SDK 11 可以编译 net10.0）、Rust、Node + pnpm。
脚本会自己设置 `DOTNET_ROOT=/opt/homebrew/opt/dotnet/libexec`。单独运行 net10 程序时要加 `DOTNET_ROLL_FORWARD=Major`。

```sh
./dev.sh                    # 编译后台 + 打开开发版窗口（用户平时就是这样开着的，日志在 dist/dev.log）
./dev.sh sidecar            # 只重新编译后台，输出到 dist/dev-sidecar/<时间>/，current 链接指向最新一份
./build-app.sh [--install]  # 打包 dist/PKHeXtra.app；--install 会替换 /Applications 里的版本
./packaging/make-icon.sh    # 改了 app-icon.svg 之后跑（需要 Chrome）
python3 -I tools/hackmap/check.py "<改版.gba>" [对照表.json]   # 只读，不改 ROM
```

检查：
- 前端：`cd app && pnpm exec tsc --noEmit`
- Rust：`cd app/src-tauri && cargo check`
- C#：`dotnet build sidecar/PKHeXMac.Sidecar.csproj -o <临时目录>`。输出不要放进 `dist/dev-sidecar`，否则开发版会马上换上它。
- 单独测后台（注意隔离 HOME）：

```sh
printf '{"id":1,"method":"listSaves","params":{}}\n' | HOME=<临时目录> DOTNET_ROLL_FORWARD=Major dotnet <输出目录>/pkhex-sidecar.dll
```

## 开发版怎么生效

- 进程是 `app/src-tauri/target/debug/PKHeXtra`，后台是它下面的 `dotnet .../dist/dev-sidecar/<时间>/pkhex-sidecar.dll`。
- **前端**（`app/src`）：改了马上热更新。页面刷新后会接上后台里还开着的存档，没保存的修改不会丢。
- **C#**：跑 `./dev.sh sidecar`。
  - 有存档开着、而且没有没保存的修改时，窗口会在 4 秒左右自动换上新后台，并回到原来的位置。
  - 停在首页时，下次回到首页或打开存档时才换。
  - 有没保存的修改时不会换，要等用户保存。
  - 用 `ps` 看后台进程的路径，就能确认有没有换上。
- **Rust / Tauri 配置 / 图标**：开发版会整个重启，见"硬性规则"。改 Cargo 包名这类会改变可执行文件路径的改动，先停掉 `./dev.sh`，改完再重新启动。
- 调试：开发版里 `window.__pk` 能直接调用 store 和 api。设置环境变量 `PKHEX_EVAL_FILE=<某个 .js>` 后，这个文件一改就会在页面里执行一次（只在 debug 构建里有）。

## 名字和数据

- 官方中文名用 PKHeX 自带的 zh-Hans，和神奇宝贝百科简体一致。只有道具有 9 处不同，已在 `Names.ItemFixes` 里改正。
  - 去百科核对时请求 `/zh-hans/...` 页面。默认地址显示的是繁体用词，不能直接用。
- **三代改版的名字对应只看 `src/Resources/hacks/<改版>.json`。**
  - 表里按编号写死每一条 `[改版名, 官方名]`。空字符串表示改版自创，没有官方对应。
  - 只有 ROM 里同一编号的名字和表里一致时，才用表里这一条。
  - 改了表必须跑 `tools/hackmap/check.py`，结果要是 0 个问题。
  - 核对用的数据：pret/pokeemerald 里每个原版编号的效果，以及 pokeemerald-expansion 里各代官方招式的威力、属性、命中、PP。
- **不要凭名字或属性猜对应关系。** 改版会把一个招式换成同属性的另一个招式（例如 无理取闹 → 诡计），民间译名也会撞上别的官方名（改版的"报复"其实是 Payback）。这里出过错：只按属性判断就宣布"全部修好"，结果是错的。声称完整之前，先用数据完整核对一遍。

## 存档和模拟器的细节

- **DeSmuME**：`.dsv` 末尾有 DeSmuME 自己的文件尾，保存时要原样保留。
  - 存档目录：`~/Library/Application Support/DeSmuME/<版本>/Battery/`。
- **mGBA**：最近玩过的游戏在 `~/.config/mgba/qt.ini` 的 `[mru]` 段，非 ASCII 字符写成 `\xHHHH`。
  - 存档就在 ROM 旁边，和 ROM 同名的 `.sav`。
  - 游戏 Shutdown 之后，mGBA 仍然映射着 `.gba`，不能据此判断"正在玩"。
- 模拟器正在玩这个存档时保存，修改会被模拟器覆盖，所以要拦住或提醒。判断逻辑在 `DeSmuMEMonitor.cs`。
- **三代改版**（例如 漆黑的魅影，基于绿宝石）：数据从存档旁边同名的 `.gba` 读。
  - 宝可梦只存特性的"第几个"那一位。要给宝可梦一个它本来没有的特性，就得改 ROM 里这个种族的第二特性。原版 ROM 先备份到 `Backups/ROM 原版/`；列出和撤销 ROM 修改，都是和这份备份比对。
  - PKHeX 写入改版新增的种族时会把队伍数改小（它把这些种族当成 0），`Session` 会通过反射把队伍数改回去。
  - 究极绿宝石的存档格式被改过，不支持。
- **四代**：白金汉化版用 `pt_zh_table.txt` 码表。魂银汉化版的码表未知，中文昵称会显示成乱码。不改昵称就不会动那些字节。
- **五代起**：文字是 Unicode，没有码表问题。

## 前端约定

- 用 `components/ui` 里已有的 shadcn 组件，按 shadcn 的写法来：
  - 颜色用语义色，不写死颜色值；
  - 间距用 `gap-*`，不用 `space-*`；
  - 按钮里的图标用 `data-icon`。
- 颜色变量在 `app/src/index.css`。界面只有深色主题。
- 界面文字用简体中文，说人话，游戏术语按百科的叫法。

## 提交

- 在 `tauri-ui` 分支上开发。`main` 是 Avalonia 旧版，留作回退。
- 提交信息用中文：第一行写做了什么，正文写为什么。
- 构建产物（`dist/`、`target/`、`bin/`、`obj/`、`app/src-tauri/binaries/`）不要提交。
- `app/src-tauri/icons/` 要提交：它们由 `make-icon.sh` 生成，打包时不会重新生成。
