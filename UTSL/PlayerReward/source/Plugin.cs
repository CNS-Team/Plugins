using Pigeon.Rewards;
using Terraria;
using Terraria.ID;
using TShockAPI;
using UnifierTSL;
using UnifierTSL.Plugins;

namespace PlayerReward;

[PluginMetadata("PlayerReward","2.0.5","LaoSparrow / Pigeon-X","生存与苍穹赞助礼包")]
public sealed class PlayerRewardPlugin : RewardPlugin, IHotReloadPlugin
{
    private RewardCatalog catalog=null!;
    private SponsorStore store=null!;
    private readonly object gate=new();

    protected override string ConfigPath => Path.Combine(TShock.SavePath,"PlayerReward.json");
    protected override void ValidateExisting() => Load(create: false);

    private void Load(bool create)
    {
        var cfg=TShock.Config.GlobalSettings;
        if(!string.Equals(cfg.StorageType,"sqlite",StringComparison.OrdinalIgnoreCase)
            || !string.IsNullOrWhiteSpace(cfg.SqliteConnectionString))
            throw new InvalidOperationException("请核对 TShock SQLite 存储路径。未启用赞助领取。");
        catalog=RewardCatalog.Load(ConfigPath);
        if(catalog.SponsorPacks.Select(p=>SponsorStore.ClaimKey(p.Name)).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=catalog.SponsorPacks.Count)
            throw new InvalidDataException("同一赞助礼包重复配置，请核对新旧包名。");
        if(catalog.PlayerPacks.Count!=0 || catalog.SponsorPacks.Count==0 ||
            catalog.SponsorPacks.Any(p=>p.Commands.Count!=0 || p.Items.Count is 0 or >50 ||
                p.Items.Any(i=>i.Id>=ItemID.Count || i.Prefix!=0) ||
                p.Groups.Any(g=>g is not ("会员" or "流银" or "流金" or "流星" or "流尊"))))
            throw new InvalidDataException("仅支持五档赞助物品包，禁止普通礼包、前缀和附加命令。");
        store=new SponsorStore(Path.GetFullPath(Path.Combine(TShock.SavePath,cfg.SqliteDBPath)),create);
    }

    public override void Initialize()
    {
        Load(create: !IsHandoff);
        Publish(new Command(Sponsor,"sr","赞助礼包") { AllowServer=false,HelpText="/赞助礼包 查看资格，领取 [编号] 或补领" });
        UnifierApi.Logger.Info($"[PlayerReward] 已启用 {catalog.SponsorPacks.Count} 个赞助包，仅注册 /sr、/赞助礼包。");
    }

    private static bool Current(TSPlayer p) =>
        p.RealPlayer && p.Active && p.IsLoggedIn && p.FinishedHandshake && p.Account!=null &&
        p.Account.Name==p.Name && !string.IsNullOrWhiteSpace(p.Name) &&
        p.Index>=0 && p.Index<TShock.Players.Length && ReferenceEquals(TShock.Players[p.Index],p);

    private void Sponsor(CommandArgs args)
    {
        using var request = BeginRequest();
        if(request==null || args.Player is not {} player)return;
        if(!Current(player) || player.GetCurrentServer() is not {} world)
        { player.SendErrorMessage("请先登录当前角色。");return; }
        if(!world.Dispatcher.CheckAccess())
        {
            var visit = new WorldVisit(player);
            world.Dispatcher.Post(()=>{ if(visit.Current)Sponsor(args); });
            return;
        }
        if(!Monitor.TryEnter(gate)){player.SendInfoMessage("礼包正在处理，请稍后再试。");return;}
        try
        {
            var input=args.Parameters;
            string verb=input.Count==0?"list":input[0].ToLowerInvariant();
            verb=verb switch {"列表"=>"list","领取"=>"get","补领"=>"pending",_=>verb};
            if(verb is not ("list" or "get" or "pending") || input.Count>(verb=="get"?2:1))
            {player.SendInfoMessage("/赞助礼包 列表、领取 [编号]、补领");return;}
            int mask=SponsorGroups.Read(player);
            var reward=player.GetData<Func<int,bool,bool,(int,int)[],(int Credit,int Pending,int Goal,string Unit,bool Items)>>("Pigeon.Rpg.Sponsor.v1");
            var coins=player.GetData<Func<int,bool,bool,int>>("Pigeon.Revive.Sponsor.v1");
            if(mask is <0 or >31 || reward==null || coins==null)
            {player.SendInfoMessage("赞助资格或服务器角色尚在同步，请稍后重试。");return;}
            bool pending=verb=="pending";
            if(pending)
            {
                for(int i=0;i<=(world.Main.hardMode?1:0);i++)
                {
                    var result=reward(0,i!=0,true,[]);
                    player.SendInfoMessage($"{(i==0?"普通":"困难")} 本次 +{result.Credit}{result.Unit}，待领 {result.Pending}{result.Unit}。");
                }
            }
            var assigned=SponsorGroups.FromMask(mask);
            var packs=RewardCatalog.Filter(catalog.SponsorPacks,assigned,world.Main.hardMode,catalog.Config.HardModeReplacesNormal);
            if(packs.Count==0)
            {player.SendInfoMessage("当前没有可用赞助礼包。历史余量用 /赞助礼包 补领，进度包用 /礼包 list。");return;}
            var account=player.Account!.Name;
            var claimed=store.Read(account);
            if(pending)
            {
                int added=0;
                foreach(var entry in packs)
                    if(claimed.Contains(entry.Name))
                        added+=coins(SponsorGroups.Tier(entry.Groups,assigned),entry.IsHardMode,true);
                if(added>0)player.SendSuccessMessage($"共享复活币 +{added} 枚。");
                return;
            }
            int chosen=-1;
            if(input.Count==2)
            {
                if(!int.TryParse(input[1],out int id)||id<1||id>packs.Count)
                {player.SendErrorMessage("编号无效，请用 /赞助礼包 查看。");return;}
                chosen=id-1;
            }
            if(verb=="list" || chosen<0)
            {
                var lines=new List<string>();
                int extra=-1;
                for(int i=0;i<packs.Count;i++)
                {
                    var current=packs[i];
                    int level=SponsorGroups.Tier(current.Groups,assigned);
                    var preview=reward(level,current.IsHardMode,false,[]);
                    bool prior=claimed.Contains(current.Name);
                    if(!prior && chosen<0)chosen=i;
                    int available=coins(level,current.IsHardMode,false);
                    if((preview.Pending>0 || available>0) && extra<0)extra=i;
                    lines.Add($"{i+1}. {current.Name} · {(prior?"物品已登记":"可领物品")} · 可补 {preview.Pending}{preview.Unit}"+(available>0?$" · 共享复活币 +{available}":""));
                }
                if(verb=="list")
                {player.SendInfoMessage("赞助礼包 · /赞助礼包 领取 编号\n"+string.Join("\n",lines));return;}
                if(chosen<0)chosen=extra;
            }
            if(chosen<0){player.SendInfoMessage("各阶段奖励已领取。");return;}
            var pack=packs[chosen];
            bool had=claimed.Contains(pack.Name);
            int tier=SponsorGroups.Tier(pack.Groups,assigned);
            if(!had)
            {
                if(player.TPlayer.inventory.Take(50).Count(item=>item.type==0)<pack.Items.Count)
                {player.SendErrorMessage($"请先在主背包留出 {pack.Items.Count} 个空位。");return;}
                foreach(var spec in pack.Items)
                    if(!world.ContentSamples.ItemsByType.TryGetValue(spec.Id,out var item) || item.maxStack<spec.Stack)
                    {player.SendErrorMessage("礼包物品配置无效，未登记。");return;}
            }
            if(!Current(player) || player.GetCurrentServer()!=world || player.Account.Name!=account ||
                mask!=SponsorGroups.Read(player) || tier==0 || !world.IsRunning)return;
            var grant=reward(tier,pack.IsHardMode,true,had?[]:pack.Items.Select(i=>(i.Id,i.Stack)).ToArray());
            // The authoritative grant and delivery queue are already committed. This mirrors legacy names for rollback.
            if(!had)store.TryClaim(account,pack.Name);
            int bonus=coins(tier,pack.IsHardMode,true);
            string content=grant.Items?"物品分批存入背包":"物品已登记";
            string credit=grant.Credit>0?$" · +{grant.Credit}{grant.Unit}":"";
            string remaining=grant.Pending>0?$" · 暂存 {grant.Pending}{grant.Unit}，腾出额度后 /赞助礼包 补领":"";
            player.SendSuccessMessage($"【{pack.Name}】{content}{credit}{remaining}"+(bonus>0?$" · 共享复活币 +{bonus}":""));
        }
        catch(Exception ex)
        {
            UnifierApi.Logger.Warning($"[PlayerReward] 赞助回执未完成，{ex.GetType().Name}");
            if(Current(player)) player.SendErrorMessage("请确认服务器角色存活且可保存，稍后查询或重试。已登记部分不会重复发放。");
        }
        finally{Monitor.Exit(gate);}
    }
}
