using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Hideout
{
    internal sealed class Map
    {
        public readonly string Id, Title, Short, Place, Mode, Theme, Line1, Line2;
        public string Web { get { return "https://steamcommunity.com/sharedfiles/filedetails/?id=" + Id; } }
        public string Steam { get { return "steam://url/CommunityFilePage/" + Id; } }
        public string Cmd { get { return "map_workshop " + Id; } }
        public Map(string id, string title, string label, string place, string mode, string theme, string a, string b)
        {
            if (!Party.IsId(id)) throw new ArgumentException("地图编号无效");
            Id = id; Title = title; Short = label; Place = place; Mode = mode; Theme = theme;
            Line1 = a; Line2 = b;
        }
        static Map Prop(string id, string title, string label, string place, string theme)
        {
            return new Map(id, title, label, place, "道具变身", theme,
                "开局随机变成道具，60 秒内找好藏身处。搜寻者打空会扣血。",
                "E 固定位置，R 重抽，F 放分身。队长在聊天里发 !info 可调规则。");
        }
        public static readonly Map[] Picks = {
            new Map("3336264890", "Dust 2 Hide and Seek", "沙城 II", "炙热沙城 II", "经典躲藏", "dust",
                "T 带刀和电击枪找人。CT 用闪光弹和诱饵弹脱身，藏满 10 分钟获胜。",
                "屋顶也能爬上去。试试从传送点绕到对方身后。"),
            Prop("3615968422", "Prophunt Mirage", "迷城", "荒漠迷城", "mirage"),
            Prop("3608612434", "Prophunt Inferno", "小镇", "炼狱小镇", "inferno"),
            Prop("3644811896", "Prophunt Office", "办公室", "办公室", "office"),
            new Map("3480527509", "Hide and Seek | Trinity", "三位一体", "三位一体", "经典躲藏", "trinity",
                "2 至 7 人的小地图。T 最多 2 人负责抓，CT 最多 5 人负责藏。",
                "CT 不能用刀攻击 T。留意隐藏的按钮、暗墙和传送门。")
        };
        public static Map Lookup(string id, IDictionary<string,string> local)
        {
            var map = Picks.FirstOrDefault(x => x.Id == id);
            if (map != null) return map;
            string name;
            if (!local.TryGetValue(id, out name) || String.IsNullOrWhiteSpace(name)) name = "Workshop " + id;
            name = Regex.Replace(name, @"[\p{C}\r\n]+", " ").Trim();
            if (name.Length > 70) name = name.Substring(0, 70);
            return new Map(id, name, "导入", "自选地图", "创意工坊", "custom",
                "请在工坊页面核对游戏为 CS2、地图玩法和所需的附加内容。",
                "按作者说明选择模式和队伍。未下载时请先在 Steam 中点击订阅。");
        }
        public string Invite(string destination)
        {
            var heading = "来玩 CS2 躲猫猫！" + (Theme == "custom" ? "工坊地图 " + Id : Title + "（" + Mode + "）");
            string way;
            if (Party.IsLobby(destination)) way = "在 Steam 打开大厅邀请\r\n" + destination;
            else if (Party.IsRelay(destination)) way = "打开 CS2 控制台，粘贴下一行并回车\r\nconnect " + destination;
            else way = "启动 CS2 接受我的组队邀请。若我已开图并开启公开组队，点好友列表里的我加入游戏。";
            return heading + "\r\n" + Web + "\r\n" + way;
        }
    }

    // Only reconstructed, allowlisted values can reach Steam or the clipboard.
    internal sealed class Party
    {
        const string id = @"[1-9][0-9]{7,11}";
        const string lobby = @"steam://joinlobby/730/[1-9][0-9]{17}/7656119[0-9]{10}";
        const string relay = @"\[A:1:[1-9][0-9]{0,9}:[0-9]{1,7}\]";
        const string mapUrl = @"(?:https?://steamcommunity\.com/(?:sharedfiles|workshop)/filedetails/?\?(?:(?!id=)[a-z_]+=[a-z0-9_-]+&)*id=|steam://url/CommunityFilePage/)(" + id + @")(?=\z|[&#\s，。；）])";
        public string MapId = "", Target = "";
        public static bool IsId(string s) { return s != null && Regex.IsMatch(s, @"\A" + id + @"\z"); }
        public static bool IsLobby(string s) { return s != null && Regex.IsMatch(s, @"\A" + lobby + @"\z"); }
        public static bool IsRelay(string s)
        {
            if (s == null || !Regex.IsMatch(s, @"\A" + relay + @"\z")) return false;
            string[] fields = s.Trim('[',']').Split(':');
            uint value;
            return UInt32.TryParse(fields[2], out value) && UInt32.TryParse(fields[3], out value) && value <= 1048575;
        }
        public static Party Parse(string input)
        {
            var result = new Party();
            if (String.IsNullOrWhiteSpace(input) || input.Length > 32768) return result;
            string text = input.Trim();
            if (IsId(text)) { result.MapId = text; return result; }
            var maps = new HashSet<string>();
            var addresses = new HashSet<string>();
            const string start = @"(?<![^\s：（])";
            foreach (Match m in Regex.Matches(text, start + mapUrl, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            {
                if (Regex.IsMatch(text.Substring(m.Index+m.Length), @"\A(?:&[^&#\s]*)*&id=", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                    throw new FormatException("链接中含有多个地图编号，请只填一个。");
                maps.Add(m.Groups[1].Value);
            }
            foreach (Match m in Regex.Matches(text, start + lobby + @"(?=[\s，。；）]|\z)"))
                addresses.Add(m.Value);
            foreach (Match m in Regex.Matches(text, start + relay + @"(?=(?::0)?(?:[\s，。；）]|\z))"))
                if (IsRelay(m.Value)) addresses.Add(m.Value);
            if (addresses.Count > 1 || maps.Count > 1) throw new FormatException("检测到多个目标，请只粘贴一份邀请或一条地址。");
            result.MapId = maps.FirstOrDefault() ?? "";
            result.Target = addresses.FirstOrDefault() ?? "";
            return result;
        }
    }
}
