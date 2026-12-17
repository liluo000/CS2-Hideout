using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Cvars;
using CounterStrikeSharp.API.Modules.Entities.Constants;
using CounterStrikeSharp.API.Modules.Utils;

namespace HideoutRoom;

// This layer has no dependency on a running engine. Tests replay rounds, upgrades,
// deaths, and tuning with the same rules used by the private server.
internal sealed class Challenge
{
    internal const int Normal = 0, Duo = 1, RandomArms = 2, Waves = 3, Infection = 4;
    internal const int InfectionSeconds = 90;
    internal static readonly string[] Titles = ["经典人机", "双人突围", "随机武器", "无尽生存", "感染模式"];
    internal static readonly string[] Weapons = ["deagle", "awp", "xm1014", "ssg08", "knife", "ak47", "nova",
        "p90", "glock", "m4a1", "negev", "taser", "mp9", "famas"];
    internal static readonly string[] Labels = ["沙漠之鹰", "AWP", "XM1014", "鸟狙", "纯刀", "AK-47", "新星",
        "P90", "格洛克", "M4A4", "内格夫", "电击枪", "MP9", "法玛斯"];
    internal int Stage { get; private set; } = 1;
    internal int Rounds { get; private set; }
    internal int Wins { get; private set; }
    internal int WeaponIndex { get; private set; } = -1;
    internal bool RescueUsed;
    internal int Boss = -1;
    internal readonly HashSet<int> Turned = [];
    internal readonly Dictionary<int, float> DeadUntil = [];
    // Side 0 means CT, 1 means T. Clear conversions for the next spawn even
    // before round_start, while the old round's scoreboard is still available.
    internal int TargetSide(Plan plan, int id, bool bot, bool beforeSpawn = false) =>
        bot || (!beforeSpawn && plan.Mode == Infection && Turned.Contains(id))
            ? 1 - plan.Side : plan.Side;
    internal void Forget(int id)
    {
        Turned.Remove(id); DeadUntil.Remove(id); existingBots.Remove(id);
    }
    private readonly HashSet<int> existingBots = [];
    private float reinforcementDeadline;
    private int reinforcements;
    internal void ExpectBots(IEnumerable<int> ids, int target, float now)
    {
        existingBots.Clear();
        existingBots.UnionWith(ids);
        reinforcements = Math.Max(0, target-existingBots.Count);
        reinforcementDeadline = now+8;
    }
    internal void MarkFallen(int id) => existingBots.Add(id);
    internal bool NewBot(int id, float now)
    {
        if (reinforcements <= 0 || now >= reinforcementDeadline || !existingBots.Add(id)) return false;
        reinforcements--;
        return true;
    }
    internal static bool Shop(int mode) => mode == Duo || mode == Waves;
    internal bool IsBoss(int mode) => mode == Waves && Stage % 5 == 0;
    internal int EnemyHp(int mode, bool boss) => mode switch
    {
        Duo => 100 + (Stage-1)*5,
        Waves when boss && IsBoss(mode) => Math.Min(900, 250 + Stage*10),
        Waves => Math.Min(250, 100 + (Stage-1)*4),
        _ => 100
    };
    internal int EnemyCount(Plan p, int capacity, int humans)
    {
        int extra = p.Mode switch { Duo => (Stage-1)/2, Waves => Stage-1, _ => 0 };
        // Casual maps have ten spawn positions on a side. Leave one slot for a
        // late human when possible. Converted players share infected-team slots.
        int room = Math.Max(1, capacity - humans - (capacity > 10 ? 1 : 0));
        int oneTeam = p.Mode == Infection ? Math.Max(1, 10 - Turned.Count) : 10;
        return Math.Min(Math.Min(room, oneTeam), p.Count + extra);
    }
    internal void Begin(int mode, Random random)
    {
        Turned.Clear(); DeadUntil.Clear(); RescueUsed = false; Boss = -1;
        existingBots.Clear(); reinforcements = 0;
        if (mode == RandomArms)
        {
            int next = random.Next(Weapons.Length - (WeaponIndex < 0 ? 0 : 1));
            WeaponIndex = (WeaponIndex >= 0 && next >= WeaponIndex) ? next + 1 : next;
        }
    }
    internal void Advance(int mode, bool alreadyResolved = false)
    {
        if (alreadyResolved) return;
        if (mode == Duo) Stage = Stage == 10 ? 1 : Stage+1;
        if (mode == Waves) Stage++;
    }
    internal bool Finish(int mode, bool won)
    {
        Rounds++;
        if (won) Wins++;
        if (!Shop(mode)) return Rounds % 10 == 0;
        if (!won)
        {
            if (mode == Waves) Stage = 1;
            return false;
        }
        bool rotate = Stage % 10 == 0;
        Advance(mode);
        return rotate;
    }
    internal bool Kill(int id, bool bot, float now)
    {
        DeadUntil[id] = now + (bot ? 4 : 2);
        return !bot && Turned.Add(id);
    }
    internal bool CanReturn(int id, float now)
    {
        if (!DeadUntil.TryGetValue(id, out float due)) { DeadUntil[id] = now+2; return false; }
        if (now < due) return false;
        DeadUntil[id] = now + 4; // Retry with a cooldown if the engine is still spawning.
        return true;
    }
    internal static int Price(int item) => item switch { 0=>1000, 1=>1500, 2=>2000, _=>throw new ArgumentOutOfRangeException(nameof(item)) };
    internal static int Heal(int hp) => hp is >0 and <100 ? Math.Min(100,hp+40) : hp;
    internal static int Outcome(bool hadSurvivor, int alive, float secondsLeft)
        => !hadSurvivor ? 0 : alive <= 0 ? -1 : secondsLeft <= 0 ? 1 : 0;
    internal static bool RestoreWinRule(int mode, bool original, bool current) =>
        current != original && current == (mode == Infection);
    internal string WeaponName => WeaponIndex < 0 ? "待抽取" : Labels[WeaponIndex];
    internal string WaveWeapon => Stage switch { 1 => "glock", 2 => "mp9", < 5 => "galilar", _ => "ak47" };
    internal string Status(int mode) => mode switch
    {
        Duo => $"突围 {Stage}/10",
        Waves => $"第 {Stage} 波" + (IsBoss(mode) ? " · 首领" : ""),
        RandomArms => $"随机 · {WeaponName}",
        Infection => "感染",
        _ => "合作"
    };
}

public sealed partial class Room : BasePlugin
{
    private bool rotateNow;
    private enum PlayState { Off, Restart, Freeze, Live, Ended }
    private PlayState phase;
    private Plan? currentGame;
    private Challenge challenge = new();
    private readonly HashSet<int> equipped = [];
    private float infectionEnd, lastNotice, lastCensus, restartAt;
    private bool hadSurvivor;
    private bool? oldIgnoreWins;
    private int lastQuota = -1;
    private static readonly string[] Aiming = ["mixed", "body", "head"];
    private static readonly string[] GrenadeLevel = ["off", "less", "normal", "more", "max"];
    private static CsTeam Team(int side) => side == 0 ? CsTeam.CounterTerrorist : CsTeam.Terrorist;
    private static CsTeam HumanTeam(Plan p) => Team(p.Side);
    private static CsTeam EnemyTeam(Plan p) => Team(1 - p.Side);
    private static bool Playing(CCSPlayerController? player) =>
        player is { IsValid:true, IsHLTV:false } && player.UserId is >= 0 &&
        player.Team is CsTeam.Terrorist or CsTeam.CounterTerrorist;
    private static CCSPlayerController[] Roster() => Utilities.GetPlayers().Where(Playing).ToArray();
    private static int Id(CCSPlayerController player) => player.UserId ?? -1;
    private static void Notice(string message) => Server.PrintToChatAll(" [藏猫行动] " + message);
    private static void Send(string commands) => Server.ExecuteCommand(commands);

    private void GameLoad()
    {
        RegisterEventHandler<EventRoundPrestart>((_,_) =>
        {
            // SwitchTeam keeps the live pawn's location and weapons. Reunite
            // the party before CS2 picks its spawn points, including former
            // infected players. Spectators and unassigned clients stay put.
            if (currentGame is { } plan)
            {
                foreach (var c in Roster())
                {
                    var target = Team(challenge.TargetSide(plan, Id(c), c.IsBot, beforeSpawn:true));
                    if (c.Team != target) c.SwitchTeam(target);
                }
            }
            return HookResult.Continue;
        }, HookMode.Pre);
        RegisterEventHandler<EventRoundStart>((_,_) => { BeginRound(); return HookResult.Continue; });
        RegisterEventHandler<EventRoundFreezeEnd>((_,_) => { OpenRound(); return HookResult.Continue; });
        RegisterEventHandler<EventRoundEnd>((ev,_) =>
        {
            if (currentGame is { } p && phase == PlayState.Live && (ev.Winner == 2 || ev.Winner == 3))
                EndRound(p, ev.Winner == (int)HumanTeam(p));
            return HookResult.Continue;
        });
        RegisterEventHandler<EventPlayerSpawn>((ev,_) =>
        {
            // Event wrappers expire after the callback. Do not pass them to timers.
            if (ev.Userid is { IsValid:true } who) equipped.Remove(Id(who));
            return HookResult.Continue;
        });
        RegisterEventHandler<EventPlayerDeath>((ev,_) =>
        {
            if (phase != PlayState.Live || currentGame is not { } p || ev.Userid is not { IsValid:true } dead ||
                !Playing(dead)) return HookResult.Continue;
            equipped.Remove(Id(dead));
            if (dead.IsBot) challenge.MarkFallen(Id(dead));
            if (p.Mode == Challenge.Infection)
            {
                if (challenge.Kill(Id(dead), dead.IsBot, Server.CurrentTime))
                {
                    // A death can happen before our first half-second tick.
                    hadSurvivor = true;
                    Notice("一名幸存者被感染，两秒后加入追捕。");
                }
            }
            else if (Challenge.Shop(p.Mode) && dead.IsBot && ev.Attacker is { IsValid:true, IsBot:false } attacker
                && attacker.Team == HumanTeam(p) && dead.Team == EnemyTeam(p))
                Cash(attacker, 500);
            return HookResult.Continue;
        });
        RegisterEventHandler<EventPlayerDisconnect>((ev,_) =>
        {
            if (ev.Userid is { IsValid:true } player)
            {
                int id = Id(player);
                equipped.Remove(id); challenge.Forget(id);
            }
            return HookResult.Continue;
        }, HookMode.Pre);
        AddCommand("css_heal", "合作补给：1000 金钱，恢复 40 HP", (c,_) => Purchase(c, 0));
        AddCommand("css_armor", "合作补给：1500 金钱，护甲补至 100", (c,_) => Purchase(c, 1));
        AddCommand("css_rescue", "合作补给：2000 金钱，每回合团队复活一次", (c,_) => Purchase(c, 2));
    }
    private void GameMapStart(string map)
    {
        GameUnload(); rotateNow = false;
        summary = "等待队长开始";
    }
    private void GameUnload()
    {
        var old = currentGame;
        bool? original = oldIgnoreWins;
        oldIgnoreWins = null;
        phase = PlayState.Off; currentGame = null; challenge = new();
        equipped.Clear(); lastQuota = -1; hadSurvivor = false;
        infectionEnd = lastNotice = lastCensus = restartAt = 0;
        // Restore the previous map's victory policy synchronously. An infection
        // match must not disable ordinary round endings on a later workshop map.
        if (old != null && original.HasValue &&
            ConVar<bool>.Find("mp_ignore_round_win_conditions") is { } rule &&
            Challenge.RestoreWinRule(old.Mode, original.Value, rule.Value))
            rule.Value = original.Value;
    }
    private void GameApply(Plan p, string action)
    {
        if (action == "tune")
        {
            if (currentGame is not { } previous || phase == PlayState.Off)
                throw new InvalidOperationException("请先开始一局。");
            if (p.Mode != previous.Mode || p.Side != previous.Side || p.Arena != previous.Arena)
                throw new InvalidOperationException("换玩法、地图或阵营请使用重新开局。");
            // Ask the engine to spawn only new reinforcements. Existing casualties
            // keep their normal death state even when the quota goes up mid-round.
            if (p.Count != previous.Count && phase == PlayState.Live && p.Mode != Challenge.Infection)
            {
                var roster = Roster();
                int target = p.Count > previous.Count ?
                    challenge.EnemyCount(p,Server.MaxPlayers,roster.Count(c=>!c.IsBot)) : 0;
                challenge.ExpectBots(roster.Where(c=>c.IsBot).Select(Id),target,Server.CurrentTime);
            }
            ApplyBots(p, true); currentGame = p;
            Notice($"调整敌人至 {lastQuota} 名，难度用于新加入的机器人。");
            Publish(p, Roster());
            return;
        }
        if (action is not ("start" or "next" or "reset")) throw new InvalidOperationException("无效操作。");
        if (currentGame == null && ConVar<bool>.Find("mp_ignore_round_win_conditions") is { } rule)
            oldIgnoreWins = rule.Value;
        bool advance = action == "next" && currentGame is { } old && p.Mode == old.Mode &&
                       p.Arena == old.Arena && p.Side == old.Side;
        // If a win/loss has already selected the next stage, "next" should
        // only skip intermission, never apply a second stage increment.
        if (advance) challenge.Advance(p.Mode, phase == PlayState.Ended);
        else challenge = new Challenge();
        currentGame = p; phase = PlayState.Restart; equipped.Clear();
        rotateNow = false; lastCensus = 0;
        string human = p.Side == 0 ? "CT" : "T";
        string enemy = p.Side == 0 ? "T" : "CT";
        bool plague = p.Mode == Challenge.Infection;
        bool locked = plague || p.Mode == Challenge.RandomArms;
        Send("mp_autoteambalance 0;mp_limitteams 0;mp_halftime 0;mp_friendlyfire 0;mp_freezetime 4;" +
             "mp_respawn_on_death_ct 0;mp_respawn_on_death_t 0;mp_maxrounds 0;mp_timelimit 0;" +
             "mp_match_can_clinch 0;mp_overtime_enable 0;mp_roundtime_defuse 3;mp_roundtime 3");
        Send($"mp_humanteam {(plague ? "any" : human)};mp_ignore_round_win_conditions {(plague ? 1 : 0)};" +
             $"mp_buytime {(locked ? 0 : 45)};mp_death_drop_gun {(locked ? 0 : 1)};" +
             $"mp_buy_allow_guns {(locked ? 0 : 255)};mp_buy_allow_grenades {(locked ? 0 : 1)};" +
             $"mp_give_player_c4 {(p.Mode <= Challenge.Duo ? 1 : 0)};mp_startmoney {(Challenge.Shop(p.Mode) ? 2500 : 1000)}");
        Send($"bot_auto_vacate 1;bot_quota_mode normal;bot_kick;bot_join_team {enemy}");
        ApplyBots(p, true);
        Send("mp_warmup_end;mp_restartgame 1");
        summary = Challenge.Titles[p.Mode] + " · 等待开局";
    }
    private void ApplyBots(Plan p, bool tune)
    {
        int humans = Roster().Count(x=>!x.IsBot);
        int target = challenge.EnemyCount(p, Server.MaxPlayers, humans);
        if (tune)
        {
            // Existing bot difficulties are engine-owned; no mass kick during live tuning.
            Send($"sv_auto_adjust_bot_difficulty 0;bot_difficulty {p.Skill};custom_bot_difficulty {p.Skill+2}");
            Send($"bot_aim {Aiming[p.Aim]};bot_nades {GrenadeLevel[p.Nades]}");
        }
        if (tune || target != lastQuota) Send($"bot_quota {target}");
        lastQuota = target;
    }
    private void BeginRound()
    {
        if (currentGame is not { } p) return;
        phase = PlayState.Freeze;
        challenge.Begin(p.Mode, Random.Shared);
        hadSurvivor = false; equipped.Clear();
        infectionEnd = lastNotice = restartAt = 0;
        ApplyBots(p, false);
        string detail = p.Mode switch
        {
            Challenge.RandomArms => "全场同款装备，本轮禁止购买。",
            Challenge.Infection => "小刀追捕。幸存者可用烟闪，躲过 90 秒获胜。被淘汰后加入感染方。",
            Challenge.Duo => "完成 10 关，失败重试当前关卡。",
            Challenge.Waves => challenge.IsBoss(p.Mode) ? "首领入场，先集火高血量敌人！" : "全员倒下将回到第 1 波。",
            _ => "好友同队。队长可用 F8 调整对手。"
        };
        Notice(challenge.Status(p.Mode) + " · " + detail);
        if (Challenge.Shop(p.Mode)) Notice("击杀额外 +500。聊天 !heal 1000 加血，!armor 1500 补甲，!rescue 2000 救人。");
        Publish(p, Roster());
    }
    private void OpenRound()
    {
        if (phase != PlayState.Freeze || currentGame is not { } p) return;
        phase = PlayState.Live;
        infectionEnd = Server.CurrentTime + Challenge.InfectionSeconds;
        if (p.Mode == Challenge.Infection) Notice("计时开始。坚持 90 秒！");
    }
    private void EndRound(Plan p, bool won)
    {
        if (phase != PlayState.Live) return;
        phase = PlayState.Ended;
        if (p.Mode == Challenge.Infection) restartAt = Server.CurrentTime + 8;
        bool clear = challenge.Finish(p.Mode, won);
        if (clear) rotateNow = true;
        summary = (won ? "本轮胜利" : "本轮落败") + $" · {challenge.Wins} 胜 / {challenge.Rounds} 局";
        if (p.Mode == Challenge.Duo && clear) Notice("十关全部通过！恭喜突围。");
        else if (p.Mode == Challenge.Waves) Notice(won ? $"下一波 · {challenge.Stage}" : "挑战结束。下一轮重回第 1 波。");
        if (Challenge.Shop(p.Mode)) ApplyBots(p, false);
    }
    private static void Cash(CCSPlayerController player, int delta)
    {
        if (player.InGameMoneyServices is not { } cash) return;
        cash.Account = Math.Clamp(cash.Account + delta, 0, 16000);
        Utilities.SetStateChanged(player, "CCSPlayerController", "m_pInGameMoneyServices");
    }
    private void Purchase(CCSPlayerController? user, int item)
    {
        if (user is not { IsValid:true, IsBot:false } buyer || currentGame is not { } p) return;
        if (!Challenge.Shop(p.Mode) || phase != PlayState.Live || buyer.Team != HumanTeam(p) ||
            !buyer.PawnIsAlive || buyer.PlayerPawn.Value is not { IsValid:true } pawn)
        { buyer.PrintToChat(" [藏猫行动] 仅在突围或生存战斗阶段可购买，须存活。"); return; }
        int price = Challenge.Price(item);
        if (buyer.InGameMoneyServices == null || buyer.InGameMoneyServices.Account < price)
        { buyer.PrintToChat($" [藏猫行动] 金钱不足，需要 {price}。"); return; }
        switch (item)
        {
            case 0:
                if (pawn.Health >= 100) { buyer.PrintToChat(" [藏猫行动] 生命已满。"); return; }
                pawn.Health = Challenge.Heal(pawn.Health);
                Utilities.SetStateChanged(pawn, "CBaseEntity", "m_iHealth");
                break;
            case 1:
                if (pawn.ArmorValue >= 100) { buyer.PrintToChat(" [藏猫行动] 护甲已满。"); return; }
                pawn.ArmorValue = 100;
                Utilities.SetStateChanged(pawn, "CCSPlayerPawn", "m_ArmorValue");
                break;
            case 2:
                if (challenge.RescueUsed) { buyer.PrintToChat(" [藏猫行动] 本轮的团队救援已用完。"); return; }
                var mate = Roster().FirstOrDefault(x => !x.IsBot && x.Team == buyer.Team && !x.PawnIsAlive);
                if (mate == null) { buyer.PrintToChat(" [藏猫行动] 无需救援。"); return; }
                mate.Respawn();
                challenge.RescueUsed = true;
                Notice("一名队友已在出生点重返战斗，本回合救援已用完。");
                break;
            default: return;
        }
        Cash(buyer, -price);
        buyer.PrintToChat($" [藏猫行动] 已补给 · −{price}");
    }

    private static void Arm(CCSPlayerController c, string weapon)
    {
        c.RemoveWeapons();
        c.GiveNamedItem("weapon_knife");
        if (weapon != "knife") c.GiveNamedItem("weapon_" + weapon);
    }
    private void Equip(Plan p, CCSPlayerController c)
    {
        if (c.PlayerPawn.Value is not { IsValid:true } pawn || !c.PawnIsAlive || !equipped.Add(Id(c))) return;
        if (p.Mode == Challenge.Infection)
        {
            Arm(c,"knife");
            if (c.Team == HumanTeam(p))
            {
                c.GiveNamedItem("weapon_smokegrenade"); c.GiveNamedItem("weapon_flashbang");
            }
        }
        else if (p.Mode == Challenge.RandomArms)
            Arm(c, Challenge.Weapons[challenge.WeaponIndex]);
        else if (Challenge.Shop(p.Mode) && c.IsBot)
        {
            bool chief = challenge.IsBoss(p.Mode) && challenge.Boss < 0;
            if (chief) challenge.Boss = Id(c);
            int hp = challenge.EnemyHp(p.Mode, chief);
            pawn.MaxHealth = hp;
            pawn.Health = hp;
            Utilities.SetStateChanged(pawn, "CBaseEntity", "m_iHealth");
            if (p.Mode == Challenge.Waves) Arm(c, chief ? "negev" : challenge.WaveWeapon);
        }
    }
    private void Publish(Plan p, CCSPlayerController[] players)
    {
        int people = players.Count(c => !c.IsBot);
        int count = players.Length - people;
        string detail = $"{people} 人 · {count} 机";
        if (p.Mode == Challenge.Infection && phase == PlayState.Live)
            detail = $"幸存 {Survivors(p,players)} · {Math.Max(0, (int)Math.Ceiling(infectionEnd - Server.CurrentTime))} 秒";
        summary = challenge.Status(p.Mode) + " · " + detail + $" · {challenge.Wins}胜";
    }
    private int Survivors(Plan p, CCSPlayerController[] players) =>
        players.Count(c => !c.IsBot && c.PawnIsAlive && c.Team == HumanTeam(p) && !challenge.Turned.Contains(Id(c)));
    private void GameTick()
    {
        if (currentGame is not { } p) return;
        float now = Server.CurrentTime;
        if (phase == PlayState.Ended && p.Mode == Challenge.Infection && now >= restartAt)
        {
            // Some configurations ignore round termination when stock win
            // conditions are off. Recover if no round_start ever arrives.
            restartAt = now+8;
            Send("mp_restartgame 1");
        }
        if (phase is not (PlayState.Freeze or PlayState.Live)) return;
        var players = Roster();
        foreach (var c in players)
        {
            if (!Playing(c)) continue;
            int id = Id(c);
            CsTeam target = Team(challenge.TargetSide(p, id, c.IsBot));
            if (c.Team != target)
            {
                c.SwitchTeam(target);
                equipped.Remove(id);
                // Late arrivals can miss round_prestart. Correct a misplaced
                // spawn only during freeze, never grant a live free resurrection.
                if (phase == PlayState.Freeze && c.Team == target && c.PawnIsAlive) c.Respawn();
                continue;
            }
            if (!c.PawnIsAlive && p.Mode == Challenge.Infection && phase == PlayState.Live)
            {
                // A late teammate can take part in the current round without waiting 90s.
                if (challenge.CanReturn(id, now)) c.Respawn();
            }
            else if (c.IsBot && phase == PlayState.Live && p.Mode != Challenge.Infection &&
                     challenge.NewBot(id, now) && !c.PawnIsAlive)
                c.Respawn();
            if (c.PawnIsAlive)
            {
                challenge.DeadUntil.Remove(id);
                Equip(p, c);
            }
        }
        if (now - lastCensus >= 2)
        {
            lastCensus = now;
            ApplyBots(p,false);
        }
        Publish(p,players);
        if (p.Mode != Challenge.Infection) return;
        int alive = Survivors(p,players);
        hadSurvivor |= alive > 0;
        if (phase != PlayState.Live) return;
        float left = infectionEnd-now;
        int result = Challenge.Outcome(hadSurvivor,alive,left);
        if (result == 0)
        {
            if (!hadSurvivor) { infectionEnd = now + Challenge.InfectionSeconds; return; }
            if (now >= lastNotice)
            {
                Notice($"幸存者 {alive} 人 · 还需坚持 {Math.Ceiling(left)} 秒");
                lastNotice = now + (left <= 10 ? 3 : 15);
            }
            return;
        }
        bool safe = result > 0;
        EndRound(p,safe);
        Notice(safe ? "守住 90 秒，幸存者获胜！" : "全部感染，追捕者获胜！");
        var winner = safe ? HumanTeam(p) : EnemyTeam(p);
        var rules = Utilities.FindAllEntitiesByDesignerName<CCSGameRulesProxy>("cs_gamerules")
            .FirstOrDefault(x=>x.IsValid)?.GameRules;
        if (rules == null) { Send("mp_restartgame 2"); return; }
        try { rules.TerminateRound(3, winner == CsTeam.CounterTerrorist ? RoundEndReason.CTsWin : RoundEndReason.TerroristsWin); }
        catch (InvalidOperationException) { Send("mp_restartgame 2"); }
    }
}
