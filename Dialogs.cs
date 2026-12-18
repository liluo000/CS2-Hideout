using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Hideout
{
    internal sealed partial class AppWindow
    {
        bool ModalVisible { get { return Find<Grid>("Veil").Visibility == Visibility.Visible; } }
        void Dismiss()
        {
            if(managing)return;
            Find<Grid>("Veil").Visibility = Visibility.Collapsed;
            Entry.Clear();
            okay = alternative = null;
            if (previousFocus != null) Keyboard.Focus(previousFocus);
            previousFocus = null;
            UpdateHud();
        }
        void Dialog(string title, string body, string extra, bool entry, string main, Action yes, string alt, Action second)
        {
            if (!ModalVisible) previousFocus = Keyboard.FocusedElement;
            Find<Border>("Toast").Visibility = Visibility.Collapsed;
            T("ModalTitle").Text = title; T("Body").Text = body;
            Find<StackPanel>("Slots").Children.Clear(); Show("Slots",false);
            T("Extra").Text = extra;
            T("Extra").Visibility = extra.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            Entry.IsUndoEnabled = false;
            Entry.Clear(); Entry.Visibility = entry ? Visibility.Visible : Visibility.Collapsed;
            B("Do").Content = main; B("Other").Content = alt;
            B("Other").Visibility = String.IsNullOrEmpty(alt) ? Visibility.Collapsed : Visibility.Visible;
            okay = yes; alternative = second;
            Find<Grid>("Veil").Visibility = Visibility.Visible;
            Find<Grid>("Veil").InvalidateMeasure();
            page.UpdateLayout();
            if (entry) Entry.Focus(); else B("Do").Focus();
        }
        void ImportMap()
        {
            Dialog("导入工坊地图", "粘贴 Steam 创意工坊的地图链接或纯数字物品编号。也可以直接粘贴朋友发来的组队消息。",
                "只在本次打开时使用。外部地图请先在 Steam 核对作者、玩法和 CS2 标签。",
                true, "选择地图", () => {
                    var result = Party.Parse(Entry.Text);
                    if (result.MapId == "") { Note("未找到工坊地图。请粘贴物品页链接，或输入 8 至 12 位编号。"); return; }
                    Choose(Map.Lookup(result.MapId, scan.Maps));
                    Dismiss(); Note("已切换地图，尚未自动订阅。");
                }, "浏览 CS2 工坊  ↗", () => os.Open("steam://openurl/https://steamcommunity.com/workshop/browse/?appid=730&searchtext=hide%20and%20seek"));
        }
        void Share()
        {
            Dialog("生成直连邀请", "开好地图后，在 CS2「设置 → 游戏」启用开发者控制台。按 ~ 输入 status 并回车，把含 [A:1:…:…] 的 steamid 行粘贴到下方。",
                "也可粘贴已有的 steam://joinlobby/730/… 链接。只提取房间地址，不会复制其他玩家信息。换图或重开后请重新获取。",
                true, "生成并复制", () => {
                    var result = Party.Parse(Entry.Text);
                    if (result.Target == "") { Note("没有找到有效地址。请复制带 [A:1:…:…] 的一行或完整 Steam 大厅链接。"); return; }
                    if (result.MapId.Length > 0 && (bots || result.MapId != selected.Id)) { Note("邀请里的地图与当前选择不同，请先核对。"); return; }
                    if (BotPlan.Parse(Entry.Text) != null && !bots) { Note("请切到好友人机，或仅输入房间地址。"); return; }
                    os.Copy(CurrentInvite(result.Target)); Dismiss();
                    Note("已复制直连邀请，只分享给你想邀请的朋友。");
                }, "复制 status", () => Copy("status", "已复制 status。进图后按 ~，粘贴执行。"));
        }
        void Receive()
        {
            Dialog("加入好友", "在这里粘贴队长发来的整段邀请、Steam 大厅链接或带 [A:1:…:…] 的直连命令。",
                "只有地图链接时会切换到对应地图。普通组队时在 CS2 里接受邀请即可，不用输入任何内容。仅加入你信任的房间。",
                true, "识别邀请", () => {
                    var result = Party.Parse(Entry.Text);
                    var incoming = BotPlan.Parse(Entry.Text);
                    if (incoming != null && result.MapId != "") { Note("同时包含工坊地图和人机方案，请只粘贴一份邀请。"); return; }
                    if (result.Target == "" && result.MapId == "" && incoming == null)
                    {
                        Note("没有识别出 CS2 邀请。请检查格式，或在游戏内接受队长的邀请。");
                        return;
                    }
                    if (incoming != null) { plan = incoming; SwitchTab(true); }
                    if (result.MapId != "") { Choose(Map.Lookup(result.MapId, scan.Maps)); SwitchTab(false); }
                    var address = result.Target;
                    if (address == "")
                    {
                        Dismiss(); Note(incoming != null ? "已导入人机设置。进图后选 " + BotPlan.Teams[plan.Side] + "，等待队长开局。" : "已选中邀请中的地图。请在 CS2 内接受组队邀请，或从好友栏加入。"); return;
                    }
                    if (Party.IsLobby(address))
                    {
                        Dialog("加入 Steam 大厅", "请确认这是好友发来的 CS2 大厅邀请。\n\n" + address,
                            "由 Steam 处理加入请求。如果邀请失效，请队长重新邀请。", false,
                            "交给 Steam 加入", () => { if (!NormalAllowed()) return; os.Open(address); Dismiss(); Note("已请求 Steam 加入，请在游戏中确认。"); },
                            "重新填写", Receive);
                    }
                    else Direct(address);
                }, "取消", Dismiss);
        }
        void Direct(string address)
        {
            if (!Party.IsRelay(address)) throw new FormatException("无法识别这个房间地址。");
            string cmd = "connect " + address;
            bool running = SteamScan.Running("cs2");
            Dialog("连接好友的房间", "请确认房间地址。进入 CS2 后，按 ~ 键打开控制台，粘贴下方命令并回车。\n\n" + cmd,
                "控制台可在「设置 → 游戏」中开启。若房间已关闭、更换地图或限制加入，请队长重新邀请。" +
                (running ? "" : "「启动并尝试直连」将通过 Steam 传递连接参数。若未生效，请手动粘贴已复制的命令。"),
                false, running ? "复制命令并切回游戏" : "启动并尝试直连",
                () => ViaSteam(cmd), "只复制命令", () => Copy(cmd,"已复制连接命令。按 ~ 粘贴并回车即可尝试加入。"));
        }
        void Quick()
        {
            if (!scan.Maps.ContainsKey(selected.Id))
            {
                Dialog("需要先下载地图", "未在本机找到这张工坊地图的完整文件。请在 Steam 中订阅，下载后回到这里按 F5 重新检查。",
                    "和好友组队时，可以直接从游戏大厅邀请好友后选图。", false, "打开工坊", () => { Workshop(); Dismiss(); }, "返回", Dismiss);
                return;
            }
            string cmd = selected.Cmd;
            bool running = SteamScan.Running("cs2");
            Dialog("快速载入本地地图", "适合单人测试。组队时，请先在游戏大厅邀请队友，再从「Steam创意工坊地图」选图开局。\n\n" + cmd,
                "载图可能会离开当前对局。若启动参数未生效，请在游戏「设置 → 游戏」中启用开发者控制台，按 ~ 粘贴已复制的命令并回车。",
                false, running ? "复制命令并切回游戏" : "启动并尝试载图",
                () => ViaSteam(cmd), "只复制命令", () => Copy(cmd, "已复制载图命令。可在 CS2 控制台内执行。"));
        }
        void ViaSteam(string command)
        {
            if (!NormalAllowed()) return;
            if (command != selected.Cmd && !(command.StartsWith("connect ", StringComparison.Ordinal) && Party.IsRelay(command.Substring(8))))
                throw new FormatException("请求中含有无法识别的命令。");
            os.Copy(command);
            bool running = SteamScan.Running("cs2");
            if (running)
            {
                Dismiss(); Note("已复制命令，请在 CS2 控制台内粘贴并回车。");
                os.FocusGame();
            }
            else
            {
                if (scan.SteamExe.Length != 0) os.Run(scan.SteamExe, command);
                else os.Open("steam://run/730");
                Dismiss(); Note("已请求启动。若未自动进入，请在 CS2 控制台粘贴已复制的命令。");
            }
        }
        void Help()
        {
            Dialog("联机帮助",
                "只想和指定好友玩\n在 Steam 互加好友，启动 CS2。队长在游戏内邀请好友进队，等人到齐后从「开始游戏 → Steam创意工坊地图」开图。保持「公开组队」关闭，避免其他好友自行加入。\n\n" +
                "进不去房间\n先让双方更新游戏、订阅同一张图，等 Steam 下载完成。队长回大厅开启「公开组队」再开图，好友从 CS2 好友栏加入。仍然失败可尝试「生成直连邀请」，或交换队长重试。\n\n" +
                "地图没显示\n点左下角编号查看工坊网页。确认订阅的是 CS2 地图，检查作者列出的依赖，必要时重启游戏。工具只检查本地文件，不能判断账号订阅和版本是否最新。",
                "工坊模式不修改游戏文件。切换到工坊前请退出增强对局并恢复配置。",
                false, "知道了", Dismiss, "查看 Valve 说明  ↗",
                () => os.Open("https://store.steampowered.com/news/app/730/view/532126482488623353?l=schinese"));
        }
    }
    internal static class Start
    {
        [STAThread]
        public static int Main()
        {
            bool first;
            using (var single = new System.Threading.Mutex(true, @"Local\Hideout.CS2.Launcher.v4", out first))
            {
            if (!first)
            {
                MessageBox.Show("藏猫行动正在运行，请从任务栏切回原窗口。","藏猫行动");
                return 0;
            }
            try
            {
                // A static WPF window needs no GPU resources while CS2 is running.
                System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
                var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                return app.Run(new AppWindow(new Desktop(), true));
            }
            catch (Exception e)
            {
                MessageBox.Show("应用未能正常运行。\n" + e.GetBaseException().Message,
                    "藏猫行动", MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
            }
        }
    }
}
