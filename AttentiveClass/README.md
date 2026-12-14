# 认真听讲！—— 把单词和古诗词搬进课堂

**版本 1.4.5 · Worst Class Ever 1.3.0（构建 27248509）**

本版适配美术课，保留原版黑板书写效果、课堂设置和答题弹窗。点名时按返回键不会误交卷。联机前请全员更新到 1.4.5。

英语模式黑板板书显示全部 5,741 词的标准国际音标（点名弹窗不显示）。按 R 换词时同一节课内优先选未出现的词，答对错题后会逐步降低复习频率。

[Steam 创意工坊](https://steamcommunity.com/sharedfiles/filedetails/?id=3839479879) · [下载本地安装包](Downloads/AttentiveClass-1.4.5.zip) · [完整玩法与配置说明](README.txt) · [验证范围](VALIDATION.txt)

上课不听讲？老师要点名提问了。

老师在黑板上写单词，也能写古诗词。写满后获得一次点名机会，学生要在限定时间内选出正确答案，答错就上惩罚柱。

## 怎么玩

- **E**：写板书，默认 3 秒写满。写满后继续按住仍能回体力。
- **G**：瞄准学生点名，默认冷却 20 秒；随机考本节课完整写过的内容，默认 5 秒后统一判定。
- **1—4**：英语模式看英文、选中文释义。
- **1—3**：古诗词模式给上句、选下一句。题库包含 2082 组上下句。
- **R**：靠近黑板换内容，默认共享冷却 25 秒。
- **H**：打开或收起错题本，答错内容在之后换题时更容易再出现。
- **F4**：打开课堂设置。房主可切换课堂内容，调整难度、时间、冷却、人机正确率和错题复习频率，保存后全房间同步。

提问期间板书隐藏，老师可移动和抓捕，但不能写板书回体力。切换课堂内容或难度后，需要重新积累本节已学内容。

## 安装与联机

可以通过创意工坊订阅，或退出游戏后，将安装包里的 `AttentiveClass` 文件夹复制到游戏根目录的 `Mods` 文件夹，再启用并重启游戏。

房主和所有玩家需要安装同一版本。工坊更新后等待 Steam 下载完成并重启游戏；手动安装的本地包需要自行覆盖更新。模组会核对版本及学习资料，不一致时提示并限制课堂技能。

## 构建与测试

需要 .NET SDK 8 和已安装的游戏。游戏程序集由使用者自己的安装提供，仓库不分发这些程序集。

从仓库根目录运行，将 `GameDir` 改为自己的游戏安装路径：

```powershell
dotnet build AttentiveClass/Source/AttentiveClass.csproj -c Release -p:GameDir="D:\steam\steamapps\common\Worst Class Ever"
dotnet run --project AttentiveClass/Source/Tests/Tests.csproj -c Release -- AttentiveClass/Package/vocabulary.json AttentiveClass/Package/poetry.json
```

构建产物位于 `Source/bin/Release/netstandard2.1/AttentiveClass.dll`。退出游戏后，将该 DLL 与 `Package` 中的清单、两份学习资料和许可证一起安装到 `Mods/AttentiveClass`。

测试程序包含 72,329 项规则与数据断言。在 1.3.0 本地私人房验证了美术课板书、点名资格和原版答题弹窗。详见 [VALIDATION.txt](VALIDATION.txt)。

诗词准备脚本依赖 `opencc-python-reimplemented`，可从仓库根目录运行：

```powershell
python -m pip install opencc-python-reimplemented
python AttentiveClass/Source/Tools/prepare_poetry.py
```

下载的原始资料保存在 `AttentiveClass/.cache/poetry`，处理后的诗句和许可证写入 `Package`。脚本下载上游当前数据；联机应统一使用同一份已生成的数据文件。

## 文件结构

| 目录 | 内容 |
| --- | --- |
| `Source` | C# 源码、项目文件、独立规则测试和学习资料准备脚本 |
| `Package` | 1.4.5 模组 DLL、清单、词库和许可证 |
| `Downloads` | 可直接分发的 1.4.5 安装压缩包 |
| `Workshop` | 已发布的工坊文案、封面、条目 ID 和发布元数据 |
| `docs` | 使用游戏原生 UI 渲染的设置面板和古诗词答题预览 |

## 界面预览

以下是游戏 UI 单独渲染的预览，纯色背景用于展示布局，并非教室截图。

![F4 课堂设置](docs/settings.png)

![古诗词三选一](docs/poetry.png)

## 学习资料来源

- 英语：[ECDICT](https://github.com/skywind3000/ECDICT)，MIT 许可，见 [ECDICT-LICENSE.txt](Package/ECDICT-LICENSE.txt)。收录 5741 个经筛选的四六级词汇。
- 古诗词：[Chinese Poetry](https://github.com/chinese-poetry/chinese-poetry)，MIT 许可，见 [POETRY-LICENSE.txt](Package/POETRY-LICENSE.txt)。收录 2082 组唐诗宋词上下句，转为简体并筛除歧义题目。

学习资料经过程序筛选，未逐条人工校勘。上述许可证适用于相应的上游资料。
