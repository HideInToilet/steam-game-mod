# Steam Game Mods

Steam 游戏模组源码集合，每个模组使用独立文件夹。

## 认真听讲！ / AttentiveClass

- 源码、构建说明及预览：[AttentiveClass](AttentiveClass/)
- 版本：1.4.5
- 平台：Worst Class Ever / 我带过的最差一届 1.3.0（构建 27248509 已验证）
- [Steam 创意工坊](https://steamcommunity.com/sharedfiles/filedetails/?id=3839479879)
- [1.4.5 安装包](AttentiveClass/Downloads/AttentiveClass-1.4.5.zip)

把四六级词汇和古诗词搬进课堂。老师完整写完板书后可以点名，题目从本节已学内容中随机抽取；英语四选一，古诗词给上句、三选一下句。F4 打开原版风格的课堂设置，房主可以调整答题时间、书写时间和冷却等规则，保存后同步全房间。

## 又是类魂？ / SoulsAgain

- 源码、构建说明及预览：[SoulsAgain](SoulsAgain/)
- 版本：1.3.5
- 平台：Worst Class Ever / 我带过的最差一届 1.3.0（构建 27248509 已验证）
- [Steam 创意工坊](https://steamcommunity.com/sharedfiles/filedetails/?id=3840971156)
- [1.3.5 安装包](SoulsAgain/Downloads/SoulsAgain-1.3.5.zip)

美术课画板可用时，右键优先翻页。学生按右键精确格挡老师攻击，反弹远程攻击命中老师后造成一秒眩晕。F2 使用原版轮盘选择招架手势；默认 F5 或 Esc 暂停菜单「招架设置」打开设置，可调整招架窗口、移动代价、反弹开关、老师眩晕、招架体力条、个人成功音效及设置快捷键（支持自定义或关闭）。公开房需全员启用同版模组，私人房由房主和使用弹反的学生安装同一版本即可。

## Nearby Chest Crafting / 附近箱子制作

- 源码：[NearbyChestCrafting](NearbyChestCrafting/)
- 版本：1.2.1
- 平台：Terraria / tModLoader 1.4.4
- [Steam 创意工坊](https://steamcommunity.com/sharedfiles/filedetails/?id=3792716757)

在附近未上锁的世界箱子中直接取用材料制作物品。支持 Magic Storage：站在存储核心附近，可在原版制作栏使用连接的存储材料，并检查访问权限。默认范围 36 格，可配置为 8～100 格，支持单人和多人确认取料，以及 Smart Sort Storage 0.1.5+。

### 构建与发布

1. 将 `NearbyChestCrafting` 文件夹复制到 tModLoader 的 `ModSources` 目录。Windows 默认目录为 `%USERPROFILE%\Documents\My Games\Terraria\tModLoader\ModSources`。
2. 启动 tModLoader，进入创意工坊中的模组源码页面，选择该模组并点击“构建并重新加载”。
3. 验证游戏中的模组功能后，点击“发布”，检查预览图和更新说明，使用“更新现有模组”更新 Workshop 条目 `3792716757`。

每次发布更新前递增 `NearbyChestCrafting/build.txt` 中的版本号，并更新 `changelog.txt`。游戏内图标 `icon.png` 为 80×80，Workshop 预览图 `icon_workshop.png` 为 512×512。

### 源码同步

在游戏的 `ModSources` 中修改源码后，将该模组文件夹同步至此仓库，再提交和推送。GitHub 源码同步与 Steam Workshop 发布是两个独立步骤。
