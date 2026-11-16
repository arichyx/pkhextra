# PKHeX Mac

基于 PKHeX.Core 26.10.18（和 Windows 版 PKHeX.exe 同一个核心库）的 Mac 原生宝可梦存档编辑器，界面是 Avalonia。

## 能做什么
- 打开 DeSmuME 的 `.dsv`（会保留 DeSmuME 文件尾），以及 PKHeX 能识别的其它存档
- 队伍和盒子：查看、修改、新建、删除、复制粘贴、导入/导出 `.pk*`
- 编辑：种类、形态、昵称、等级/经验、性格、特性、持有物、性别、闪光、精灵球、亲密度、个体值/努力值、招式/PP 提升、原训练家
- 背包：添加道具、改数量、获得全部道具、排序、清空
- 训练家：名字、金钱、游戏币、BP、游戏时间
- 合法性检查（中文报告）
- 每次保存前自动备份原存档到 `~/Library/Application Support/PKHeXMac/Backups`

## 汉化版说明
- 《白金 简体中文版》：用 `src/Resources/pt_zh_table.txt` 码表读写中文名字。这张码表来自中文修改器 pokesavplat 的 `data.dat`（表名 Pl）。
- 《魂银中文版》等其它四代汉化版：码表不同，中文昵称会显示成乱码。不改昵称就不会动这些字节，其它修改不受影响。
- 五代（黑2 等）：文字本来就是 Unicode，中文名字正常显示。

## 重新打包
```sh
./build-app.sh            # 生成 dist/PKHeX Mac.app
./build-app.sh --install  # 同时装到 /Applications
```
需要 `brew install dotnet`（SDK 11 可以编译 net10.0 目标）。打包出来的 .app 自带运行时。
