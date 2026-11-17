# 又是类魂？—— 弹反！

**版本 1.2.0 · Worst Class Ever 1.0.2**

[Steam 创意工坊](https://steamcommunity.com/sharedfiles/filedetails/?id=3840971156) · [下载本地安装包](Downloads/SoulsAgain-1.2.0.zip) · [完整玩法说明](README.txt) · [验证范围](VALIDATION.txt)

老师的粉笔飞过来了，你还在躲？试试看准时机，一个右键格挡。

## 怎么玩

- **鼠标右键**：学生面对攻击方向，在命中前约 0.18 秒内起手，可以精确格挡。每次按下最多挡一次，长按不会刷新窗口。
- **F2**：按住打开原版手势轮盘，移动鼠标选择，松开确认。可选普通招架、以下犯上、双手交叉、双手鄙视，判定效果相同，选择自动保存在本机。
- 招架期间移动速度为正常的 60%，松手和成功格挡都有收招代价。
- 招架失败会受到原版眩晕，起身后以正常速度的 65% 移动一秒。没有招架时被击晕，不追加这段减速。
- 可以格挡粉笔、挥击、剑气、板擦，以及老师发射的电击弹。香蕉皮、抓捕、惩罚柱不属于格挡范围。
- 弹反生效时，学生右键优先用于招架，会替代原版右键的道具副操作。

## 把攻击弹回去

精确格挡后，远程攻击会沿直线飞向攻击者当时的位置，命中老师造成一秒眩晕；老师可以移动躲开，墙壁也能挡住反弹物。近距离挥击被招架后直接反震老师。

已经处于眩晕的老师不会被追加或延长眩晕。老师受击使用原版眩晕消息同步，反弹飞行特效和自定义手势由安装模组的玩家显示。

## 安装与联机

订阅创意工坊，或退出游戏后将安装包里的 `SoulsAgain` 文件夹放到游戏根目录的 `Mods` 文件夹，在模组菜单启用并重启游戏。

房主与想使用弹反的学生安装同一版本即可，其他玩家可不安装。进房后看到“又是类魂？已启用”说明已确认房主支持。自动识别支持 Steam 房间和 UOS/UTP 中继房间。

未安装的玩家看不到自定义手势和反弹飞行效果，判定由房主统一执行。如果同时使用要求全员安装的模组，仍需满足那款模组的要求，例如“认真听讲！”。

## 构建与测试

需要 .NET SDK 8 和游戏 1.0.2。游戏程序集、学生网格和预制体均从使用者自己的游戏安装读取，仓库不分发游戏资产。

从仓库根目录运行，将 `ManagedDir` 改为自己的游戏程序集路径：

```powershell
dotnet build SoulsAgain/Source/SoulsAgain.csproj -c Release -p:ManagedDir="D:\steam\steamapps\common\Worst Class Ever\Worst Class Ever_Data\Managed"
dotnet run --project SoulsAgain/Source/Tests/RulesTests.csproj -c Release
```

构建产物位于 `Source/bin/Release/netstandard2.1/SoulsAgain.dll`。退出游戏后，将 DLL 与 `Package` 中的清单、音效及许可证一起安装到 `Mods/SoulsAgain`。

独立规则测试包含 10,030 项检查；发布版本还通过了 54 项游戏内检查。跨两台电脑的完整对局、高延迟和第三方学生模型兼容性仍需实测。详见 [VALIDATION.txt](VALIDATION.txt)。

## 文件结构

| 目录 | 内容 |
| --- | --- |
| `Source` | C# 源码、项目文件及独立规则测试 |
| `Package` | 与已发布 1.2.0 一致的 DLL、清单、音效和许可证 |
| `Downloads` | 可直接安装的 1.2.0 压缩包 |
| `Workshop` | 已发布的文案、封面、条目 ID 和发布元数据 |
| `docs` | 原版手势轮盘及招架动作预览 |

[release-manifest.json](release-manifest.json) 记录发布文件和安装包的 SHA-256。

## 界面与动作

![原版手势轮盘](docs/gestures.png)

![双手交叉招架](docs/cross-guard.png)

## 音效来源

音效来自 [Kenney Impact Sounds](https://kenney.nl/assets/impact-sounds)，CC0，许可随包附在 [KENNEY-LICENSE.txt](Package/KENNEY-LICENSE.txt)。格挡、失败格挡和接粉笔使用不同的短促音效。
