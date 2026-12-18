using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Commands;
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
    internal const int Half = 12, Regulation = Half * 2;
    internal static readonly string[] Titles = ["经典人机", "双人突围", "随机武器", "无尽生存", "感染模式"];
    internal static readonly string[] Weapons = ["deagle", "awp", "xm1014", "ssg08", "knife", "ak47", "nova",
        "p90", "glock", "m4a1", "negev", "taser", "mp9", "famas"];
    internal static readonly string[] Labels = ["沙漠之鹰", "AWP", "XM1014", "鸟狙", "纯刀", "AK-47", "新星",
        "P90", "格洛克", "M4A4", "内格夫", "电击枪", "MP9", "法玛斯"];
    internal int Stage { get; private set; } = 1;
    internal int Rounds { get; private set; }
    internal int Wins { get; private set; }
    internal bool MatchOver => Wins > Half || Rounds - Wins > Half || Rounds >= Regulation;
    internal void ResetScore() => Rounds = Wins = 0;
    internal void RecoverScore(int played, int ours, int theirs)
    {
        if (played <= Rounds || played >= Regulation || ours + theirs != played ||
            ours < Wins || theirs < Rounds - Wins || ours > Half || theirs > Half) return;
        Rounds = played;
        Wins = ours;
    }
    internal int WeaponIndex { get; private set; } = -1;
    internal bool RescueUsed;
    internal int Boss = -1;
    internal readonly HashSet<int> Turned = [];
    internal readonly Dictionary<int, float> DeadUntil = [];
    // Temporary roster changes belong to this match. The saved plan stays
    // untouched and remains encodable even when the host raises a side to ten.
    internal int? ManualBase { get; private set; }
    internal int Friends { get; private set; }
    internal string Loadout = "";
    private readonly Dictionary<int,string> spawnGuns = [];
    internal void RecordSpawn(int id) => spawnGuns[id] = Loadout;
    internal string TakeGun(int id) => spawnGuns.Remove(id,out string? gun) ? gun : "";
    private readonly HashSet<int> allies = [];
    private readonly HashSet<int> knownBots = [];
    internal void ResetRoster()
    {
        ManualBase = null; Friends = 0; allies.Clear();
    }
    internal void Tune(Plan old, Plan updated, int capacity, int humans)
    {
        if (old.Count == updated.Count) return;
        // A human may have displaced a bot since the last manual edit. An
        // enemy-only edit must not refill that vacated ally slot.
        if (old.Mode == Normal) Friends = AllyCount(old, capacity, humans);
        ManualBase = null;
    }
    internal int AllyCount(Plan p, int capacity, int humans) => p.Mode != Normal ? 0 :
        Math.Clamp(Math.Min(10 - humans, capacity - humans - EnemyCount(p, capacity, humans)), 0, Friends);
    internal string? Change(string action, Plan p, int capacity, int humans)
    {
        if (action == "clear") { ResetRoster(); return null; }
        if (action is not ("ctadd" or "ctsub" or "tadd" or "tsub")) return "不支持的操作";
        bool friendly = (action.StartsWith("ct", StringComparison.Ordinal) ? 0 : 1) == p.Side;
        int delta = action.EndsWith("add", StringComparison.Ordinal) ? 1 : -1;
        int enemy = EnemyCount(p, capacity, humans);
        int own = AllyCount(p, capacity, humans);
        if (friendly)
        {
            if (p.Mode != Normal) return "该玩法仅能调整敌方，经典人机支持双方";
            if (own+delta < 0) return "我方已经没有人机";
            if (own+delta+humans > 10) return "我方已满，每队最多 10 人（含真人）";
            if (own+delta+enemy+humans > capacity) return "房间人数已满";
            Friends = own+delta;
            return null;
        }
        // In classic mode the visible target can be below the saved plan
        // after a late join. Challenges still protect automatic reinforcements.
        int baseline = p.Mode == Normal ? enemy : ManualBase ?? p.Count;
        if (baseline+delta < 1)
            return enemy > 1 ? "敌方基数最低为 1，关卡增援不能移除" : "至少保留 1 名敌人";
        if (enemy+delta > 10) return "敌方已满，每队最多 10 人";
        if (enemy+delta+humans+own > capacity) return "房间人数已满";
        int? previous = ManualBase;
        ManualBase = baseline+delta == p.Count ? null : baseline+delta;
        if (EnemyCount(p,capacity,humans) == enemy)
        {
            ManualBase = previous;
            return "受关卡增援或房间人数限制，无法继续调整";
        }
        if (p.Mode == Normal) Friends = own;
        return null;
    }
    private void ObserveBots(IEnumerable<int> ids)
    {
        knownBots.Clear();
        knownBots.UnionWith(ids);
    }
    internal void AssignAllies(IEnumerable<(int id, bool onOurSide)> players, int target, int enemy)
    {
        // Preserve established allies and correct placements. If an ally
        // spawned on the wrong side, prefer the actual arrival to any
        // existing enemy. A reused ID need not be numerically larger.
        if (target == 0) { allies.Clear(); ObserveBots(players.Select(x=>x.id)); return; }
        var sorted = players.OrderByDescending(x => allies.Contains(x.id))
            .ThenByDescending(x => x.onOurSide).ThenBy(x => knownBots.Contains(x.id)).ToArray();
        ObserveBots(sorted.Select(x=>x.id));
        int already = sorted.Count(c=>c.onOurSide || allies.Contains(c.id));
        int available = Math.Max(already, sorted.Length - enemy);
        allies.Clear();
        foreach (var c in sorted.Take(Math.Min(available, Math.Min(target, sorted.Length-1)))) allies.Add(c.id);
    }
    // Side 0 means CT, 1 means T. Clear conversions for the next spawn even
    // before round_start, while the old round's scoreboard is still available.
    internal int TargetSide(Plan plan, int id, bool bot, bool beforeSpawn = false) =>
        (bot && (plan.Mode != Normal || !allies.Contains(id))) ||
        (!beforeSpawn && plan.Mode == Infection && Turned.Contains(id))
            ? 1 - plan.Side : plan.Side;
    internal void Forget(int id)
    {
        Turned.Remove(id); DeadUntil.Remove(id); existingBots.Remove(id); allies.Remove(id);
        spawnGuns.Remove(id); knownBots.Remove(id);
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
        // Respect the mode's actual server capacity. Converted players share
        // infected-team slots. Leave space for a late human in challenge modes.
        int room = Math.Max(0, capacity - humans);
        if (room > 1 && capacity > 10 && p.Mode != Normal) room--;
        int oneTeam = p.Mode == Infection ? Math.Max(1, 10 - Turned.Count) : 10;
        return Math.Min(Math.Min(room, oneTeam), (ManualBase ?? p.Count) + extra);
    }
    internal void Begin(int mode, Random random)
    {
        Turned.Clear(); DeadUntil.Clear(); RescueUsed = false; Boss = -1;
        spawnGuns.Clear();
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
        if (mode == Normal) return MatchOver;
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
        _ => "竞技"
    };
}

public sealed partial class Room : BasePlugin
{
    private bool rotateNow;
    private enum PlayState { Off, Restart, Freeze, Live, Ended }
    private PlayState phase;
    private Plan? currentGame;
    // Keep the original plan for saved presets, tuning and a new match. Only
    // roster operations and the live display follow the side for this half.
    private bool secondHalf, sawNativeScore;
    private Plan? ActiveGame => secondHalf && currentGame is { Mode:Challenge.Normal } p
        ? p with { Side = 1-p.Side } : currentGame;
    private static void CompetitiveDefaults()
    {
        Send($"mp_maxrounds {Challenge.Regulation};mp_halftime 1;mp_match_can_clinch 1;mp_overtime_enable 0;" +
             "mp_startmoney 800;mp_free_armor 0;mp_defuser_allocation 0");
    }
    private void ResetMatch()
    {
        // A new match on the same map keeps the player's bot/loadout choices.
        challenge.ResetScore();
        secondHalf = sawNativeScore = rotateNow = false;
        lastQuota = -1;
        bootTicks = recoveries = 0;
    }
    private bool NativeReset(CCSGameRules? rules)
    {
        if (rules == null || rules.WarmupPeriod) return false;
        if (rules.TotalRoundsPlayed > 0)
        {
            sawNativeScore = true;
            return false;
        }
        if (challenge.Rounds == 0 || rules.TotalRoundsPlayed != 0) return false;
        // A round counter can briefly lag the score. A positive team score
        // rules out a reset, even if a side swap is currently under way.
        var teams = Utilities.FindAllEntitiesByDesignerName<CCSTeam>("cs_team_manager")
            .Where(x => x.IsValid && x.TeamNum is 2 or 3).ToArray();
        if (teams.Any(x=>x.Score != 0)) return false;
        return sawNativeScore || (teams.Any(x=>x.TeamNum==2) && teams.Any(x=>x.TeamNum==3));
    }
    private void PrepareSides()
    {
        if (currentGame is not { Mode:Challenge.Normal }) return;
        // A prestart is the first safe moment to follow CS2's side swap.
        // Never reverse players while the last round is still being scored.
        var rules = Rules();
        // Some locally installed configs run late. Repair before players
        // spawn, without stripping bought items or resetting a live score.
        if ((ConVar<int>.Find("mp_maxrounds")?.Value ?? Challenge.Regulation) != Challenge.Regulation ||
            (ConVar<int>.Find("mp_free_armor")?.Value ?? 0) != 0 ||
            (ConVar<int>.Find("mp_defuser_allocation")?.Value ?? 0) != 0 ||
            (ConVar<int>.Find("mp_startmoney")?.Value ?? 800) != 800)
            CompetitiveDefaults();
        if (NativeReset(rules) || (challenge.MatchOver && rules is not { WarmupPeriod:true }))
        {
            ResetMatch();
            return;
        }
        if (rules is { WarmupPeriod:true } or { GameRestart:true }) return;
        if (!secondHalf && (challenge.Rounds >= Challenge.Half ||
            (phase != PlayState.Restart && rules != null &&
             rules.TotalRoundsPlayed >= Challenge.Half && rules.TotalRoundsPlayed < Challenge.Regulation)))
        {
            secondHalf = true;
            lastQuota = -1;
        }
    }
    private Challenge challenge = new();
    private readonly HashSet<int> equipped = [];
    private float infectionEnd, lastNotice, lastCensus, restartAt;
    private bool hadSurvivor;
    private bool? oldIgnoreWins;
    private bool? oldJoinAfterPlayer;
    private int? ManualEnemyBase => challenge.ManualBase;
    private int lastQuota = -1;
    private int lastFriendly, bootTicks, recoveries;
    private bool firstPlayerJoined;
    private readonly HashSet<int> joining = [];
    private readonly HashSet<int> entered = [];
    private readonly Dictionary<int,int> firstSpawn = [];
    private static readonly string[] Aiming = ["mixed", "body", "head"];
    private static readonly string[] GrenadeLevel = ["off", "less", "normal", "more", "max"];
    private static CsTeam Team(int side) => side == 0 ? CsTeam.CounterTerrorist : CsTeam.Terrorist;
    private static CsTeam HumanTeam(Plan p) => Team(p.Side);
    private static CsTeam EnemyTeam(Plan p) => Team(1 - p.Side);
    private static bool Playing(CCSPlayerController? player) =>
        player is { IsValid:true, IsHLTV:false } && player.UserId is >= 0 &&
        player.Team is CsTeam.Terrorist or CsTeam.CounterTerrorist;
    private static CCSPlayerController[] Roster() => Utilities.GetPlayers().Where(Playing).ToArray();
    private static CCSPlayerController[] Roster(out int capacity)
    {
        // Spectators and connecting humans occupy server slots, but do not
        // consume positions on either team. Use one snapshot for both counts.
        var clients = Utilities.GetPlayers();
        int reserved = clients.Count(c => c is { IsValid:true, IsHLTV:false, IsBot:false } && !Playing(c));
        capacity = Math.Max(0, Server.MaxPlayers - reserved);
        return clients.Where(Playing).ToArray();
    }
    private static CCSGameRules? Rules() => Utilities.FindAllEntitiesByDesignerName<CCSGameRulesProxy>("cs_gamerules")
        .FirstOrDefault(x=>x.IsValid)?.GameRules;
    private void JoinHumans(Plan p)
    {
        var humans = Utilities.GetPlayers().Where(c => c.IsValid && !c.IsHLTV &&
            !c.IsBot && c.UserId is >= 0).ToArray();
        firstPlayerJoined |= humans.Any(Playing);
        foreach (var c in humans)
        {
            // A single host can initially be put in spectator by the team
            // picker. Never pull a deliberate spectator back after entry.
            if (c.Team == CsTeam.None ||
                (!firstPlayerJoined && humans.Length == 1 && c.Team == CsTeam.Spectator))
            {
                if (joining.Add(Id(c)) || bootTicks % 6 == 0)
                    c.ChangeTeam(Team(challenge.TargetSide(p,Id(c),false)));
            }
            if (Playing(c))
            {
                firstPlayerJoined = true;
                joining.Remove(Id(c));
                if (entered.Add(Id(c)) && !c.PawnIsAlive) firstSpawn[Id(c)] = 3;
                if (c.PawnIsAlive) firstSpawn.Remove(Id(c));
            }
        }
    }
    private void AssignTeams(Plan p, CCSPlayerController[] players, int capacity)
    {
        var bots = players.Where(c=>c.IsBot).Select(c=>(Id(c),c.Team == HumanTeam(p)));
        int humans = players.Count(c=>!c.IsBot);
        challenge.AssignAllies(bots,challenge.AllyCount(p,capacity,humans),
                               challenge.EnemyCount(p,capacity,humans));
    }
    private static int Id(CCSPlayerController player) => player.UserId ?? -1;
    private static void Notice(string message) => Server.PrintToChatAll(" [藏猫行动] " + message);
    private static void Send(string commands) => Server.ExecuteCommand(commands);

    private HookResult ConsoleAdd(CCSPlayerController? caller, CommandInfo command, string action)
    {
        // Only a running private listen server is managed here. The engine
        // reports its console as null, and the listen player occupies slot 0.
        // Never promote a guest's command to a privileged roster change.
        if (!started || ending || changing != null || ActiveGame is not { Mode: Challenge.Normal } ||
            command.ArgCount != 1 ||
            (caller != null && caller is not { IsValid:true, IsBot:false, IsHLTV:false, Slot:0 }))
            return HookResult.Continue;

        // Change the saved target before adding a bot. Otherwise the next
        // roster check moves the new ally to the other team or drops it.
        string response = Quick(action);
        command.ReplyToCommand("[藏猫行动] " + response);
        return HookResult.Handled;
    }

    private void GameLoad()
    {
        AddCommandListener("bot_add_ct", (player, command) => ConsoleAdd(player,command,"ctadd"), HookMode.Pre);
        AddCommandListener("bot_add_t", (player, command) => ConsoleAdd(player,command,"tadd"), HookMode.Pre);
        RegisterEventHandler<EventRoundPrestart>((_,_) =>
        {
            // SwitchTeam keeps the live pawn's location and weapons. Reunite
            // the party before CS2 picks its spawn points, including former
            // infected players. Spectators and unassigned clients stay put.
            PrepareSides();
            if (ActiveGame is { } plan)
            {
                var active = Roster(out int capacity);
                AssignTeams(plan, active, capacity);
                foreach (var c in active)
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
            if (ActiveGame is { } p && phase == PlayState.Live && (ev.Winner == 2 || ev.Winner == 3))
                EndRound(p, ev.Winner == (int)HumanTeam(p));
            return HookResult.Continue;
        });
        RegisterEventHandler<EventPlayerSpawn>((ev,_) =>
        {
            // Event wrappers expire after the callback. Do not pass them to timers.
            if (ev.Userid is { IsValid:true } who)
            {
                equipped.Remove(Id(who)); scoutIssued.Remove(Id(who));
                if (who.IsBot && currentGame?.Mode is Challenge.Normal or Challenge.Duo)
                    challenge.RecordSpawn(Id(who));
            }
            return HookResult.Continue;
        });
        RegisterEventHandler<EventPlayerDeath>((ev,_) =>
        {
            if (ev.Userid is { IsValid:true, IsBot:false } human && Playing(human))
            {
                entered.Add(Id(human)); firstSpawn.Remove(Id(human));
            }
            if (phase != PlayState.Live || ActiveGame is not { } p || ev.Userid is not { IsValid:true } dead ||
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
                equipped.Remove(id); joining.Remove(id); challenge.Forget(id);
                entered.Remove(id); firstSpawn.Remove(id);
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
    // Preserve the map's previous gravity when changing maps, starting a new
    // plan or returning to classic rules. No client-side binds are replaced.
    private readonly HashSet<int> scoutIssued = [];
    private float? previousGravity;
    private void RestoreScouts()
    {
        if (previousGravity is not { } gravity) return;
        if (ConVar<float>.Find("sv_gravity") is { } g && Math.Abs(g.Value-230f)<0.01f)
            g.Value=gravity;
        previousGravity=null;
        Send("mp_give_player_c4 1;mp_buytime 20");
    }
    private string Scouts(bool enable)
    {
        if(currentGame is not {Mode:Challenge.Normal}) return "跳狙仅限经典人机";
        if(enable==previousGravity.HasValue) return enable ? "已在跳狙模式" : "当前是普通规则";
        if(enable)
        {
            if(ConVar<float>.Find("sv_gravity") is not { } gravity)return "当前房间不支持重力设置";
            previousGravity=gravity.Value;
            gravity.Value=230f;
            Send("mp_give_player_c4 0;mp_buytime 0");
        }
        else RestoreScouts();
        Quick("restart");
        return enable ? "跳狙飞人 · 全员配发 SSG 08" : "已恢复经典人机";
    }
    private void GameUnload()
    {
        RestoreScouts();
        var old = currentGame;
        bool? original = oldIgnoreWins;
        oldIgnoreWins = null;
        phase = PlayState.Off; currentGame = null; challenge = new(); secondHalf = sawNativeScore = false;
        equipped.Clear(); joining.Clear(); entered.Clear(); firstSpawn.Clear();
        lastQuota = -1; hadSurvivor = firstPlayerJoined = false;
        bootTicks = recoveries = lastFriendly = 0;
        infectionEnd = lastNotice = lastCensus = restartAt = 0;
        // Restore the previous map's victory policy synchronously. An infection
        // match must not disable ordinary round endings on a later workshop map.
        if (old != null && original.HasValue &&
            ConVar<bool>.Find("mp_ignore_round_win_conditions") is { } rule &&
            Challenge.RestoreWinRule(old.Mode, original.Value, rule.Value))
            rule.Value = original.Value;
        if (oldJoinAfterPlayer == true && ConVar<bool>.Find("bot_join_after_player") is { } wait && !wait.Value)
            wait.Value = true;
        oldJoinAfterPlayer = null;
    }
    private string Quick(string action)
    {
        if (ActiveGame is not { } p || phase == PlayState.Off) return "请先应用开局";
        if (action == "restart")
        {
            if (p.Mode == Challenge.Normal)
            {
                ResetMatch();
                p = currentGame!;
            }
            phase = PlayState.Restart;
            rotateNow = false;
            bootTicks = recoveries = 0;
            LaunchRound(p);
            return p.Mode == Challenge.Normal ? "重开比赛，比分清零，保留手调人数" : "正在重开本轮，保留手调人数";
        }
        var players = Roster(out int capacity);
        // A previous bot or replacement may have arrived since the last tick.
        // Account for it before changing the target, even for rapid additions.
        if (p.Mode == Challenge.Normal && action is "ctadd" or "tadd")
            AssignTeams(p, players, capacity);
        var error = challenge.Change(action,p,capacity,players.Count(c=>!c.IsBot));
        if (error != null) return error;
        ApplyBots(p,false,force:true,addSide:action switch { "ctadd"=>0, "tadd"=>1, _=>null });
        int enemy = lastQuota-lastFriendly;
        string reply = action == "clear" ? "已清空我方人机，敌方恢复方案" :
            $"人机目标 CT {(p.Side==0 ? lastFriendly : enemy)} / T {(p.Side==1 ? lastFriendly : enemy)}";
        Notice(reply);
        return reply;
    }
    private string SetLoadout(string action)
    {
        if (currentGame is not { } p || phase == PlayState.Off) return "请先应用开局";
        if (p.Mode is not (Challenge.Normal or Challenge.Duo)) return "仅经典人机和双人突围支持指定枪械";
        if (previousGravity.HasValue) return "请先关闭跳狙飞人";
        if (action == "gunauto")
        {
            challenge.Loadout = "";
            return "人机下次出生恢复自动配枪";
        }
        string weapon = HideoutShared.RoomActions.Weapon(action);
        if (string.IsNullOrEmpty(weapon)) return "不支持的枪械";
        challenge.Loadout = weapon;
        return $"人机下次出生使用 {weapon}";
    }
    private void GameApply(Plan p, string action)
    {
        if (action == "tune")
        {
            if (currentGame is not { } previous || phase == PlayState.Off)
                throw new InvalidOperationException("请先开始一局。");
            if (p.Mode != previous.Mode || p.Side != previous.Side || p.Arena != previous.Arena)
                throw new InvalidOperationException("换玩法、地图或阵营请使用重新开局。");
            var active = Roster(out int capacity);
            challenge.Tune(previous,p,capacity,active.Count(c=>!c.IsBot));
            currentGame = p;
            p = ActiveGame!;
            ApplyBots(p, true);
            Notice($"调整敌人至 {lastQuota-lastFriendly} 名，难度用于新加入的机器人。");
            Publish(p, Roster());
            return;
        }
        if (action is not ("start" or "next" or "reset")) throw new InvalidOperationException("无效操作。");
        if (action == "next" && p.Mode == Challenge.Normal) return;
        if (currentGame == null && ConVar<bool>.Find("mp_ignore_round_win_conditions") is { } rule)
            oldIgnoreWins = rule.Value;
        if (currentGame == null && ConVar<bool>.Find("bot_join_after_player") is { } wait)
            oldJoinAfterPlayer = wait.Value;
        if(action!="next") RestoreScouts();
        bool advance = action == "next" && currentGame is { } old && p.Mode == old.Mode &&
                       p.Arena == old.Arena && p.Side == old.Side;
        // If a win/loss has already selected the next stage, "next" should
        // only skip intermission, never apply a second stage increment.
        if (advance) challenge.Advance(p.Mode, phase == PlayState.Ended);
        else challenge = new Challenge();
        currentGame = p; phase = PlayState.Restart; equipped.Clear(); secondHalf = sawNativeScore = false;
        rotateNow = false; lastCensus = 0; bootTicks = recoveries = 0;
        string human = p.Side == 0 ? "CT" : "T";
        string enemy = p.Side == 0 ? "T" : "CT";
        bool plague = p.Mode == Challenge.Infection;
        bool locked = plague || p.Mode == Challenge.RandomArms;
        // Keep local bot defaults without executing the user's cfg or
        // relying on protected loadout commands.
        Send("bot_allow_rogues 0;bot_allow_grenades 0;bot_eco_limit 2800;bot_auto_follow 0;" +
             "bot_defer_to_human_items 0;bot_defer_to_human_goals 0");
        Send("mp_autoteambalance 0;mp_limitteams 0;mp_respawn_on_death_ct 0;mp_respawn_on_death_t 0;" +
             "mp_timelimit 0;mp_overtime_enable 0;mp_halftime_pausetimer 0");
        Send($"mp_ignore_round_win_conditions {(plague ? 1 : 0)};mp_death_drop_gun {(locked ? 0 : 1)};" +
             $"mp_buy_allow_guns {(locked ? 0 : 255)};mp_buy_allow_grenades {(locked ? 0 : 1)};" +
             $"mp_give_player_c4 {(p.Mode <= Challenge.Duo ? 1 : 0)}");
        if (p.Mode == Challenge.Normal)
        {
            // The engine loads competitive.cfg before this point. Reassert
            // match and economy settings after local/offline bot configs.
            CompetitiveDefaults();
            Send("mp_humanteam any;" +
                 "mp_roundtime 1.92;mp_roundtime_defuse 1.92;mp_roundtime_hostage 1.92;mp_c4timer 40");
            Send("mp_maxmoney 16000;mp_afterroundmoney 0;mp_starting_losses 1;" +
                 "mp_buytime 20;mp_buy_anywhere 0;mp_freezetime 15");
            Send("mp_playercashawards 1;mp_teamcashawards 1;cash_team_bonus_shorthanded 1000;" +
                 "mp_friendlyfire 1;mp_solid_teammates 1;mp_drop_knife_enable 0;mp_forcecamera 1");
            Send("sv_enablebunnyhopping 0;sv_autobunnyhopping 0;sv_jump_spam_penalty_time 0.015625;" +
                 "sv_timebetweenducks 0.4;sv_staminajumpcost 0.08;sv_standable_normal 0.7");
        }
        else
        {
            // Challenges must span multiple rounds, even with rotation off.
            Send("mp_maxrounds 100;mp_match_can_clinch 0;mp_halftime 0;mp_friendlyfire 0;" +
                 "mp_freezetime 4;mp_roundtime_defuse 3;mp_roundtime 3");
            Send($"mp_humanteam {(plague ? "any" : human)};mp_buytime {(locked ? 0 : 45)};" +
                 $"mp_startmoney {(Challenge.Shop(p.Mode) ? 2500 : 1000)}");
        }
        Send($"bot_auto_vacate 1;bot_join_after_player 0;bot_quota_mode normal;bot_kick;bot_join_team {enemy}");
        if(previousGravity.HasValue) Send("mp_give_player_c4 0;mp_buytime 0");
        LaunchRound(p);
    }
    private void LaunchRound(Plan p)
    {
        JoinHumans(p);
        ApplyBots(p, true);
        Send("mp_warmup_pausetimer 0;mp_warmup_end;mp_restartgame 1");
        summary = Challenge.Titles[p.Mode] + " · 正在入队";
    }
    private void ApplyBots(Plan p, bool tune, bool force = false, int? addSide = null)
    {
        var players = Roster(out int capacity);
        int humans = players.Count(x=>!x.IsBot);
        int friendly = challenge.AllyCount(p,capacity,humans);
        int target = challenge.EnemyCount(p, capacity, humans) + friendly;
        int present = players.Length-humans;
        if (target != lastQuota && phase == PlayState.Live && p.Mode != Challenge.Infection)
            challenge.ExpectBots(players.Where(c=>c.IsBot).Select(Id),target,Server.CurrentTime);
        if (tune)
        {
            // Existing bot difficulties are engine-owned; no mass kick during live tuning.
            Send($"sv_auto_adjust_bot_difficulty 0;bot_difficulty {p.Skill};custom_bot_difficulty {p.Skill+2}");
            Send($"bot_aim {Aiming[p.Aim]};bot_nades {GrenadeLevel[p.Nades]}");
        }
        if (force || tune || target != lastQuota || friendly != lastFriendly || present != target)
        {
            int ownNow = players.Count(c=>c.IsBot && c.Team==HumanTeam(p));
            // One explicit addition per click/command. The generic form is a
            // different engine command, so it cannot reenter ConsoleAdd.
            // Write the final quota last, including if CS2 changes it on add.
            bool add = addSide.HasValue && present < target;
            int joiningSide = add ? addSide!.Value : ownNow < friendly ? p.Side : 1-p.Side;
            string side = joiningSide == 0 ? "CT" : "T";
            string spawn = add ? (joiningSide == 0 ? "bot_add ct;" : "bot_add t;") : "";
            Send($"bot_join_after_player 0;bot_quota_mode normal;bot_join_team {side};{spawn}bot_quota {target}");
        }
        lastQuota = target; lastFriendly = friendly;
    }
    private void BeginRound()
    {
        PrepareSides();
        if (ActiveGame is not { } p) return;
        bootTicks = 0;
        phase = PlayState.Freeze; scoutIssued.Clear();
        challenge.Begin(p.Mode, Random.Shared);
        // CS2 may deliver player_spawn before round_start. Snapshot the
        // current loadout for those bots as well as later spawn callbacks.
        if (p.Mode is Challenge.Normal or Challenge.Duo)
            foreach (var c in Roster().Where(c=>c.IsBot)) challenge.RecordSpawn(Id(c));
        hadSurvivor = false; equipped.Clear();
        infectionEnd = lastNotice = restartAt = 0;
        ApplyBots(p, false);
        string detail = p.Mode switch
        {
            Challenge.RandomArms => "全场同款装备，本轮禁止购买。",
            Challenge.Infection => "小刀追捕。幸存者可用烟闪，躲过 90 秒获胜。被淘汰后加入感染方。",
            Challenge.Duo => "完成 10 关，失败重试当前关卡。",
            Challenge.Waves => challenge.IsBoss(p.Mode) ? "首领入场，先集火高血量敌人！" : "全员倒下将回到第 1 波。",
            _ => $"我方 {(p.Side == 0 ? "CT" : "T")} · {challenge.Wins}∶{challenge.Rounds-challenge.Wins} · " +
                 (challenge.Rounds == Challenge.Half ? "已换边，重新开始手枪局。" : "12 回合换边，先赢 13 回合获胜。")
        };
        Notice(challenge.Status(p.Mode) + " · " + detail);
        if (Challenge.Shop(p.Mode)) Notice("击杀额外 +500。聊天 !heal 1000 加血，!armor 1500 补甲，!rescue 2000 救人。");
        Publish(p, Roster());
    }
    private void OpenRound()
    {
        if (phase != PlayState.Freeze || ActiveGame is not { } p) return;
        var active = Roster();
        var rules = Rules();
        // Some same-map restarts only publish a fresh scoreboard during freeze.
        if (p.Mode == Challenge.Normal && NativeReset(rules))
        {
            ResetMatch();
            p = ActiveGame!;
            ApplyBots(p,false,force:true);
        }
        if (rules is { WarmupPeriod:true } or { MatchWaitingForResume:true } ||
            !active.Any(c=>!c.IsBot && c.Team==HumanTeam(p)) ||
            !active.Any(c=>c.IsBot && c.Team==EnemyTeam(p))) return;
        if (p.Mode == Challenge.Normal && rules != null && rules.TotalRoundsPlayed > challenge.Rounds)
        {
            // Teams have finished switching at freeze end. Only trust a
            // consistent native score if a round-end callback was missed.
            var teams = Utilities.FindAllEntitiesByDesignerName<CCSTeam>("cs_team_manager")
                .Where(team=>team.IsValid).ToArray();
            var ours = teams.FirstOrDefault(team=>team.TeamNum==(byte)HumanTeam(p));
            var theirs = teams.FirstOrDefault(team=>team.TeamNum==(byte)EnemyTeam(p));
            if (ours != null && theirs != null)
                challenge.RecoverScore(rules.TotalRoundsPlayed,ours.Score,theirs.Score);
        }
        phase = PlayState.Live;
        recoveries = 0;
        // Wait until the freeze-time buying scripts have run.
        foreach (var c in active) EquipChosenGun(p,c);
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
        if (p.Mode == Challenge.Normal) Publish(p, Roster());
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
    private void EquipChosenGun(Plan p, CCSPlayerController c)
    {
        if(previousGravity.HasValue)
        {
            if(c.PawnIsAlive && c.PlayerPawn.Value is { IsValid:true } && scoutIssued.Add(Id(c))) Arm(c,"ssg08");
            return;
        }
        if (p.Mode is not (Challenge.Normal or Challenge.Duo) || !c.IsBot ||
            !c.PawnIsAlive || c.PlayerPawn.Value is not {IsValid:true}) return;
        string gun = challenge.TakeGun(Id(c));
        if (gun.Length == 0) return;
        bool HasBomb() => c.PlayerPawn.Value?.WeaponServices?.MyWeapons
            .Any(w=>w.Value is {IsValid:true,DesignerName:"weapon_c4"}) == true;
        bool carrier = HasBomb();
        Arm(c,gun);
        if (carrier && !HasBomb()) c.GiveNamedItem("weapon_c4");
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
        string caption = previousGravity.HasValue ? "跳狙飞人" : challenge.Status(p.Mode);
        if (p.Mode == Challenge.Normal)
        {
            int lost = challenge.Rounds-challenge.Wins;
            string status = challenge.MatchOver ?
                (challenge.Wins == lost ? "平局" : challenge.Wins > lost ? "比赛胜利" : "比赛落败") :
                phase == PlayState.Ended && challenge.Rounds == Challenge.Half ? "中场换边" :
                $"第 {challenge.Rounds+1} 回合";
            summary = $"{caption} · 我方 {(p.Side==0 ? "CT" : "T")} · {challenge.Wins}∶{lost} · {status}";
            return;
        }
        summary = caption + " · " + detail + (ManualEnemyBase is int n ? $" · 手调 {n}" : $" · {challenge.Wins}胜");
    }
    private int Survivors(Plan p, CCSPlayerController[] players) =>
        players.Count(c => !c.IsBot && c.PawnIsAlive && c.Team == HumanTeam(p) && !challenge.Turned.Contains(Id(c)));
    private bool Waiting(Plan p, CCSPlayerController[] players, int capacity)
    {
        if (phase is not (PlayState.Restart or PlayState.Freeze)) return false;
        bool host = players.Any(c=>!c.IsBot && c.Team==HumanTeam(p));
        bool opponents = players.Any(c=>c.IsBot && c.Team==EnemyTeam(p));
        if (!opponents && players.Count(c=>!c.IsBot) >= capacity)
        {
            summary = "房间已满，需留一个位置给敌方人机";
            return true;
        }
        var rules = Rules();
        bool blocked = rules == null || rules.WarmupPeriod || rules.MatchWaitingForResume ||
                       rules.GameRestart || rules.RoundEndWinnerTeam is 2 or 3;
        // Only infer missed events from the engine's state, after letting the
        // requested restart happen. Never start the survival clock in warmup.
        if (host && opponents && !blocked && bootTicks >= 8)
        {
            if (phase == PlayState.Restart) BeginRound();
            if (rules is { FreezePeriod:false }) OpenRound();
        }
        if (phase == PlayState.Live) return false;
        if (bootTicks >= 16 && bootTicks % 16 == 0 && recoveries < 3 &&
            (!host || !opponents || blocked))
        {
            recoveries++;
            if (rules is { MatchWaitingForResume:true }) Send("mp_unpause_match");
            // A quota already set to the requested value can be a no-op after
            // a failed first connection. Add one opponent, then restore quota.
            if (host && !opponents && !players.Any(c=>c.IsBot))
                Send(p.Side == 0 ? "bot_add t" : "bot_add ct");
            ApplyBots(p,false,force:true);
            // The initial solo recovery must never reset a scored match
            // during a buy period, halftime or while bots reconnect.
            if (p.Mode != Challenge.Normal || (challenge.Rounds == 0 && (rules == null || rules.TotalRoundsPlayed == 0)))
                Send("mp_warmup_pausetimer 0;mp_warmup_end;mp_restartgame 1");
        }
        string progress = !host ? "等待入队，请按 M 选队" : !opponents ? "补充敌方人机" :
            rules is { WarmupPeriod:true } ? "结束热身中" :
            rules is { MatchWaitingForResume:true } ? "等待恢复比赛" : "准备战斗";
        if (recoveries >= 3 && (blocked || !host || !opponents)) progress += " · 可重开本轮";
        if (p.Mode == Challenge.Normal && host && opponents && !blocked) Publish(p,players);
        else summary = challenge.Status(p.Mode) + " · " + progress;
        return phase == PlayState.Restart;
    }
    private void GameTick()
    {
        if (ActiveGame is not { } p) return;
        float now = Server.CurrentTime;
        if (phase == PlayState.Ended && p.Mode == Challenge.Infection && now >= restartAt)
        {
            // Some configurations ignore round termination when stock win
            // conditions are off. Recover if no round_start ever arrives.
            restartAt = now+8;
            Send("mp_restartgame 1");
        }
        if (phase is not (PlayState.Restart or PlayState.Freeze or PlayState.Live)) return;
        bootTicks++;
        JoinHumans(p);
        var players = Roster(out int capacity);
        if (now - lastCensus >= 2 || bootTicks % 8 == 0)
        {
            lastCensus = now;
            ApplyBots(p,false);
        }
        AssignTeams(p, players, capacity);
        if (phase == PlayState.Restart && bootTicks >= 4)
        {
            // Recovery for a missed prestart event, including a previous map
            // where the host was playing the opposite side.
            foreach (var c in players)
            {
                var side = Team(challenge.TargetSide(p,Id(c),c.IsBot,beforeSpawn:true));
                if (c.Team != side) c.SwitchTeam(side);
            }
        }
        if (Waiting(p,players,capacity)) return;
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
            // A successful join does not guarantee a spawned pawn. Grant a
            // single first entry, never a resurrection after player_death.
            if (!c.IsBot && !c.PawnIsAlive && firstSpawn.ContainsKey(id) &&
                --firstSpawn[id] <= 0 && c.PlayerPawn.Value is { IsValid:true })
            {
                firstSpawn.Remove(id);
                c.Respawn();
            }
            else if (!c.PawnIsAlive && p.Mode == Challenge.Infection && phase == PlayState.Live)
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
                if (phase == PlayState.Live) EquipChosenGun(p,c);
            }
        }
        if (phase != PlayState.Live) return;
        Publish(p,players);
        if (p.Mode != Challenge.Infection) return;
        int alive = Survivors(p,players);
        hadSurvivor |= alive > 0;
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
        var rules = Rules();
        if (rules == null) { Send("mp_restartgame 2"); return; }
        try { rules.TerminateRound(3, winner == CsTeam.CounterTerrorist ? RoundEndReason.CTsWin : RoundEndReason.TerroristsWin); }
        catch (InvalidOperationException) { Send("mp_restartgame 2"); }
    }
}
