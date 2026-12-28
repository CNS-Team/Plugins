using EdgeStitch.Config;
using Terraria;
using UnifierTSL;
using UnifierTSL.Servers;

namespace EdgeStitch.Core;

// Every update reads and writes only the current world's game state. No world objects
// are queued for later work. Identity changes invalidate the whole chain's snapshot.
internal sealed class WorldSync
{
    private readonly object gate = new();
    private EdgeStitchConfig? current;
    private ServerContext[] members = [];
    private object[] providers = [];
    private Guid[]? rpgWorlds;
    private bool SameWorlds() => members.Length == 3 && members.All(s => s.IsRunning)
        && Enumerable.Range(0, 3).All(i => ReferenceEquals(providers[i], members[i].WorldDataProvider)
            && (rpgWorlds == null || members[i].Main.ActiveWorldFileData?.UniqueId == rpgWorlds[i]));
    private readonly Dictionary<ServerContext, long> lastReport = [];
    private ulong progress;
    private bool hard;
    private SeasonProgress? season;
    private readonly HashSet<Guid> pendingWall = [];
    private const ulong WallBit = SeasonProgress.WallBit;
    private ServerContext? starting, converting;
    private bool startConsumed;

    // StartHardmode 是公开入口。只放行本图更新中刚登记的一次原版调用。
    public bool ConsumeStart(ServerContext world)
    {
        lock (gate)
        {
            if (starting != world || startConsumed || !SameWorlds() || !world.Dispatcher.CheckAccess()) return false;
            startConsumed = true;
            return true;
        }
    }

    public string? SideDenial(ServerContext world, int index)
    {
        lock (gate)
        {
            if (season == null || current?.RequireRpgAdmission != true || !SameWorlds() ||
                index is not (0 or 2) || members[index] != world || members[1].Main.hardMode)
                return "三图同步尚未就绪。";
            return season.SideDenial(index, world.Main.hardMode);
        }
    }

    public bool Ready(ServerContext server)
    {
        lock (gate) return season != null && SameWorlds() && members.Contains(server);
    }

    public void WallDefeated(ServerContext server, EdgeStitchConfig cfg)
    {
        lock (gate)
        {
            int index = cfg.Index(server.Name);
            if (!SurvivalPolicy.CountsWall(cfg.RequireRpgAdmission, index)) return;
            if (cfg.RequireRpgAdmission && (season == null || !SameWorlds() || members[1] != server ||
                server.Main.hardMode || (progress & WallBit) != 0)) return;
            pendingWall.Add(server.Main.ActiveWorldFileData.UniqueId);
            if (season == null || !SameWorlds() || !members.Contains(server)) return;
            try { RecordWall(); }
            catch (IOException ex) { TShockAPI.TShock.Log.Error("[EdgeStitch] 肉山首杀待重试 " + ex.Message); }
            catch (UnauthorizedAccessException ex) { TShockAPI.TShock.Log.Error("[EdgeStitch] 无法保存肉山首杀 " + ex.Message); }
        }
    }

    private void RecordWall()
    {
        season!.Add(WallBit);
        progress |= WallBit;
        hard = true;
        pendingWall.Clear();
    }
    private Snapshot? reference;
    private long nextConversion;

    private sealed record Snapshot(long Stamp, bool Day, double Time, int Moon,
        bool Raining, int RainTime, float Rain, float Wind, float TargetWind, int Clouds);

    public (int[] Bosses, int[] Events)? Report(ServerContext world)
    {
        ulong flags;
        lock (gate)
        {
            if (season == null || !members.Contains(world) || !SameWorlds()) return null;
            flags = progress;
        }
        return SurvivalPolicy.Query(flags);
    }

    public bool HasProgress(ServerContext world, EdgeStitchConfig cfg, int bit)
    {
        lock (gate)
            return cfg.Enabled && cfg.SyncProgress && ReferenceEquals(cfg, current)
                && members.Contains(world) && SameWorlds() && (progress & (1UL << bit)) != 0;
    }

    public void Tick(ServerContext server, EdgeStitchConfig cfg)
    {
        if (!cfg.Enabled || !cfg.SyncEnabled
            || !server.IsRunning || cfg.WorldChain.Count != 3) return;
        long now = Environment.TickCount64;
        Snapshot? snapshot;
        bool convert = false;
        ulong shared, local = 0;
        lock (gate)
        {
            var available = UnifiedServerCoordinator.Servers;
            var chain = cfg.WorldChain.Select(name => available.FirstOrDefault(s => s.IsRunning &&
                string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase))).OfType<ServerContext>().ToArray();
            if (chain.Length != 3 || chain.Distinct().Count() != 3 || !chain.Contains(server)
                || !string.Equals(chain[1].Name, cfg.ReferenceWorld, StringComparison.OrdinalIgnoreCase)) return;
            // 必需模式禁止在线切换身份。普通配置重载时保留正在执行的原版转化。
            if (cfg.RequireRpgAdmission && current?.RequireRpgAdmission == true) current = cfg;
            if (!ReferenceEquals(current, cfg) || !chain.SequenceEqual(members)
                || !SameWorlds())
            {
                season = null;
                current = null;
                var ids = cfg.Survival ? chain.Select(s => s.Main.ActiveWorldFileData.UniqueId).ToArray() : null;
                var ledger = ids != null ? new SeasonProgress(
                    Path.Combine(TShockAPI.TShock.SavePath, "EdgeStitch", "progress"),
                    ids, cfg.RequireRpgAdmission) : null;
                if (cfg.Split && chain[1].Main.hardMode)
                    throw new InvalidDataException("分区生存中图已困难化。请离线恢复或换图，不能通过清空标志回退。");
                season = ledger;
                current = cfg;
                members = chain;
                rpgWorlds = cfg.RequireRpgAdmission ? ids : null;
                providers = chain.Select(s => (object)s.WorldDataProvider).ToArray();
                lastReport.Clear();
                progress = season?.Flags ?? 0;
                reference = null;
                hard = (progress & WallBit) != 0;
                nextConversion = 0;
                starting = converting = null;
                if (cfg.RequireRpgAdmission)
                {
                    pendingWall.Clear();
                    foreach (int side in new[] { 0, 2 })
                    {
                        bool nativeHard = chain[side].Main.hardMode;
                        if (!season!.CanStart(side, nativeHard) && season.SideDenial(side, nativeHard) != null &&
                            (nativeHard || hard))
                            TShockAPI.TShock.Log.Warning($"[EdgeStitch] {chain[side].Name} 转化记录和地图状态待核对，入口关闭，不自动重转。");
                    }
                }
                TShockAPI.TShock.Log.Info($"[EdgeStitch] 三图同步就绪，模式={cfg.Mode}，基准={cfg.ReferenceWorld}，昼夜={cfg.SyncClock}，天气={cfg.SyncWeather}，击败={cfg.SyncProgress}，困难转化={cfg.SyncHardmode}。");
            }
            int index = Array.IndexOf(chain, server);
            var policy = new SurvivalPolicy(cfg.Split);
            if (season != null && pendingWall.Count > 0 &&
                (cfg.RequireRpgAdmission ? pendingWall.Contains(chain[1].Main.ActiveWorldFileData.UniqueId) :
                    chain.Any(s => pendingWall.Contains(s.Main.ActiveWorldFileData.UniqueId)))) RecordWall();
            var main = server.Main;
            var source = chain[ClockPolicy.Source(chain[0].ActivePlayerCount, chain[1].ActivePlayerCount, chain[2].ActivePlayerCount)];
            if (ReferenceEquals(server, source))
                reference = new(now, main.dayTime, main.time, main.moonPhase, main.raining, main.rainTime,
                    main.maxRaining, main.windSpeedCurrent, main.windSpeedTarget, main.numClouds);
            snapshot = ReferenceEquals(server, source) ? null : reference;
            if (cfg.SyncProgress)
            {
                local = ReadProgress(server);
                ulong next = progress | policy.NativeProgress(index, local);
                if (cfg.Survival && !policy.Protected(index) && SurvivalPolicy.InferWall(cfg.RequireRpgAdmission, main.hardMode)) next |= WallBit;
                // Both bosses share downedBoss2. Their individual bag criteria use the bestiary.
                if (server.NPC.downedBoss2)
                {
                    if ((progress & (1UL << 34)) == 0 && LazyAPI.Utility.GameProgress.InBestiaryDB(server, Terraria.ID.NPCID.EaterofWorldsHead)) next |= 1UL << 34;
                    if ((progress & (1UL << 35)) == 0 && LazyAPI.Utility.GameProgress.InBestiaryDB(server, Terraria.ID.NPCID.BrainofCthulhu)) next |= 1UL << 35;
                }
                // PGameAPI records a completed eclipse on the first Mothron kill.
                if (season != null && !policy.Protected(index) && (next & (1UL << SurvivalPolicy.Eclipse)) == 0
                    && server.ContentSamples.NpcPersistentIdsByNetIds.TryGetValue(477, out var mothron)
                    && main.BestiaryTracker?.Kills?.GetKillCount(mothron) > 0)
                    next |= 1UL << SurvivalPolicy.Eclipse;
                season?.Add(next);
                progress = next;
            }
            shared = progress;
            // Native WorldGen marks hardMode before its terrain worker finishes. Wait until
            // all conversions have completed before starting the next world on its own tick.
            if (cfg.SyncHardmode && !WorldGen.TransformingWorld)
            {
                hard |= policy.AllowConversion(index) && SurvivalPolicy.InferWall(cfg.RequireRpgAdmission, main.hardMode);
                if (cfg.RequireRpgAdmission && converting == server)
                {
                    if (main.hardMode)
                    {
                        season!.Complete(index);
                        TShockAPI.TShock.Log.Info($"[EdgeStitch] {server.Name} 原版困难转化完成。");
                    }
                    else TShockAPI.TShock.Log.Warning($"[EdgeStitch] {server.Name} 困难标记丢失，入口保持关闭。");
                    converting = null;
                }
                if (hard && policy.AllowConversion(index) && !main.hardMode && now >= nextConversion &&
                    (!cfg.RequireRpgAdmission || (!chain[1].Main.hardMode && starting == null && converting == null &&
                        season!.CanStart(index, main.hardMode))))
                {
                    if (cfg.RequireRpgAdmission)
                    {
                        season!.Begin(index);
                        startConsumed = false;
                        starting = server;
                    }
                    nextConversion = now + 5000;
                    convert = true;
                }
            }
        }
        bool changed = false;
        if (convert)
        {
            try
            {
                if (!server.Main.hardMode && !WorldGen.TransformingWorld)
                {
                    server.WorldGen.StartHardmode(false);
                    changed = server.Main.hardMode;
                    if (changed) TShockAPI.TShock.Log.Info($"[EdgeStitch] {server.Name} 已启动原版困难模式转化。");
                }
            }
            finally
            {
                if (cfg.RequireRpgAdmission) lock (gate)
                {
                    if (starting == server)
                    {
                        if (changed && startConsumed) converting = server;
                        else TShockAPI.TShock.Log.Warning($"[EdgeStitch] {server.Name} 转化未确认启动，已关闭该侧，需离线核对。");
                        starting = null;
                    }
                }
            }
        }
        if (snapshot != null && now - snapshot.Stamp <= 1500)
        {
            var m = server.Main;
            // Let native dawn/dusk execute once per world, so local events can start and end.
            if (cfg.SyncClock && ClockPolicy.ShouldCorrect(m.dayTime, m.time, snapshot.Day, snapshot.Time))
            {
                changed |= m.dayTime != snapshot.Day || m.moonPhase != snapshot.Moon || Math.Abs(m.time - snapshot.Time) > 90;
                m.dayTime = snapshot.Day;
                m.time = snapshot.Time;
                m.moonPhase = snapshot.Moon;
            }
            if (cfg.SyncWeather)
            {
                changed |= m.raining != snapshot.Raining || Math.Abs(m.maxRaining - snapshot.Rain) > 0.1f;
                m.raining = snapshot.Raining;
                m.rainTime = snapshot.RainTime;
                m.maxRaining = snapshot.Rain;
                m.windSpeedCurrent = snapshot.Wind;
                m.windSpeedTarget = snapshot.TargetWind;
                m.numClouds = snapshot.Clouds;
            }
        }
        if (cfg.SyncProgress) changed |= ApplyProgress(server, new SurvivalPolicy(cfg.Split).NativeProgress(cfg.Index(server.Name), shared & ~local));
        lock (gate)
        {
            bool periodic = snapshot != null && (cfg.SyncClock || cfg.SyncWeather)
                && (!lastReport.TryGetValue(server, out long last) || now - last >= 30000);
            if (!changed && !periodic) return;
            lastReport[server] = now;
        }
        if (server.ActivePlayerCount > 0) server.NetMessage.TrySendData(Terraria.ID.MessageID.WorldData);
    }

    // The same native flags feed LazyAPI, ProgressBag and /进度. No claim records,
    // NPCs, invasion counters, tower shields, or running event state are shared.
    private static ulong ReadProgress(ServerContext s)
    {
        var n = s.NPC;
        ulong result = 0;
        if (n.downedBoss1) result |= 1UL << 0;
        if (n.downedBoss2) result |= 1UL << 1;
        if (n.downedBoss3) result |= 1UL << 2;
        if (n.downedSlimeKing) result |= 1UL << 3;
        if (n.downedQueenBee) result |= 1UL << 4;
        if (n.downedDeerclops) result |= 1UL << 5;
        if (n.downedMechBoss1) result |= 1UL << 6;
        if (n.downedMechBoss2) result |= 1UL << 7;
        if (n.downedMechBoss3) result |= 1UL << 8;
        if (n.downedMechBossAny) result |= 1UL << 9;
        if (n.downedPlantBoss) result |= 1UL << 10;
        if (n.downedGolemBoss) result |= 1UL << 11;
        if (n.downedFishron) result |= 1UL << 12;
        if (n.downedEmpressOfLight) result |= 1UL << 13;
        if (n.downedQueenSlime) result |= 1UL << 14;
        if (n.downedAncientCultist) result |= 1UL << 15;
        if (n.downedMoonlord) result |= 1UL << 16;
        if (n.downedHalloweenKing) result |= 1UL << 17;
        if (n.downedHalloweenTree) result |= 1UL << 18;
        if (n.downedChristmasIceQueen) result |= 1UL << 19;
        if (n.downedChristmasSantank) result |= 1UL << 20;
        if (n.downedChristmasTree) result |= 1UL << 21;
        if (n.downedMartians) result |= 1UL << 22;
        if (n.downedGoblins) result |= 1UL << 23;
        if (n.downedPirates) result |= 1UL << 24;
        if (n.downedFrost) result |= 1UL << 25;
        if (n.downedClown) result |= 1UL << 26;
        if (n.downedTowerSolar) result |= 1UL << 27;
        if (n.downedTowerVortex) result |= 1UL << 28;
        if (n.downedTowerNebula) result |= 1UL << 29;
        if (n.downedTowerStardust) result |= 1UL << 30;
        if (s.DD2Event._downedDarkMageT1) result |= 1UL << 31;
        if (s.DD2Event._downedOgreT2) result |= 1UL << 32;
        if (s.DD2Event.DownedInvasionT3) result |= 1UL << 33;
        return result;
    }

    private static bool ApplyProgress(ServerContext s, ulong add)
    {
        var n = s.NPC;
        if (n.LunarApocalypseIsUp) add &= ~(15UL << 27);
        if (add == 0) return false;
        if ((add & (1UL << 0)) != 0) n.downedBoss1 = true;
        if ((add & (1UL << 1)) != 0) n.downedBoss2 = true;
        if ((add & (1UL << 2)) != 0) n.downedBoss3 = true;
        if ((add & (1UL << 3)) != 0) n.downedSlimeKing = true;
        if ((add & (1UL << 4)) != 0) n.downedQueenBee = true;
        if ((add & (1UL << 5)) != 0) n.downedDeerclops = true;
        if ((add & (1UL << 6)) != 0) n.downedMechBoss1 = true;
        if ((add & (1UL << 7)) != 0) n.downedMechBoss2 = true;
        if ((add & (1UL << 8)) != 0) n.downedMechBoss3 = true;
        if ((add & (1UL << 9)) != 0) n.downedMechBossAny = true;
        if ((add & (1UL << 10)) != 0) n.downedPlantBoss = true;
        if ((add & (1UL << 11)) != 0) n.downedGolemBoss = true;
        if ((add & (1UL << 12)) != 0) n.downedFishron = true;
        if ((add & (1UL << 13)) != 0) n.downedEmpressOfLight = true;
        if ((add & (1UL << 14)) != 0) n.downedQueenSlime = true;
        if ((add & (1UL << 15)) != 0) n.downedAncientCultist = true;
        if ((add & (1UL << 16)) != 0) n.downedMoonlord = true;
        if ((add & (1UL << 17)) != 0) n.downedHalloweenKing = true;
        if ((add & (1UL << 18)) != 0) n.downedHalloweenTree = true;
        if ((add & (1UL << 19)) != 0) n.downedChristmasIceQueen = true;
        if ((add & (1UL << 20)) != 0) n.downedChristmasSantank = true;
        if ((add & (1UL << 21)) != 0) n.downedChristmasTree = true;
        if ((add & (1UL << 22)) != 0) n.downedMartians = true;
        if ((add & (1UL << 23)) != 0) n.downedGoblins = true;
        if ((add & (1UL << 24)) != 0) n.downedPirates = true;
        if ((add & (1UL << 25)) != 0) n.downedFrost = true;
        if ((add & (1UL << 26)) != 0) n.downedClown = true;
        if ((add & (1UL << 27)) != 0) n.downedTowerSolar = true;
        if ((add & (1UL << 28)) != 0) n.downedTowerVortex = true;
        if ((add & (1UL << 29)) != 0) n.downedTowerNebula = true;
        if ((add & (1UL << 30)) != 0) n.downedTowerStardust = true;
        if ((add & (1UL << 31)) != 0) s.DD2Event._downedDarkMageT1 = true;
        if ((add & (1UL << 32)) != 0) s.DD2Event._downedOgreT2 = true;
        if ((add & (1UL << 33)) != 0) s.DD2Event.DownedInvasionT3 = true;
        return true;
    }
}
