using System.Collections.Concurrent;
using System.Collections.Immutable;
using EdgeStitch;
using Microsoft.Xna.Framework;
using TShockAPI;
using TShockAPI.Hooks;
using UnifierTSL;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;
using UnifierTSL.Plugins;
using UnifierTSL.Servers;

namespace HouseRegion;

[PluginMetadata("HouseRegion", "1.0.2", "Pigeon-X", "生存三图圈地保护、成员与跨图回家")]
public sealed partial class HousePlugin : LazyAPI.RegionDispatch, LazyAPI.IRegionHandlers, IHotReloadPlugin
{
    private Book book => SharedBook ?? throw new InvalidOperationException("房屋记录未加载");
    private int queued;
    private bool running => Slot.IsCurrent(this);
    private readonly ConcurrentDictionary<int, Selection> selections = new();
    private sealed record Selection(TSPlayer Actor, int Account, Guid World, int Next = 0,
        Point? First = null, Point? Second = null, bool Inspect = false);
    public override int InitializationOrder => TShock.Order + 3;
    protected override LazyAPI.IRegionHandlers CreateHandlers() => this;
    // EdgeTransferManager resolves pending landings for up to eight seconds.
    private long lastTravel = -9000;
    protected override bool CanRetire() => Volatile.Read(ref queued) == 0 && selections.IsEmpty &&
        Environment.TickCount64 - Interlocked.Read(ref lastTravel) > 8000;
    void LazyAPI.IRegionHandlers.Changed(ref ReadonlyNoCancelEventArgs<PostServerTransferEvent> e) => selections.TryRemove(e.Content.Who, out _);
    void LazyAPI.IRegionHandlers.Left(ref ReadonlyNoCancelEventArgs<LeaveEvent> e) => selections.TryRemove(e.Content.Who, out _);
    private static Guid Id(ServerContext world) => world.Main.ActiveWorldFileData.UniqueId;
    private static bool Admin(TSPlayer actor) => actor.HasPermission("house.admin");
    private static bool Ready(TSPlayer actor, ServerContext world) =>
        actor.Active && actor.IsLoggedIn && actor.Account?.ID > 0 && !actor.TPlayer.dead &&
        TShock.Players[actor.Index] == actor && actor.GetCurrentServer() == world && WorldTravel.Mainland(world);

    void LazyAPI.IRegionHandlers.Handle(CommandArgs args)
    {
        var player = args.Player;
        if (!running || player == null || !player.RealPlayer) return;
        var world = player.GetCurrentServer();
        if (world == null) return;
        var parameters = args.Parameters.ToArray();
        void Execute()
        {
            if (!running || TShock.Players[player.Index] != player || player.GetCurrentServer() != world) return;
            if (!Ready(player, world)) { player.SendInfoMessage("请登录后在生存西、中、东图使用房屋指令。"); return; }
            try { Run(player, world, parameters); }
            catch (Exception ex)
            {
                TShock.Log.Error("[HouseRegion] 指令失败：" + ex);
                player.SendErrorMessage("房屋操作未完成，请稍后重试。");
            }
        }
        if (world.Dispatcher.CheckAccess()) Execute();
        else
        {
            Interlocked.Increment(ref queued);
            try { world.Dispatcher.Post(() => { try { Execute(); } finally { Interlocked.Decrement(ref queued); } }); }
            catch { Interlocked.Decrement(ref queued); throw; }
        }
    }

    private void Run(TSPlayer player, ServerContext world, string[] args)
    {
        int account = player.Account.ID;
        string sub = args.ElementAtOrDefault(0)?.ToLowerInvariant() ?? "help";
        string name = args.ElementAtOrDefault(1) ?? "";
        Guid id = Id(world);
        void Say(string text) => player.SendInfoMessage(text);
        if (!selections.TryGetValue(player.Index, out var sel) || sel.Actor != player || sel.World != id || sel.Account != account)
            sel = new(player, account, id);
        if (sub == "clear" || (sub == "c" && name == "clear"))
        {
            selections.TryRemove(player.Index, out _);
            Say("选点已清除。");
            return;
        }
        if (sub == "name" || (sub == "c" && name is "1" or "2"))
        {
            selections[player.Index] = sub == "name" ? sel with { Inspect = true, Next = 0 }
                : sel with { Inspect = false, Next = name == "1" ? 1 : 2 };
            Say(sub == "name" ? "敲击图块查看房屋。" : $"请敲击第 {name} 个角。切图会清除选点。");
            return;
        }
        if (sub is "help" or "?" or "帮助")
        {
            Say("房屋 · 三图共 3 处，宽高各 10～120 格\n/h c 1 和 /h c 2 分别敲击对角，再 /h add 屋名\n/h list [页码]  /h tp [屋名]（省略屋名回自家，多处列出选择）  /h info [屋名]  /h name\n/h 传送点 [屋名]  /h 传送 屋名 0或1\n/h adduser 或 deluser 玩家 [屋名]\n/h addowner 或 delowner 玩家 [屋名]\n/h redefine 屋名  /h delete 屋名  /h clear");
            return;
        }
        if (sub is "list" or "列表")
        {
            var rows = book.All.Where(h => h.Allows(account) || h.PublicTravel || Admin(player))
                .OrderByDescending(h => h.Owner == account).ThenBy(h => h.Name).ToArray();
            int pages = Math.Max(1, (rows.Length + 6) / 7);
            int page = int.TryParse(name, out int n) ? Math.Clamp(n, 1, pages) : 1;
            Say($"房屋 {page}/{pages} · 自建 {rows.Count(h => h.Owner == account)}/3\n" +
                (rows.Length == 0 ? "暂无房屋。输入 /h help 查看圈地步骤。" :
                string.Join("\n", rows.Skip((page - 1) * 7).Take(7).Select(h => $"{h.Name} · {h.Map} · {(h.Owner == account ? "房主" : h.Manages(account) ? "共有" : h.Allows(account) ? "成员" : "公开")}"))));
            return;
        }
        if (sub is "c" or "add" or "redefine")
        {
            if (sel.First is not Point a || sel.Second is not Point b)
            { Say("请先在当前地图使用 /h c 1 和 /h c 2 敲击两个对角。"); return; }
            var area = Plot.From(a.X, a.Y, b.X, b.Y);
            if (!area.Valid) { Say($"当前 {area.Width}×{area.Height} 格，宽高各需 10～120 格。"); return; }
            if (Reserved(world, area)) { Say("请选择出生点、接缝和已有保护区以外的位置。"); return; }
            if (sub == "redefine")
            {
                var prev = book.Find(name);
                if (prev == null || prev.World != id || prev.Owner != account) { Say("只可重划本人在当前图的房屋。"); return; }
                if (!book.Replace(prev, prev with { Area = area, X = null, Y = null }))
                { Say("区域重叠或成员信息有变，请重试。"); return; }
            }
            else if (book.Add(new(name, id, world.Name, area, account)) is string error) { Say(error); return; }
            selections.TryRemove(player.Index, out _);
            Say($"已保护 {world.Name} · {name}，{area.Width}×{area.Height} 格。屋内可用 /h 传送点 设置落点。");
            return;
        }
        bool role = sub is "adduser" or "deluser" or "addowner" or "delowner";
        string lookup = role ? args.ElementAtOrDefault(2) ?? "" : name;
        bool legacy = args.Length == 3 && name == "传送";
        if (legacy) { lookup = args[0]; sub = "传送"; }
        House? house;
        if (sub == "tp" && lookup.Length == 0)
        {
            house = HomeChoice.Resolve(book.All, account, out var message);
            if (house == null) { Say(message); return; }
        }
        else house = lookup == "" ? book.At(id, player.TileX, player.TileY) : book.Find(lookup);
        if (house == null) { Say("找不到房屋。使用 /h list 查看，/h help 查看用法。"); return; }
        bool owner = house.Owner == account || Admin(player);
        bool manager = owner || house.Manages(account);
        void Update(House? next, string success) =>
            Say(book.Replace(house, next) ? success : "房屋已变更，请重新查看后操作。");
        if (role)
        {
            bool share = sub.EndsWith("owner", StringComparison.Ordinal);
            if (!manager || (share && !owner)) { Say("只有房主可管理共有者，房主与共有者可管理成员。"); return; }
            var user = TShock.UserAccounts.GetUserAccountByName(name);
            if (user == null || user.ID <= 0 || !string.Equals(user.Name, name, StringComparison.OrdinalIgnoreCase))
            { Say("找不到该生存角色，请核对完整角色名。"); return; }
            int uid = user.ID;
            if (uid == house.Owner || (!share && house.Manages(uid))) { Say("不能通过此操作改动房主或共有者。"); return; }
            int[] before = share ? house.Managers : house.Users;
            bool add = sub.StartsWith("add", StringComparison.Ordinal);
            if (before.Contains(uid) == add) { Say(add ? "该角色已经在名单中。" : "该角色不在名单中。"); return; }
            int[] after = add ? [.. before, uid] : before.Where(x => x != uid).ToArray();
            Update(share ? house with { Managers = after, Users = house.Users.Where(x => x != uid).ToArray() }
                : house with { Users = after }, $"{house.Name} 已{(add ? "添加" : "移除")}{(share ? "共有者" : "成员")} {user.Name}。");
            return;
        }
        switch (sub)
        {
            case "info": case "settings": case "set":
                static string Names(int[] ids) => ids.Length == 0 ? "暂无" : string.Join("、", ids.Select(i => TShock.UserAccounts.GetUserAccountByID(i)?.Name ?? "已注销"));
                Say($"{house.Map} · {house.Name} · {house.Area.Width}×{house.Area.Height} 格\n房主 {Names([house.Owner])} · 公开传送 {(house.PublicTravel ? "开" : "关")}" +
                    (manager ? $"\n共有者 {Names(house.Managers)}\n成员 {Names(house.Users)}" : ""));
                return;
            case "delete":
                if (!owner || name.Length == 0) { Say("房主可使用 /h delete 屋名。"); return; }
                if (args.ElementAtOrDefault(2) != "确认") { Say($"取消保护请再次输入 /h delete {house.Name} 确认"); return; }
                Update(null, $"已取消 {house.Name} 的保护，建筑保留。");
                return;
            case "传送":
                if (!owner || args.ElementAtOrDefault(2) is not ("1" or "0")) { Say("房主可用 /h 传送 屋名 1 开放，0 关闭。"); return; }
                Update(house with { PublicTravel = args[2] == "1" }, args[2] == "1" ? "已开放传送，建筑权限不变。" : "已关闭公开传送。");
                return;
            case "传送点": case "settp":
                if (!manager || id != house.World || !Inside(house, player, player.TPlayer.position) ||
                    !WorldTravel.Safe(world, player.TPlayer, player.TPlayer.position))
                { Say("请由房主或共有者站在该房屋内的安全位置设置。"); return; }
                Update(house with { X = player.X, Y = player.Y }, "已记录房屋落点。");
                return;
            case "tp":
                if (!(house.Allows(account) || Admin(player) || house.PublicTravel)) { Say("该房屋未开放传送。"); return; }
                var target = UnifiedServerCoordinator.Servers.FirstOrDefault(w => w.IsRunning &&
                    WorldTravel.Mainland(w) && w.Name == house.Map && Id(w) == house.World);
                if (target == null || !WorldTravel.Go(player, target, (w, p) => Landing(w, p, house, account)))
                    Say("目标地图未就绪或正在切换，请稍后重试。");
                else Interlocked.Exchange(ref lastTravel, Environment.TickCount64);
                return;
            default: Say("输入 /h help 查看房屋指令。"); return;
        }
    }

    private static bool Inside(House house, TSPlayer p, Vector2 pos) =>
        house.Area.Contains((int)(pos.X / 16), (int)(pos.Y / 16)) &&
        house.Area.Contains((int)((pos.X + p.TPlayer.width - 0.01f) / 16), (int)((pos.Y + p.TPlayer.height - 0.01f) / 16));

    private Vector2? Landing(ServerContext world, TSPlayer player, House original, int account)
    {
        if (!running || player.Account.ID != account || !ReferenceEquals(book.Find(original.Name), original) ||
            Id(world) != original.World || !(original.Allows(account) || original.PublicTravel || Admin(player))) return null;
        var a = original.Area;
        var at = new Vector2(original.X ?? (a.Left + a.Right + 1) * 8 - player.TPlayer.width / 2,
            original.Y ?? (a.Top + a.Bottom + 1) * 8 - player.TPlayer.height);
        if (original.X != null && Inside(original, player, at) && WorldTravel.Safe(world, player.TPlayer, at)) return at;
        var near = WorldTravel.Nearby(world, player.TPlayer, at, 16, pos => Inside(original, player, pos));
        if (near != null) return near;
        // Tall open plots may have no floor near the centre. Search the entire bounded plot once.
        for (int y = a.Bottom; y >= a.Top + 3; y--)
        for (int x = a.Left + 1; x < a.Right; x++)
        {
            var candidate = new Vector2(x * 16 + 8 - player.TPlayer.width / 2, y * 16 - player.TPlayer.height);
            if (Inside(original, player, candidate) && world.WorldGen.SolidOrSlopedTile(x, y, true) &&
                WorldTravel.Safe(world, player.TPlayer, candidate)) return candidate;
        }
        return null;
    }

    private static bool Reserved(ServerContext world, Plot a)
    {
        var m = world.Main;
        if (a.Left < 45 || a.Right >= m.maxTilesX - 45 || a.Top < 10 || a.Bottom >= m.maxTilesY - 10) return true;
        var cfg = TShock.Config.GetServerSettings(world.Name);
        int r = cfg.SpawnProtectionRadius;
        if (cfg.SpawnProtection && a.Intersects(new(m.spawnTileX - r, m.spawnTileY - r, m.spawnTileX + r, m.spawnTileY + r))) return true;
        string key = m.worldID.ToString();
        return TShock.Regions.Regions.Any(reg => reg.WorldID == key &&
            a.Intersects(new(reg.Area.Left, reg.Area.Top, reg.Area.Right, reg.Area.Bottom)));
    }
}
