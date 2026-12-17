# 藏猫行动 4.0

**CS2-Hideout** 是一款中文 Windows 桌面工具，用于和 Steam 好友组队玩工坊躲猫猫、经典人机、双人突围、随机武器、无尽生存及感染模式。

[下载 Windows 版](https://github.com/liluo000/CS2-Hideout/releases/download/v4.0.0/CS2-Hideout-4.0-win-x64.exe) · [查看版本与文件校验值](https://github.com/liluo000/CS2-Hideout/releases/tag/v4.0.0) · [工坊躲猫猫](#工坊躲猫猫) · [编译和验证](#编译和验证)

> 增强玩法只供私人房间。工坊和基础人机不需要额外插件。增强模式需要房主已安装匹配版本的 [CS2-Bot-Improver](https://github.com/ed0ard/CS2-Bot-Improver/releases/tag/v1.4.10)。本版已完成桌面和模拟对局测试，尚未完成真实双机联机验证。

适用于 Windows 10 / 11 x64。双击“CS2-Hideout-4.0-win-x64.exe”打开，无需解压源码包或以管理员身份启动。使用本机的 Steam、CS2 和 .NET Framework 4.8。请一次只用一个版本管理私房。

## 第一次和好友玩

1. 队长先退出 CS2。在“好友人机 → 我是队长”选“Bot Improver 增强”，选好地图和阵营。第一次建议选“双人突围”、CT、4 名人机、普通难度。
2. 点“启动增强人机”并确认。Steam 会收到打开所选休闲地图的请求。若停在大厅，从“练习 → 休闲”手动选图。按 M 选约定阵营，等窗口显示“私人房已连接”。开局预设会自动发送一次。
3. 点“复制直连邀请”或按 F8 点“复制邀请”，把包含 connect 的邀请发给好友。若没读到房间地址，回到主面板，按“生成直连邀请”的说明粘贴 status 中的 steamid 行。普通“复制组队消息”只分享方案。
4. 好友可在本工具的“加入好友 → 粘贴好友邀请”确认加入，也可直接打开 CS2 控制台粘贴邀请里的 connect 行。进图按 M 选同一边。好友无需安装本工具和房主的私房插件。
5. 队长按 F8，将人数从 4 加到 5，难度从普通改为困难，点“应用调整”。确认后按 Esc 或 F8 收起。建议在 CS2 中使用全屏窗口或窗口模式。独占全屏可能挡住浮窗。F8 被占用时程序会尝试 Ctrl+F8，以主面板显示的实际按键为准。两种快捷键都被占用时请点击顶部浮窗按钮。
6. 玩完完全退出 CS2，等面板显示未启用，再按常规方式启动游戏。游戏运行时关闭工具会最小化，恢复完成后再退出。

## 对局控制

| 玩法 | 规则 |
| --- | --- |
| 经典人机 | 选 CT 或 T 组队，敌方 1 至 5 名。可以选沙城 II、迷城、小镇、核子危机或远古遗迹。 |
| 双人突围 | 10 关，敌人每两关增加一名，每关增加 5 点生命。失败重试当前关，通关重新计数。也支持其他队伍人数。 |
| 随机武器 | 每轮全场抽取相同装备，从 14 种组合中选取，连续两轮不重复。 |
| 无尽生存 | 每波增加一名敌人，最多 10 名，受地图空位限制。每 5 波一名高血量首领。团灭从第 1 波重来。 |
| 感染模式 | 幸存者用刀、烟和闪躲避追捕 90 秒。被淘汰的真人约 2 秒后加入感染方，人机约 4 秒后复活。 |

突围和生存中，击杀敌方人机额外奖励 $500。存活时可在战斗阶段通过聊天框购买补给。

| 聊天命令 | 花费 | 效果 |
| --- | --- | --- |
| !heal | $1000 | 回复 40 生命，上限 100 |
| !armor | $1500 | 护甲补至 100 |
| !rescue | $2000 | 复活一名阵亡队友，每队每回合一次 |

- F8 浮窗是独立桌面窗口。人数、难度、瞄准和投掷设置由队长发送到本机私房。调整不会主动重开回合。难度主要影响后续生成的人机，现有机器人仍受其档案和 Bot Improver 行为影响。基础人数与实际人数分开显示，突围和生存会在基础人数上追加敌人。调整回执表示插件已处理请求，实际加入人数以右侧房间状态为准。
- “下一关 / 轮”会跳过当前轮次。换阵营、玩法或地图要在主面板确认重新开局，会重置关卡进度。底部“下一张图”可直接选下一图，已连接时会先确认。自动换图默认关闭，开启后突围每次通关、生存每过 10 波、其他模式每 10 回合切图。换图后若有需要请重新复制地址。
- “预设”提供 5 个本地位置，存放在 %LOCALAPPDATA%\HideoutCS2\Profiles。只保存游戏参数，不保存房间地址。载入后可以再编辑，点击应用才影响正在运行的对局。
- 所有房间邀请均由你自行发给好友。CS2BOT 和 H4 字段用于还原选项。实际可加入性取决于 Steam、房间权限和网络。未收到房间地址时请尝试游戏内邀请。

## 组件和恢复

增强模式需要队长已安装 [CS2-Bot-Improver v1.4.10 Windows 版](https://github.com/ed0ard/CS2-Bot-Improver/releases/tag/v1.4.10)，参阅[作者中文说明](https://github.com/ed0ard/CS2-Bot-Improver/blob/v1.4.10/docs/README.zh-CN.md)。4.0 内置本项目的 HideoutRoom 插件，不分发游戏、地图或第三方插件。程序检查 10 个核心 DLL、CounterStrikeSharp API、.NET 10 运行目录和机器人档案。组件检查通过只能说明文件符合预期，游戏更新可能影响实际加载。

确认启动后才备份 game\csgo\gameinfo.gi 为 gameinfo.gi.hideout-v1.bak，并在 SearchPaths 临时添加 overrides 和 Metamod。私房 DLL 和本次会话文件会放在 addons\counterstrikesharp\plugins\HideoutRoom。程序还会在 csgo 下建立本次清理所需的 .hideout-v4- 开头的校验目录。面板通过限当前 Windows 用户的本机命名管道与插件通信，无需配置面板端口，不收集玩家聊天。CS2 和第三方组件仍可按自身设置保存日志或配置。

只在好友私房里使用增强启动。启动参数包括 -insecure -console 及指定地图，不会保存为 Steam 永久启动项。请勿同时使用旧版或其他切换工具。勿将增强启动用于官匹、FACEIT 或其他公开服务器。

- 进图后没有连接时，检查是否用本工具确认过增强启动，地图是否在上述五张之内。在游戏控制台输入 bot_aim 检查上游插件，再用 css_plugins list 检查 HideoutRoom 是否加载。控制台可在“设置 → 游戏”启用。若插件失效，请退出后检查游戏与组件版本。
- 如果 Steam 未响应，3 分钟内未发现游戏进程时会尝试回退。上次异常退出后，请完全关闭 CS2，使用同一版工具点“恢复启动前配置”。程序只恢复能核对归属的文件。其他程序更改过配置或目录时会保留现场，请先核对备份和游戏更新。切回普通模式前确认已恢复，并检查 Steam 中没有自己另设的 -insecure。
- 基础人机无需增强组件。队长在 CS2 大厅邀请好友，人齐后进入“练习 → 休闲”。大家按 M 选同阵营。队长点“复制开局指令”，在自己的练习图按 ~ 粘贴回车重开。之后可按 F8 复制调整指令，手动在控制台粘贴。无实时连接时复制指令不会运行四种额外玩法。基础模式沿用电脑上现有的练习配置。

## 工坊躲猫猫

1. 队长在“我是队长”里选图。地图尚未下载时，点“去工坊订阅”，在 Steam 确认订阅。下载好后切回本工具，按 F5 可重新检查。若 Steam 页面没打开，点左下角编号试试网页。
2. 大家在 Steam 互加好友。点“启动 CS2”，由队长从 CS2 大厅右侧的好友栏邀请队友。点“复制组队消息”只是复制说明和地图链接，须自行发送。好友可以直接在游戏中接受邀请，无须安装本工具。
3. 队长等人齐后，在“开始游戏 → Steam创意工坊地图”中找到左侧的英文图名，若提示模式，内置的五张图选“自定义”。仅限受邀好友时，关闭“公开组队”。游戏由队长电脑承载，队长需保持在线。
4. 有人晚到时，队长在开图前打开“公开组队”，其他好友也将有机会自行加入。好友进入 CS2，点好友栏里的队长，选择“加入好友的游戏”。好友没有地图时可等待下载，下载卡住可先订阅同一张地图。

“快速载图”供单人测试。用它打开本地地图可能离开当前对局，也不会替你拉队友。游戏已启动时，工具会复制命令，需在 CS2 控制台执行。

### 五张地图

| 工坊图名 | 玩法 |
| --- | --- |
| [Dust 2 Hide and Seek](https://steamcommunity.com/sharedfiles/filedetails/?id=3336264890) | T 抓，CT 躲，CT 坚持 10 分钟。 |
| [Prophunt Mirage](https://steamcommunity.com/sharedfiles/filedetails/?id=3615968422) | 道具变身，60 秒内藏好。 |
| [Prophunt Inferno](https://steamcommunity.com/sharedfiles/filedetails/?id=3608612434) | 道具变身，搜寻者打空掉血。 |
| [Prophunt Office](https://steamcommunity.com/sharedfiles/filedetails/?id=3644811896) | 道具变身，中途加入成为搜寻者。 |
| [Hide and Seek \| Trinity](https://steamcommunity.com/sharedfiles/filedetails/?id=3480527509) | 适合 2 至 7 人，T 抓，CT 躲，CT 不可刀 T。 |

三张 Prophunt 的默认操作是 E 锁定、R 重抽、F 放分身、左键闪光、右键嘲讽。队长在游戏聊天中输入 !info，进入 Settings 调整规则。以作者最新说明为准。地图插图是原创示意图。

### 进不去时

先检查双方 CS2 版本、Steam 好友在线状态和地图下载。回大厅重新邀请，或者换队长。若好友列表仍无法加入，可尝试下面的方式。

1. 队长在游戏“设置 → 游戏”里启用开发者控制台。进图后按 ~，输入 status，找含有 [A:1:…:…] 的 steamid 行。
2. 在工具里点“生成直连邀请”，粘贴该行并生成，然后只把复制出的邀请发给要一起玩的朋友。请勿发送整份控制台输出。没有这个地址时，使用游戏内邀请。
3. 好友在“加入好友 → 粘贴好友邀请”中识别并确认。若游戏没自动进入，在控制台里粘贴复制出的 connect 命令后按回车。不用工具也可以直接在游戏里执行邀请中的 connect 那一行。

已有完整的 steam://joinlobby/730/… 大厅邀请也可以粘贴识别。地图编号只能选图。直连依赖当局服务器与网络，不能绕过房间权限。重开或换图后重新获取地址。

## 编译和验证

普通重建可在解压后的源码目录执行 .\build.ps1，使用 Windows 的 .NET Framework C# 编译器和包内的 server\HideoutRoom.dll，输出 bin\Hideout.exe。加 -Test 可运行启动、临时文件恢复、F8 面板、邀请、工坊、预设入口和界面测试，并在 screens 目录生成界面预览。

从源码重建插件并运行全套测试，使用包含 Roslyn 的 PowerShell 7.6 或更新版本，传入本机 CounterStrikeSharp 目录。示例如下，按实际游戏库调整路径。

~~~powershell
$css = 'D:\SteamLibrary\steamapps\common\Counter-Strike Global Offensive\game\csgo\addons\counterstrikesharp'
.\build.ps1 -Test -CSSRoot $css
~~~

脚本调用 roslyn.ps1，引用目标安装中的 CounterStrikeSharp.API.dll 和 .NET 10 运行库。另附 server\HideoutRoom.csproj，使用 .NET 10 SDK 时可单独执行 dotnet build server\HideoutRoom.csproj -c Release -p:CSSRoot="$css"。重新编译的 DLL 与旧会话的校验值可能不同，更新前请先退出并使用原版恢复。

构建验证包含桌面与独立 .NET 10 测试进程间的真实管道通信、游戏规则模拟、WPF 交互和临时目录恢复。Steam 启动使用替身，测试不会启动 CS2、发送邀请或改动实际游戏目录。没有使用两台电脑实测好友加入、游戏内回合事件和 Bot Improver 在当前游戏补丁下的行为。

联机方式参考 [Valve 工坊常见问题](https://www.counter-strike.net/workshop/workshopfaq/?l=english)、[Valve 公开组队说明](https://store.steampowered.com/news/app/730/view/532126482488623353?l=schinese)和[Steam 社区直连指南](https://steamcommunity.com/sharedfiles/filedetails/?id=3724280167)。
