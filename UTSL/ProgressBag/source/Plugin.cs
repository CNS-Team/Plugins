using Pigeon.Rewards;
using LazyAPI.ConfigFiles;
using Newtonsoft.Json;
using LazyAPI.Extensions;
using UnifierTSL;
using UnifierTSL.Plugins;
using TShockAPI;

namespace ProgressBag;

[PluginMetadata("ProgressBag", "1.0.1.12", "少司命", "进度礼包")]
public class Plugin : RewardPlugin, IHotReloadPlugin
{
    public override string Author => "少司命";

    public override string Description => GetString("进度礼包");

    public override string Name => System.Reflection.Assembly.GetExecutingAssembly().GetName().Name!;
    public override Version Version => new Version(1, 0, 1, 12);

    protected override string ConfigPath => Path.Combine(TShock.SavePath, $"ProgressBag.{Localizer.I18n.Culture.Name}.json");

    protected override void ValidateExisting()
    {
        var settings = new JsonSerializerSettings { ContractResolver = new CultureContractResolver(Localizer.I18n.Culture) };
        var data = JsonConvert.DeserializeObject<Config>(File.ReadAllText(ConfigPath), settings);
        if (data?.Bag == null || data.Bag.Any(x => x == null || x.Receive == null || x.Limit == null ||
            x.Group == null || x.Award == null || x.Command == null || string.IsNullOrWhiteSpace(x.Name)))
            throw new InvalidDataException("进度礼包配置不完整，已取消在线更新。");
    }

    public override void Initialize()
    {
        _disposed = false;
        Publish(new Command("bag.use", GiftBag, "礼包", "bag") { AllowServer = false });
        Publish(new Command("bag.use", args =>
        {
            if(args.Parameters.Count!=1) { args.Player?.SendInfoMessage("用法 /领取 新手礼包");return; }
            GiftBag(new CommandArgs(args.Message,args.Silent,args.Executor,["r",args.Parameters[0]]));
        }, "领取") { AllowServer=false, HelpText="/领取 新手礼包" });
    }

    private volatile bool _disposed;

    // The older host has no personal transfer mode. Bind once for both versions.
    private static readonly Func<TSPlayer, bool> Personal =
        typeof(TSPlayer).GetProperty("UsesPersonalCharacter")?.GetMethod?.CreateDelegate<Func<TSPlayer, bool>>()
        ?? (_ => false);

    private static bool BlockPersonalClaim(TSPlayer player, bool notify)
    {
        if (!Personal(player)) return false;
        if (notify) player.SendErrorMessage("单人角色可查看礼包，请切回服务器角色后领取。");
        return true;
    }

    protected override void Dispose(bool disposing) => _disposed = true;

    // Compatibility for direct callers. An asynchronous command chain is accepted, never waited on.
    public bool ReceiveBag(TSPlayer player, Bag bag, bool msg = true)
    {
        if (_disposed || player.GetCurrentServer() is not { } world ||
            (world.IsRunning && !world.Dispatcher.CheckAccess())) return false;
        var account = player.Account;
        bool Current() => !_disposed && ReferenceEquals(TShock.Players[player.Index], player)
            && ReferenceEquals(player.GetCurrentServer(), world) && ReferenceEquals(player.Account, account);
        return Current() && ExecCommand.Accept(ReceiveBagAsync(player, bag, Current, msg));
    }

    private async ValueTask<bool> ReceiveBagAsync(TSPlayer Player, Bag bag, Func<bool> current, bool msg = true)
    {
        using var request = BeginRequest();
        if (request == null) return false;
        if (!Player.RealPlayer || !Player.Active || Player.GetCurrentServer() is not { } world) return false;
        if (BlockPersonalClaim(Player, msg)) return false;
        var shared = AppDomain.CurrentDomain.GetData("Pigeon.EdgeStitch.BagProgress.v1") as Func<int, string, bool?>;
        if ((shared != null && shared(Player.Index, "") != true) || !Player.ProgressComplete(bag.Limit, shared))
        {
            if (msg)
            {
                Player.SendErrorMessage(GetString("当前进度无法领取该礼包!"));
            }

            return false;
        }
        if (bag.Group.Count > 0 && !bag.Group.Contains(Player.Group.Name))
        {
            if (msg)
            {
                Player.SendErrorMessage(GetString("你当前所在的组无法领取该礼包!"));
            }

            return false;
        }
        if (Config.TryClaim(bag, Player.Name))
        {
            foreach (var award in bag.Award)
            {
                Player.GiveItem(award.netID, award.stack, award.prefix);
            }
            bool complete = true;
            bool celebrate = bag.Name == "新手礼包";
            foreach (var cmd in bag.Command)
            {
                if (!ExecCommand.TrySilent(cmd, out var text)) { complete = false; continue; }
                if (text.AsSpan(1).Equals("firework {0}", StringComparison.OrdinalIgnoreCase))
                {
                    celebrate = true;
                    continue;
                }
                complete &= await Player.DispatchSilentAsync(text, current);
                await world.Dispatcher.SwitchAsync();
                if (!current()) return false;
            }
            if (!complete)
            {
                Player.SendErrorMessage("礼包已记录，部分命令执行失败，请联系管理员核对。");
                return false;
            }
            if(celebrate && current())Player.GetData<Action<int>>("Pigeon.Celebrate.v1")?.Invoke(1);
            UnifierApi.Logger.Info(GetString($"[进度礼包]: {Player.Name} 领取了 {bag.Name}"));
            if (msg)
            {
                Player.SendSuccessMessage(GetString("领取成功 [{0}] 礼包"), bag.Name);
            }

            return true;
        }
        else
        {
            if (msg)
            {
                Player.SendErrorMessage(GetString("[{0}] 礼包已经领取过了，不能重复领取"), bag.Name);
            }

            return false;
        }
    }

    private void GiftBag(CommandArgs args)
    {
        using var request = BeginRequest();
        if (request == null) return;
        var player = args.Player;
        if (player == null || player.GetCurrentServer() is not { } world) return;
        var account = player.Account;
        bool Current() => !_disposed && ReferenceEquals(TShock.Players[player.Index], player) &&
            ReferenceEquals(player.Account, account) && player.ConnectionAlive && player.IsLoggedIn &&
            ReferenceEquals(player.GetCurrentServer(), world);
        async ValueTask Claim(IEnumerable<Bag> bags, bool single)
        {
            using var batch = BeginRequest();
            if (batch == null) return;
            try
            {
                await world.Dispatcher.SwitchAsync();
                if (!Current() || BlockPersonalClaim(player, true)) return;
                int received = 0;
                foreach (var bag in bags)
                {
                    if (!Current()) return;
                    bool ok = await ReceiveBagAsync(player, bag, Current, single);
                    await world.Dispatcher.SwitchAsync();
                    if (!Current()) return;
                    if (ok) received++;
                }
                if (!single) player.SendSuccessMessage(received > 0
                    ? GetString($"成功领取{received}个进度礼包!") : GetString("没有进度礼包可以领取!"));
            }
            catch (Exception error)
            {
                UnifierApi.Logger.Error("[ProgressBag] 礼包执行中断，已记录的领取不会自动重发：" + error.Message);
            }
        }
        void ShowBag(List<string> line)
        {
            if (!PaginationTools.TryParsePageNumber(args.Parameters, 1, player, out var pageNumber))
            {
                return;
            }

            PaginationTools.SendPage(
                    player,
                    pageNumber,
                    line,
                    new PaginationTools.Settings
                    {
                        MaxLinesPerPage = 6,
                        HeaderFormat = GetString("礼包列表 ({0}/{1})："),
                        FooterFormat = GetString("输入 {0}礼包 list {{0}} 查看更多").SFormat(Commands.Specifier)
                    }
                );
        }
        if (args.Parameters.Count > 0 && args.Parameters[0].ToLower() == "help")
        {
            player.SendInfoMessage(GetString("/bag list"));
            player.SendInfoMessage(GetString("/bag rall"));
            player.SendInfoMessage(GetString("/bag r <礼包名称>"));

            player.SendInfoMessage(GetString("/bag reset"));
        }
        else if (args.Parameters.Count >= 1 && args.Parameters[0] == "list")
        {
            var lines = Config.Instance.Bag.Select(b => b.Receive.Contains(player.Name) ?
                GetString("[{0}] => {1}", b.Name, GetString("已领取").Color(TShockAPI.Utils.GreenHighlight)) :
                GetString("[{0}] => {1}", b.Name, GetString("未领取").Color(TShockAPI.Utils.BoldHighlight))
            ).ToList();
            ShowBag(lines);
        }
        else if (args.Parameters.Count == 1 && args.Parameters[0] == "reset")
        {
            if (!player.HasPermission("bag.admin"))
            {
                player.SendErrorMessage(GetString("没有足够权限执行此命令"));
                return;
            }
            Config.Instance.Reset();
            player.SendSuccessMessage(GetString("礼包领取重置成功!"));
        }
        else if (args.Parameters.Count == 1 && args.Parameters[0] == "rall")
        {
            _ = Claim(Config.Instance.Bag.ToArray(), false);
        }
        else if (args.Parameters.Count == 2 && args.Parameters[0] == "r")
        {
            foreach (var bag in Config.Instance.Bag)
            {
                if (bag.Name == args.Parameters[1])
                {
                    _ = Claim(new[] { bag }, true);
                    return;
                }
            }
            player.SendErrorMessage(GetString("没有此礼包"));
        }
        else
        {
            player.SendInfoMessage(GetString("输入/bag help"));
        }

    }
}
