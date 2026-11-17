# Nearby Chest Crafting / 附近箱子制作

版本 **1.2.0**，适用于 Terraria 1.4.4 / tModLoader。打开原版背包制作栏，即可使用附近储物设施中的材料。

- 未上锁的世界箱子。
- Magic Storage：范围内有权限访问的存储核心及其连接的材料。
- Smart Sort Storage 0.1.5+：范围内属于自己角色的分类箱。

默认搜索范围为 36 格，可通过 tModLoader 原生模组设置调整为 8～100 格。制作栏、配方图标和交互沿用原版，功能开关和范围使用标准设置控件，提供中英文翻译。

## Magic Storage

启用 Magic Storage 后，站在存储核心附近打开背包即可制作。无需先打开魔法存储界面。仍需满足工作台、环境等配方条件；本模组提供材料，不自动提供制作站。

访问权限和材料扣除通过 Magic Storage 的原生安全检查与取料接口处理。存储核心必须位于搜索范围内。Magic Storage 为可选搭配，验证版本为 **0.7.0.11**；缺少所需接口时会停用该集成并记录日志。

联机时，房主和所有玩家应启用同一版本。服务器确认取料后才生成产物；重复请求复用回执，取消制作返还已取材料。背包满时，剩余材料保存在角色的待返还队列中。

## 下载与构建

- [Steam 创意工坊](https://steamcommunity.com/sharedfiles/filedetails/?id=3792716757)
- [1.2.0 安装包](Downloads/NearbyChestCrafting-1.2.0.zip)
- [版本与 SHA-256 清单](Downloads/manifest-1.2.0.json)

将安装包中的 `.tmod` 放入游戏“打开模组文件夹”所指向的目录，然后重新加载模组。

构建源码时，把此文件夹放入 `ModSources`，安装 Magic Storage 和 Smart Sort Storage 0.1.5+ 供弱引用解析，使用 tModLoader 的“构建并重新加载”。它们是运行时可选依赖。本发布包使用 tModLoader **2026.9.3.1** 构建。

## 验证

2026-11-17，在隔离存档下运行 tModLoader 的实际模组代码：

- Magic Storage 0.7.0.11、SerousCommonLib 1.0.6.2、Smart Sort Storage 0.1.5 同时加载，**22 项检查通过**。覆盖中文设置、范围与权限、材料不足、批量取料导致槽位重排、重复请求、保存回执、混合箱子取料、原版配方发现、单人制作和联机数据包往返制作。
- 仅加载 Nearby Chest Crafting，**12 项回归检查通过**。覆盖配方组、材料混用、不完整及重复回执、竞争取料、取消后的返还和关闭功能。

测试源码见仓库的 `tests/NearbyMagicTests` 与 `tests/NearbyChestCraftingTests`。联机测试在单进程内切换客户端与服务器状态并传递实际序列化数据包，尚未进行两台电脑的联机实测。
