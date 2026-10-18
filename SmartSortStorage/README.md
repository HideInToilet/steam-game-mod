# Smart Sort Storage / 智能分类仓储

版本 0.1.5 · tModLoader v2026.08.3.0 / Terraria 1.4.4.9

[Steam Workshop / 创意工坊](https://steamcommunity.com/sharedfiles/filedetails/?id=3820089443) · English / 简体中文

## 使用

1. 在工作台用 **20个木材 + 2个铁锭或铅锭** 制作「分类箱」。
2. 在背包中右键分类箱，选择类别，然后放置。选择会用于随后放置的分类箱；箱子标题、悬停文字和地图名称都会显示类别。
3. 右键打开箱子。拿起物品后点击箱内格子即可存入；空手点击格子取出一整叠。Shift 点击箱内物品直接收入背包，Shift 点击背包物品存入箱子，收藏物品会被快捷存入跳过。
4. 在工作台用 **1个分类箱 + 3颗坠落之星 + 5个铁锭或铅锭** 制作「随身中转箱」。
5. 将中转箱放在背包中右键打开，或拿在手上使用。拿起要投放的物品，界面会显示它的类别、当前世界中这个角色存储的同类物品总数，以及对应分类箱数量。点击投放格即可发送，也支持 Shift 点击背包物品。

中转覆盖当前世界，无需距离或电线连接。归属跟随角色的持久标识；同一角色重进世界仍可使用自己的箱子。每种类别可以放置多个箱子，中转优先补满已有堆叠，再使用空格。

## 箱子操作

界面采用原版箱子格子与文字按钮，显示在背包下方，每页40格。右侧提供：

- **全部取出**：将所有页面的物品收入背包，放不下的部分留在箱内。
- **全部存入**：存入符合分类的背包物品，保留快捷栏和收藏物品。
- **快速堆叠**：存入箱内已有的物品种类，跳过收藏物品。
- **补充物品**：从箱内补足背包已有的堆叠，不额外占用空格。
- **排序物品**：合并可堆叠物品，按物品种类整理所有可用格子；关闭扩容后保留额外格子的物品。
- **更改分类**：清空箱子后可用。

按钮说明在鼠标悬停时显示。批量存取按顺序确认，整理时可以停止后续操作；关闭界面会停止后续操作，已发出的操作仍会完成确认。多人游戏中所有玩家和服务端应使用同一版本。

## 分类

分类箱使用青蓝箱体、黄铜包角和三色分类灯；随身中转箱使用紫色手提箱、青色水晶与汇入箭头。背包图标、放置后的分类箱和模组列表图标采用配套像素素材。地上分类箱的锁扣色标显示当前类别。

提供工具、武器、盔甲与时装、饰品、弹药、食物、药水、矿石与金属锭、方块与墙壁、家具与放置物、钓竿与鱼饵、制作材料、钱币和杂物。

每个物品只属于一种类别，依据 tModLoader 的物品属性判定，兼容使用这些属性的模组物品。工具、弹药、装备、食物等明确用途优先于一般的「制作材料」标记。鱼类材料通常进入制作材料，可放置的植物通常进入家具与放置物。中转界面可以预览实际归类。

已有物品的箱子必须先清空，才能在界面中更改分类。普通世界箱子继续使用原版规则；「分类箱」是单独制作的容器。

## 容量与物品保存

服务端配置「三倍箱子容量」默认开启，每箱120格，分为三页，每页40格。关闭后新存入只使用前40格，后80格的已有物品保留且可取出。空箱可挖走，有物品时阻止普通挖掘和爆炸；强制移除容器时会尝试掉落内容物。

空间不足或没有对应箱子时，剩余物品优先退到鼠标，其次尝试放回背包；仍无法接收时保留在「领取暂存物品」队列中，可稍后领取。保存使用 ItemIO，保留模组物品附加数据，并遵守自定义堆叠规则。

## 联机与存档

客户端暂存待投放物品，服务器处理箱内存取并返回结果。每笔新操作具有独立交易标识，同一角色同时只发起一笔存取；世界保存交易回执，角色保存待处理操作与退回队列，重复网络包重放已有结果。恢复旧角色备份后，新操作不会与世界中的旧序号冲突。未收到结果就离开世界时，重新进入原世界后继续确认。

这是基于 Terraria 客户端角色存档的个人箱子归属机制；世界与角色应一起备份。崩溃、单独恢复旧角色或旧世界存档的跨文件一致性不在重复网络包验证范围内。

### 从 0.1.4 及更早版本升级

已有箱子的坐标、类别、归属、全部120格物品与 ItemIO 附加数据保留。单人进入世界时自动为当前角色登记所有权凭证；之后角色存档与世界存档共同保存验证信息。

旧联机世界的首次归属确认由服主完成：玩家加入并尝试打开箱子后，服主在聊天中输入 `/storageowner` 查看待确认的玩家槽位、角色名称和箱子归属 ID，核实后输入 `/storageowner <槽位>`。独立服务器控制台使用相同命令但省略 `/`。只有服务器控制台或引擎识别的服主可确认；新世界和已登记的角色自动验证。恢复缺少新凭证的角色备份时，也可由服主通过此流程重新绑定。

旧版保存的未完成交易继续读取。能确定结果的交易自动恢复；如果旧角色中的交易比世界保留的最后一笔记录更早，暂存物品保持保存，等待核对。服主可输入 `/storagepending` 查看记录：核实物品确实尚未存入后使用 `/storagepending <槽位> return` 返还原暂存物品；确认旧交易已经到账则使用 `/storagepending <槽位> complete` 完成记录。单人可自行使用同样命令。核对前保留角色与世界备份，避免对已经到账的交易重复返还。

English: Existing chests keep their location, category, ownership and all 120 item slots. Single-player ownership upgrades automatically. In existing multiplayer worlds, the host verifies the waiting character with `/storageowner`, then `/storageowner <slot>`; a dedicated server uses the console without the slash. An ambiguous saved legacy transfer remains preserved and can be reconciled with `/storagepending <slot> return|complete` after checking the storage and backups.

## 推荐搭配：附近箱子制作

订阅 [Nearby Chest Crafting / 附近箱子制作](https://steamcommunity.com/sharedfiles/filedetails/?id=3792716757)，即可直接使用附近自己的分类箱材料制作物品。需要智能分类仓储 **0.1.5+** 和附近箱子制作 **1.1.3+**，两个模组也可各自独立使用。

沿用附近箱子制作的启用开关与距离设置（默认36格，可配置8～100格），无需打开分类箱或携带中转箱。全部120格参与制作，关闭扩容后额外格子的已有材料仍可使用。配方仍需满足工作台、熔炉等原有条件。

单人游戏直接扣除箱内材料。多人游戏先由服务器确认分类箱取料，再使用原版制作流程生成成品；等待期间关闭背包、死亡或条件变化时，已取出的材料返还背包，放不下的进入暂存领取队列。待确认取料与已取出的材料会随角色保存，重进原世界可继续确认和领取。

English: Pair Smart Sort Storage 0.1.5+ with [Nearby Chest Crafting 1.1.3+](https://steamcommunity.com/sharedfiles/filedetails/?id=3792716757) to craft from all three pages of your own nearby sorting chests. The configured crafting range applies; both mods remain independently usable.

## 安装与构建

将 `SmartSortStorage.tmod` 放入 tModLoader 的 `Mods` 文件夹，在游戏内启用并重新加载。源码文件夹 `SmartSortStorage` 可放入 `ModSources`，从游戏的模组源码界面构建。

命令行构建（将安装路径与输出路径替换为本机路径）：

```powershell
& '<tModLoader安装路径>\dotnet\dotnet.exe' '<tModLoader安装路径>\tModLoader.dll' `
  -server -build '<源码路径>\SmartSortStorage' -tmlsavedirectory '<独立输出目录>'
```

## 验证

仓库脚本会构建主模组与验证模组，在隔离目录启动实际 tModLoader 服务端，检查分类、跨箱堆叠、容量切换、物品数据往返、重复操作、持久化、箱子归属、距离和远程投放。验证模组完成后退出该测试进程，因此只在脚本生成的测试环境启用。

```powershell
.\scripts\Test-SmartSortStorage.ps1 -TmlPath 'D:\steam\steamapps\common\tModLoader'
.\scripts\Test-SmartSortStorage.ps1 -TmlPath 'D:\steam\steamapps\common\tModLoader' -WithNearbyCrafting
.\scripts\Test-SmartSortStorage.ps1 -TmlPath 'D:\steam\steamapps\common\tModLoader' -NearbyOnly
```

0.1.1 使用引擎统一的界面坐标处理鼠标命中和面板布局。自动化验证覆盖 100%、110%、125%、150%、200% 界面缩放下的全部40个格子与三个翻页按钮。

自动化验证不等同于完整玩家操作验收。待人工检查：分类界面的点击和布局、实际放置后名称、鼠标与 Shift 存取、重进世界、双客户端同时存取及断线重连。建议先在测试世界体验。
