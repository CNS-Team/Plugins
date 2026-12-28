using System.Text.Json;
using System.Collections.Concurrent;
using Terraria;
using TShockAPI;
using UnifiedServerProcess;
using Microsoft.Xna.Framework;
using Hooks = On.Terraria.NPCSystemContext;

namespace FixTools;

// 城市和生存进程各自独立。三张生存地图使用同一份起算时间，重启不重新计时。
internal sealed class SurvivalPlan
{
    internal static string PathName => Path.Combine(TShock.SavePath, "流光系统", "ProgressControl.json");
    private sealed record Plan(bool 是否自动控制NPC进度, DateTimeOffset 开服日期, Dictionary<string, double> Boss封禁时长距开服日期);
    private static readonly Dictionary<string, int[]> Types = new()
    {
        ["史莱姆王"] = [50], ["克苏鲁之眼"] = [4], ["世界吞噬者"] = [13,14,15],
        ["克苏鲁之脑"] = [266,267], ["蜂后"] = [222], ["巨鹿"] = [668],
        ["骷髅王"] = [35,36], ["血肉墙"] = [113,114,115,116], ["史莱姆皇后"] = [657],
        ["双子魔眼"] = [125,126], ["毁灭者"] = [134,135,136], ["机械骷髅王"] = [127,128,129,130,131],
        ["猪龙鱼公爵"] = [370], ["世纪之花"] = [262,263,264], ["光之女皇"] = [636],
        ["石巨人"] = [245,246,247,248,249], ["拜月教教徒"] = [439],
        ["四柱"] = [493,507,422,517], ["月亮领主"] = [396,397,398,400,401]
    };
    private readonly Dictionary<int,(string Name, DateTimeOffset At)> locks = new();
    private readonly ConcurrentDictionary<(RootContext,string),long> notices = LazyAPI.MaintenanceHooks.PlanNotices;
    internal string Snapshot { get; }
    internal SurvivalPlan()
    {
        var plan = JsonSerializer.Deserialize<Plan>(File.ReadAllText(PathName)) ?? throw new InvalidDataException("计划书为空");
        var hours = plan.Boss封禁时长距开服日期;
        if (!plan.是否自动控制NPC进度 || plan.开服日期 == default || hours == null || hours.Count != Types.Count)
            throw new InvalidDataException("计划书未启用或节点不完整");
        foreach (var (name, ids) in Types)
        {
            if (!hours.TryGetValue(name, out var h) || !double.IsFinite(h) || h < 0 || h > 9999)
                throw new InvalidDataException($"计划书缺少有效时间 {name}");
            foreach (var id in ids) locks.Add(id, (name, plan.开服日期.AddHours(h)));
        }
        Snapshot = JsonSerializer.Serialize(plan);
    }

    internal void Show(CommandArgs args)
    {
        var now = DateTimeOffset.UtcNow;
        var nodes = locks.Values.Distinct().OrderBy(p => p.At).ToList();
        var pending = nodes.Where(p => p.At > now).ToList();
        args.ExecutorActor.SendInfoMessage($"生存计划书 · 已解锁 {nodes.Count - pending.Count}/{nodes.Count}");
        foreach (var group in pending.GroupBy(p => p.At))
            args.ExecutorActor.SendInfoMessage($"{group.Key:MM-dd HH:mm:ss}  {string.Join("、", group.Select(p => p.Name))}");
    }

    internal bool Locked(int type, DateTimeOffset now) => locks.TryGetValue(type, out var item) && now < item.At;
    private static bool Pillar(int id) => id is 493 or 507 or 422 or 517;
    private bool Block(RootContext root, int type, bool strike = false)
    {
        if ((!strike && Pillar(type)) || !Locked(type, DateTimeOffset.UtcNow)) return false;
        var item = locks[type];
        var key = (root, item.Name);
        long tick = Environment.TickCount64;
        if (notices.TryGetValue(key, out var last) && tick - last < 30000) return true;
        notices[key] = tick;
        foreach (var p in TShock.Players)
            if (p is { Active: true, RealPlayer: true } && p.GetCurrentServer() == root)
                p.SendInfoMessage($"{item.Name} 将于 {item.At:MM-dd HH:mm:ss} 解锁。输入 /进度锁 查看计划书。");
        return true;
    }

    // 四柱属于持续事件，保留生成，在锁定期阻止伤害，避免解锁后事件无法继续。
    internal int Strike(On.Terraria.NPC.orig_StrikeNPC orig, NPC npc, RootContext root, int damage, float knock,
        int dir, bool crit, bool noEffect, int context, Entity source) =>
        Block(root, npc.type, true) ? 0 : orig(npc, root, damage, knock, dir, crit, noEffect, context, source);
    internal int NewNpc(Hooks.orig_NewNPC orig, NPCSystemContext self, Terraria.DataStructures.IEntitySource source,
        int x, int y, int type, int start, float a, float b, float c, float d, int target) =>
        Block(self.root, type) ? Main.maxNPCs : orig(self, source, x, y, type, start, a, b, c, d, target);
    internal void SpawnPlayer(Hooks.orig_SpawnOnPlayer orig, NPCSystemContext self, int player, int type, float a, float b, float c, float d)
    { if (!Block(self.root, type)) orig(self, player, type, a, b, c, d); }
    internal void Boss(Hooks.orig_SpawnBoss orig, NPCSystemContext self, int x, int y, int type, int target, float a, float b, float c, float d)
    { if (!Block(self.root, type)) orig(self, x, y, type, target, a, b, c, d); }
    internal void Wall(Hooks.orig_SpawnWOF orig, NPCSystemContext self, Vector2 position)
    { if (!Block(self.root, 113)) orig(self, position); }
    internal void Skeleton(Hooks.orig_SpawnSkeletron orig, NPCSystemContext self, int player, bool redHat)
    { if (!Block(self.root, 35)) orig(self, player, redHat); }
    internal bool Mech(Hooks.orig_SpawnMechQueen orig, NPCSystemContext self, int player) =>
        !Block(self.root, 127) && !Block(self.root, 125) && !Block(self.root, 134) && orig(self, player);
}
