# PKHeXtra

基于 PKHeX.Core 26.10.18（和 Windows 版 PKHeX.exe 同一个核心库）的 Mac 宝可梦存档编辑器，原来叫 PKHeX Mac。

## 结构
```
app/            界面：Tauri 2 + React 19 + TypeScript + Tailwind v4 + shadcn/ui
  src-tauri/    很薄的一层 Rust：拉起后台进程，转发请求，没保存时拦一下退出
sidecar/        后台进程（C#）：一行一个 JSON 的请求/响应，所有存档逻辑都在这里
  Core/         存档、汉化码表、改版 ROM、名字、DeSmuME 检测……
  Resources/    白金汉化码表、改版名字对照表（编译进程序）
tools/hackmap/  核对改版名字对照表的工具
packaging/      生成程序图标、准备图片资源
vendor/PKHeX/   上游 PKHeX 子模块（固定版本，提供图片）
```
界面 → `invoke("rpc", {method, params})` → Rust → 后台进程的 stdin；响应从 stdout 回来，
每条响应都带 `dirty`（有没有没保存的修改）。

## 能做什么
- 打开 DeSmuME 的 `.dsv`（会保留 DeSmuME 文件尾），以及 PKHeX 能识别的其它存档；也可以直接把文件拖进窗口
- 队伍和盒子：拖动移动/交换（拖到箭头上换盒子）、新建、删除、复制粘贴、导入/导出 `.pk*`、撤销对某一只的修改
- 编辑：种类、形态、昵称、等级/经验、性格、特性、持有物、性别、闪光、精灵球、亲密度、个体值/努力值、招式/PP 提升、初训家，一键养成
- 背包：添加道具、改数量、放入全部道具、批量改数量、排序、清空
- 训练家：名字、金钱、代币、BP、游戏时间
- 合法性检查（中文或英文报告）
- 界面可以切换简体中文 / English，宝可梦、招式、特性、道具的名字也跟着换
- DeSmuME 正在玩这个存档时提醒；每次保存前自动备份原存档到 `~/Library/Application Support/PKHeXtra/Backups`

## 宝可梦图片
应用内置 PKHeX 的宝可梦、异色、道具和精灵球图片，安装后直接显示，不用下载或选择图片目录，离线也能使用。

图片来源为 `vendor/PKHeX` Git 子模块，版本由主仓库固定。开发版自动读取子模块里的
`PKHeX.Drawing.PokeSprite/Resources/img`；打包时把整个图片目录复制到
`PKHeXtra.app/Contents/Resources/Sprites`，同时保留来源说明和上游许可证。

克隆时可以用 `git clone --recurse-submodules <本仓库地址>`。`dev.sh` 和 `build-app.sh`
也会自动初始化尚未下载的子模块；只有开发和打包需要这一步，应用运行时不联网获取图片。
更新图片时在子模块中切换到所需提交，并提交主仓库的子模块引用变更。

## 汉化版说明
- 《白金 简体中文版》：用 `sidecar/Resources/pt_zh_table.txt` 码表读写中文名字。这张码表来自中文修改器 pokesavplat 的 `data.dat`（表名 Pl）。
- 《魂银中文版》等其它四代汉化版：码表不同，中文昵称会显示成乱码。不改昵称就不会动这些字节，其它修改不受影响。
- 五代（黑2 等）：文字本来就是 Unicode，中文名字正常显示。
- 三代改版（漆黑的魅影）：改版里的招式/特性/道具名字和编号跟官方不一样。`sidecar/Resources/hacks/漆黑的魅影.json` 按编号写死了每一条对应的官方名字（以神奇宝贝百科为准），搜索官方名字靠它。改了这个文件后用 ROM 核对一遍（只读，不改 ROM）：

  ```sh
  python3 -I tools/hackmap/check.py "<漆黑的魅影.gba>"
  ```

## 打包
```sh
./build-app.sh            # 生成 dist/PKHeXtra.app
./build-app.sh --install  # 同时装到 /Applications，换掉改名前的 PKHeX Mac.app（开着时会拒绝）
./packaging/make-icon.sh  # 改了图标（app/src/assets/app-icon.svg）后重新生成 app/src-tauri/icons，需要 Chrome
```
编译需要：`brew install dotnet`（SDK 11 可以编译 net10.0）、Rust、Node + pnpm。
打包出来的 .app 什么都自带（后台是自带 .NET 运行时的单个可执行文件），别的 Mac 上不用装 dotnet；目前只打 Apple 芯片（arm64）版本。

## 开发
```sh
./dev.sh          # 编译后台 + 打开开发版窗口
./dev.sh sidecar  # 只重新编译后台（C#）
```
- 界面（app/src）改了马上生效；页面刷新后会接着显示后台里还开着的存档，没保存的修改不会丢。
- 后台改了之后（`./dev.sh sidecar`），开发版窗口在没有没保存的修改时自动重新打开存档、换上新版，回到原来的位置。
- Rust（app/src-tauri/src）改了开发版会自动重启，没保存的修改会丢。
开发版里 `window.__pk` 能直接调用 store 里的操作；设置环境变量 `PKHEX_EVAL_FILE=<某个 .js>` 后，
这个文件一改就会在页面里执行一次（只在 debug 构建里有）。
