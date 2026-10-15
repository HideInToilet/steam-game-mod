# Steam Game Mods

Steam 游戏模组源码集合，每个模组使用独立文件夹。

## Smart Sort Storage / 智能分类仓储

- 源码与使用说明：[SmartSortStorage](SmartSortStorage/)
- 版本：0.1.4
- [Steam 创意工坊](https://steamcommunity.com/sharedfiles/filedetails/?id=3820089443)
- 平台：Terraria 1.4.4.9 / tModLoader v2026.08.3.0

分类箱按所选类别接收物品并自动显示类别名称，默认120格。随身中转箱可将物品送入当前世界中这个角色的分类箱，并显示该物品的已有总量。支持14种分类、中英文界面及服务器处理的存取流程。

自动化验证入口：[Test-SmartSortStorage.ps1](scripts/Test-SmartSortStorage.ps1)。测试在独立存档目录中运行。

## Nearby Chest Crafting / 附近箱子制作

- 源码：[NearbyChestCrafting](NearbyChestCrafting/)
- 版本：1.1.2
- 平台：Terraria / tModLoader 1.4.4
- [Steam 创意工坊](https://steamcommunity.com/sharedfiles/filedetails/?id=3792716757)

在附近未上锁的世界箱子中直接取用材料制作物品。默认搜索范围为 36 格，可配置为 8～100 格，支持单人和多人游戏。

推荐同时订阅 [智能分类仓储](https://steamcommunity.com/sharedfiles/filedetails/?id=3820089443) 和 [附近箱子制作](https://steamcommunity.com/sharedfiles/filedetails/?id=3792716757)：从智能分类仓储 0.1.4 / 附近箱子制作 1.1.2 起，范围内自己的分类箱全部120格可直接提供制作材料。两个模组也可独立使用。

### 构建与发布

1. 将 `NearbyChestCrafting` 文件夹复制到 tModLoader 的 `ModSources` 目录。Windows 默认目录为 `%USERPROFILE%\Documents\My Games\Terraria\tModLoader\ModSources`。
2. 启动 tModLoader，进入创意工坊中的模组源码页面，选择该模组并点击“构建并重新加载”。
3. 验证游戏中的模组功能后，点击“发布”，检查预览图和更新说明，使用“更新现有模组”更新 Workshop 条目 `3792716757`。

每次发布更新前递增 `NearbyChestCrafting/build.txt` 中的版本号，并更新 `changelog.txt`。游戏内图标 `icon.png` 为 80×80，Workshop 预览图 `icon_workshop.png` 为 512×512。

### 源码同步

在游戏的 `ModSources` 中修改源码后，将该模组文件夹同步至此仓库，再提交和推送。GitHub 源码同步与 Steam Workshop 发布是两个独立步骤。
