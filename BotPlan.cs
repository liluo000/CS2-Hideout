using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Hideout
{
    // Practice settings are represented as small indices. Never load console text from an invitation.
    internal sealed class BotPlan
    {
        public bool Enhanced = false;
        public int Mode;
        public bool Rotate;
        public static readonly string[] Modes = {"经典人机","双人突围","随机武器","无尽生存","感染模式"};
        internal BotPlan Clone() { return (BotPlan)MemberwiseClone(); }
        public string Code()
        {
            Validate(); return String.Format(CultureInfo.InvariantCulture,"{0}{1}{2}{3}{4}{5}{6}",Mode,Arena,Side,Count,Skill,Aim,Nades);
        }
        public static BotPlan Decode(string code, bool rotate)
        {
            if (code == null || !Regex.IsMatch(code,@"\A[0-4][0-4][01][1-5][0-3][0-2][0-4]\z"))
                throw new FormatException("对局配置格式不正确。");
            return new BotPlan { Enhanced=true, Mode=code[0]-48, Arena=code[1]-48, Side=code[2]-48, Count=code[3]-48, Skill=code[4]-48, Aim=code[5]-48, Nades=code[6]-48, Rotate=rotate };
        }
        public string Tune()
        {
            Validate();
            return "bot_quota_mode normal;bot_join_team " + Teams[1-Side] + ";bot_quota " + Count +
                ";sv_auto_adjust_bot_difficulty 0;bot_difficulty " + Skill + ";custom_bot_difficulty " + (Skill+2) +
                (Enhanced ? ";bot_aim " + aimValues[Aim] + ";bot_nades " + nadeValues[Nades] : "");
        }
        public int Arena = 0, Side = 0, Count = 5, Skill = 2, Aim = 0, Nades = 2;

        public static readonly string[] Maps = { "炙热沙城 II", "荒漠迷城", "炼狱小镇", "核子危机", "远古遗迹" };
        public static readonly string[] Codes = { "de_dust2", "de_mirage", "de_inferno", "de_nuke", "de_ancient" };
        public static readonly string[] Teams = { "CT", "T" };
        public static readonly string[] Skills = { "简单", "普通", "困难", "专家" };
        public static readonly string[] Aims = { "混合", "躯干", "头部" };
        public static readonly string[] Grenades = { "关闭", "较少", "正常", "较多", "最多" };
        static readonly string[] aimValues = { "mixed", "body", "head" };
        static readonly string[] nadeValues = { "off", "less", "normal", "more", "max" };

        void Validate()
        {
            if (Mode < 0 || Mode > 4 || ((!Enhanced) && (Mode!=0 || Rotate)) || Arena < 0 || Arena >= Maps.Length || Side < 0 || Side >= Teams.Length ||
                Count < 1 || Count > 5 || Skill < 0 || Skill >= Skills.Length ||
                Aim < 0 || Aim >= aimValues.Length || Nades < 0 || Nades >= nadeValues.Length)
                throw new FormatException("人机设置超出范围，请重新选择。");
        }

        public string Command()
        {
            Validate();
            // In offline practice the separate custom_bot_difficulty scale reserves 1 for harmless.
            // The installed plugin config may already have set it to 5 even with no plugin loaded.
            // Only standard mode changes difficulty. Enhanced mode keeps the plugin's profile.
            string enemy = Side == 0 ? "T" : "CT";
            string tuning = Enhanced
                ? "bot_aim " + aimValues[Aim] + ";bot_nades " + nadeValues[Nades]
                : "sv_auto_adjust_bot_difficulty 0;bot_difficulty " + Skill.ToString(CultureInfo.InvariantCulture) +
                    ";custom_bot_difficulty " + (Skill + 2).ToString(CultureInfo.InvariantCulture);
            // Manual setup is pasted after joining Competitive practice and picking a side.
            // Don't lock humans to the starting side across halftime. Keep the line within 255 bytes.
            return "mp_autoteambalance 0;mp_limitteams 0;" +
                (Mode==0 ? "mp_free_armor 0;mp_maxrounds 24;mp_overtime_enable 0" : "mp_humanteam "+Teams[Side]+";bot_join_after_player 0") +
                ";bot_quota_mode normal;bot_kick;bot_join_team " + enemy +
                ";" + tuning + ";bot_quota " + Count.ToString(CultureInfo.InvariantCulture) +
                ";mp_warmup_end;mp_restartgame 1";
        }

        // Version 1: enhanced, arena, human side, bot count, standard skill, enhanced aim and grenades.
        const string Prefix = "[CS2BOT";
        static readonly Regex Token = new Regex(
            @"(?<!\S)\[CS2BOT:1:([01]):([0-4]):([01]):([1-5]):([0-3]):([0-2]):([0-4])\](?=\s|\z)",
            RegexOptions.CultureInvariant);

        public string Invite(string target, int liveOpponents=-1)
        {
            Validate();
            int opponents=Enhanced && Mode==0 && liveOpponents>=1 && liveOpponents<=10 ? liveOpponents : Count;
            // v1 markers can only represent 1–5 bots. Preserve the initial plan for larger temporary teams.
            int encodedCount=opponents<=5 ? opponents : Count;
            string marker = String.Format(CultureInfo.InvariantCulture, "[CS2BOT:1:{0}:{1}:{2}:{3}:{4}:{5}:{6}]",
                Enhanced ? 1 : 0, Arena, Side, encodedCount, Skill, Aim, Nades);
            if(Mode!=0 || Rotate) marker += "\r\n[H4:"+Mode+":"+(Rotate?"1":"0")+"]";
            string rules = Enhanced
                ? "增强人机，" + Skills[Skill] + "难度，" + Aims[Aim] + "瞄准，投掷物" + Grenades[Nades]
                : "普通人机，难度「" + Skills[Skill] + "」";
            string heading = "来玩 CS2 " + Modes[Mode] + (Mode==0 ? " · 竞技先胜 13 回合" : "") + "！" + Maps[Arena] + "（" + Codes[Arena] + "）\r\n" +
                "进图后一起选 " + Teams[Side] + (Mode==1||Mode==3 ? "，初始对战 " : "，对战 ") + opponents + " 名 " + Teams[1 - Side] + " 机器人。" +
                (opponents>5 ? "此为临时人数，导入时保留 "+Count+" 名敌人的开局方案。" : "") +
                rules + "。\r\n" + marker + "\r\n";
            if (Party.IsRelay(target)) return heading + "打开 CS2 控制台，粘贴下一行并回车\r\nconnect " + target;
            if (Party.IsLobby(target)) return heading + "在 Steam 打开大厅邀请\r\n" + target;
            return heading + (Enhanced
                ? "请先启动 CS2，等我开好私人练习房后发直连邀请。"
                : "请启动 CS2，接受我的组队邀请，等我开练习地图。");
        }

        public static BotPlan Parse(string input)
        {
            if (String.IsNullOrEmpty(input)) return null;
            int first = input.IndexOf(Prefix, StringComparison.OrdinalIgnoreCase);
            if (first < 0) return null;
            if (input.Length > 32768 || input.IndexOf(Prefix, first + Prefix.Length, StringComparison.OrdinalIgnoreCase) >= 0)
                throw new FormatException("请只粘贴一份完整的人机邀请。");
            Match match = Token.Match(input);
            if (!match.Success) throw new FormatException("人机邀请格式有误或版本不支持，请队长重新分享。");
            var result = new BotPlan {
                Enhanced = match.Groups[1].Value == "1",
                Arena = match.Groups[2].Value[0] - '0',
                Side = match.Groups[3].Value[0] - '0',
                Count = match.Groups[4].Value[0] - '0',
                Skill = match.Groups[5].Value[0] - '0',
                Aim = match.Groups[6].Value[0] - '0',
                Nades = match.Groups[7].Value[0] - '0'
            };
            if(input.Contains("[H4:"))
            {
                Match extra=Regex.Match(input,@"(?<!\S)\[H4:([0-4]):([01])\](?=\s|\z)");
                if (!extra.Success || input.IndexOf("[H4:",StringComparison.Ordinal)!=input.LastIndexOf("[H4:",StringComparison.Ordinal))
                    throw new FormatException("请只粘贴一份完整的玩法邀请。");
                result.Mode=extra.Groups[1].Value[0]-48; result.Rotate=extra.Groups[2].Value=="1";
            }
            result.Validate();
            return result;
        }
    }
}
