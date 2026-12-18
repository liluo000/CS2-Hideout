# 藏猫行动 4.1.3 的组件来源

本地构建日期为 2026-12-18。4.1.3 在 4.1.2 的基础上修复了私房记分、换边与组队、邀请、窗口状态和组件部署问题，并增加了回归测试。此包随附完整的藏猫行动应用源码、构建脚本、对应的人机模块源码及 GNU AGPL v3 文本。各上游组件仍保留原作者、许可声明和例外条款。

## 人机组件

- [ed0ard / CS2-Bot-Improver](https://github.com/ed0ard/CS2-Bot-Improver/tree/bbbad35fb7e86988aee11149ed749dc47ce3ebaa) 对应 v1.4.10。Windows 原包 [CS2BotImprover.zip](https://github.com/ed0ard/CS2-Bot-Improver/releases/download/v1.4.10/CS2BotImprover.zip) 的 SHA-256 为 `8f6013be680236e47ff984e85ca9f6d06224e9f6cde2a293df7296639028b515`。
- [上游许可](https://github.com/ed0ard/CS2-Bot-Improver/blob/v1.4.10/LICENSE) 附在 LICENSE。原项目单独许可的 Panel 代码、面板程序、配置模板和游戏本体未整合到本程序。桌面交互和开局控制由藏猫行动实现。
- `upstream/source-map.json` 记录 9 个组件的完整提交与仓库。源码按组件放在 `upstream`。另含主仓库的 RoundDamageRecap.cs、Commands.txt、中文说明。仅采用 Commands.txt 中的战队列表作为复制素材，内置操作经固定白名单处理。
- `pack-core.ps1` 从固定版本依赖中选择 addons 和四个 botprofile.vpk，排除面板、游戏根配置和调试符号。6 个插件直接编译自随附源码，即 BotState、BotAimImprover、BotBuy、NadeSystem、BotRandomizer、RoundDamageRecap。余下文件取自上游 Windows 包，其中包括 BotAI、BotControllerImpl、BotHiderImpl 和原生模块。Core.zip 为程序嵌入资源，Core.sha256 用于检查完整性。不同编译器和压缩库可能生成不同哈希。
- 原生项目来自 XBribo 的 [BotController](https://github.com/XBribo/CS2-Bot-Controller)、[BotHider](https://github.com/XBribo/CS2-Bot-Hider)、[BotVision](https://github.com/XBribo/CS2-Bot-Vision)。若自行构建原生模块，请按各仓库的构建说明和子模块版本操作。前两者使用 [cs2_sdk b221ee0](https://github.com/XBribo/cs2_sdk/tree/b221ee06cb77035cbae6a6b2b8bdf72f2db4fffb)，后者使用 [cs2_sdk c28a272](https://github.com/XBribo/cs2_sdk/tree/c28a27257c7e44f77d60412099cbf840757470e5)。本包的桌面和托管插件构建无需下载这些 SDK。
- 感谢 ed0ard、XBribo、YuGeYu 和各上游作者。完整名单、项目地址和说明见 [上游文档](https://github.com/ed0ard/CS2-Bot-Improver/blob/v1.4.10/docs/README.zh-CN.md)。

## 加载框架和运行时

[Metamod:Source](https://github.com/alliedmodders/metamod-source)、[CounterStrikeSharp](https://github.com/roflmuffin/CounterStrikeSharp) 与 [Microsoft .NET](https://github.com/dotnet/runtime/tree/v10.0.3) 随上游运行环境提供。相关源码和许可按各项目发布。Core.zip 的 addons/counterstrikesharp/dotnet 中保留 LICENSE.txt 与 ThirdPartyNotices.txt。

工坊地图由各作者在 Steam 分发，程序仅提供入口和操作提示。游戏和 Steam 为用户独立安装的产品。
