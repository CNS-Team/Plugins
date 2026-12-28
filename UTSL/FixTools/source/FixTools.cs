using DeathEvent;
using TShockAPI.Extension;
using TrProtocol.NetPackets;
using Hooks = On.Terraria.NPCSystemContext;
using Microsoft.Xna.Framework;
using UnifiedServerProcess;
using Terraria;
using Terraria.ID;
using Terraria.Net;
using TerrariaApi.Server;
using UnifierTSL;
using UnifierTSL.Servers;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;
using UnifierTSL.Plugins;
using TShockAPI;
using TShockAPI.DB;
using TShockAPI.Hooks;
using Terraria.GameContent.Creative;
using static FixTools.PlayerState;
using static FixTools.Utils;
using GetDataHandlers = global::FixTools.CompatGetDataHandlers;

[assembly: System.Reflection.AssemblyVersion("2026.12.23.0")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("FixTools.Tests")]

namespace FixTools;

[ApiVersion(2, 1)]
[PluginMetadata("FixTools", "2026.12.23", "羽学 / UnifierTSL port", "流光系统")]
public partial class FixTools : LazyAPI.MaintenanceHooks, IHotReloadPlugin
{
    #region 插件信息
    public override int InitializationOrder => 11;
    public string Name => PluginName;
    public string Author => "羽学";
    public Version Version => new(2026, 12, 23);
    public string Description => "本插件涵盖超级多功能,指令:/pt";
    #endregion

    #region 静态变量
    public static string PluginName => "流光系统"; // 插件名称
    public static string pt => "pout"; // 主指令名称
    public static string Prem => $"{pt}.use"; // 管理权限
    public static string bak => "bak"; // 投票指令名
    public static string TShockVS => "6.2.1"; // 适配版本号
    public static readonly string MainPath = Path.Combine(TShock.SavePath, PluginName); // 主文件夹路径
    public static readonly string ConfigPath = Path.Combine(MainPath, "配置文件.json"); // 配置文件路径
    private readonly Main _game;
    private bool maintenanceOnly, legacyStarted;
    private SurvivalPlan? survivalPlan;

    // Login and progression stay with the existing account and dimension services.
    protected override bool ManagedMode => maintenanceOnly;
    protected override string? Plan => survivalPlan?.Snapshot;
    protected override bool NoticeEnabled => Config.MotdEnabled;
    protected override bool CanRetire() => maintenanceOnly && AccountService.Ready;
    protected override string EffectiveSettings => Newtonsoft.Json.JsonConvert.SerializeObject(Config);
    protected override void LoadCandidate()
    {
        if (!AccountService.Required || !AccountService.Ready || !File.Exists(ConfigPath))
            throw new InvalidOperationException("账号服务或维护配置未就绪。");
        maintenanceOnly = true;
        ApplyMaintenance(Newtonsoft.Json.JsonConvert.DeserializeObject<Configuration>(File.ReadAllText(ConfigPath))
            ?? throw new InvalidDataException("维护配置为空，保留运行版。"));
        if (AccountService.Survival && File.Exists(SurvivalPlan.PathName))
            survivalPlan = new SurvivalPlan();
        if (Plan != ActivePlan || NoticeEnabled != NoticeRegistered)
            throw new InvalidOperationException("进度计划或公告开关发生变化，请先核对配置。");
    }

    protected override void Notice(CommandArgs args)
    {
        if (Config.MotdEnabled && args.Player is {Active:true, IsLoggedIn:true} p && p.GetCurrentServer() is { } world)
            Welcome(p, world);
    }
    protected override void JoinBackup(ref ReceivePacketEvent<SpawnPlayer> args)
        => PlayerBackupService.BackupOnJoinIfMissing(args.GetTSPlayer());
    protected override void Backup(CommandArgs args) => PlayerBackupService.HandleBackupCommand(args);
    protected override void Restore(CommandArgs args) => PlayerBackupService.HandleRestoreCommand(args);
    protected override void AutoSave(On.Terraria.MainSystemContext.orig_DoUpdate_AutoSave orig, Terraria.MainSystemContext self)
        => NativeAutoSave(orig, self);
    protected override bool Craft(On.Terraria.GameContent.CraftingRequestsSystemContext.orig_CanCraftFromChest orig,
        Terraria.GameContent.CraftingRequestsSystemContext self, Terraria.Chest chest, int whoAmI)
        => CanCraft.OnCanCraftFromChest(orig, self, chest, whoAmI);

    protected override int NewNpc(Hooks.orig_NewNPC orig, NPCSystemContext self, Terraria.DataStructures.IEntitySource source, int x, int y, int type, int start, float a, float b, float c, float d, int target)
        => survivalPlan!.NewNpc(orig, self, source, x, y, type, start, a, b, c, d, target);
    protected override void SpawnPlayer(Hooks.orig_SpawnOnPlayer orig, NPCSystemContext self, int player, int type, float a, float b, float c, float d)
        => survivalPlan!.SpawnPlayer(orig, self, player, type, a, b, c, d);
    protected override void Boss(Hooks.orig_SpawnBoss orig, NPCSystemContext self, int x, int y, int type, int target, float a, float b, float c, float d)
        => survivalPlan!.Boss(orig, self, x, y, type, target, a, b, c, d);
    protected override void Wall(Hooks.orig_SpawnWOF orig, NPCSystemContext self, Vector2 position)
        => survivalPlan!.Wall(orig, self, position);
    protected override void Skeleton(Hooks.orig_SpawnSkeletron orig, NPCSystemContext self, int player, bool redHat)
        => survivalPlan!.Skeleton(orig, self, player, redHat);
    protected override bool Mech(Hooks.orig_SpawnMechQueen orig, NPCSystemContext self, int player)
        => survivalPlan!.Mech(orig, self, player);
    protected override int Strike(On.Terraria.NPC.orig_StrikeNPC orig, NPC npc, RootContext root, int damage, float knock, int dir, bool crit, bool noEffect, int context, Entity source)
        => survivalPlan!.Strike(orig, npc, root, damage, knock, dir, crit, noEffect, context, source);
    protected override void Show(CommandArgs args)
        => survivalPlan!.Show(args);

    // LeaveEvent is conditional on IsActive. A proxy transfer can go straight to SocketResetEvent.
    protected override void BackupLeave(ref ReadonlyNoCancelEventArgs<LeaveEvent> args)
        => SaveDepartingPlayer(args.Content.Who, args.Content.Server);

    protected override void BackupReset(ref ReadonlyNoCancelEventArgs<SocketResetEvent> args)
        => SaveDepartingPlayer(args.Content.Who, args.Content.Server);

    private void SaveDepartingPlayer(int who, ServerContext server)
    {
        if ((uint)who >= (uint)TShock.Players.Length || server is null ||
            TShock.Players[who] is not { IsLoggedIn: true, Account.ID: > 0 } player ||
            !ReferenceEquals(player.GetCurrentServer(), server) ||
            !ReferenceEquals(server.Main.player[who], player.TPlayer) ||
            !saved.TryAdd(player, new object())) return;
        PlayerBackupService.BackupOnLeave(player);
    }

    private static void AddBackupCommands()
    {
        TShockAPI.Commands.ChatCommands.Add(new Command(Prem, PlayerBackupService.HandleBackupCommand, "pbackup", "备份查询") { AllowServer = true, HelpText = "查询玩家退出备份" });
        TShockAPI.Commands.ChatCommands.Add(new Command(Prem, PlayerBackupService.HandleRestoreCommand, "prestore", "备份恢复") { AllowServer = true, HelpText = "恢复玩家 SSC" });
    }
    #endregion

    #region 注册与释放
    public FixTools() { }
    public FixTools(Main game) { _game = game; }
    protected override void InitializeStorage()
    {
        maintenanceOnly = AccountService.Required;
        if (maintenanceOnly)
        {
            if (!AccountService.Ready) throw new InvalidOperationException("账号服务尚未就绪，拒绝切换到旧版全功能模式");
            LoadMaintenanceSettings();
            if (AccountService.Survival && File.Exists(SurvivalPlan.PathName))
                survivalPlan = new SurvivalPlan();
            TShock.Log.ConsoleInfo("[FixTools] 已启用玩家备份、恢复和区域箱子合成保护");
            return;
        }
        legacyStarted = true;
        LoadConfig(); // 加载配置文件
        ProgressControl.PControl.Enable(_game);
        GeneralHooks.ReloadEvent += ReloadConfig;
        ServerApi.Hooks.GamePostInitialize.Register(this, this.GamePost);
        ServerApi.Hooks.ServerJoin.Register(this, OnServerJoin);
        GetDataHandlers.PlayerSpawn.Register(this.OnPlayerSpawn);
        GetDataHandlers.PlayerUpdate.Register(this.OnPlayerUpdate);
        GetDataHandlers.KillMe.Register(OnKillMe);
        GetDataHandlers.PlayerTeam.Register(TeamData.OnPlayerTeam);
        ServerApi.Hooks.ServerLeave.Register(this, this.OnServerLeave);
        GetDataHandlers.PlaceObject.Register(this.OnPlaceObject);
        GetDataHandlers.MassWireOperation.Register(this.OnWire);
        ServerApi.Hooks.NetGetData.Register(this, OnNetGetData);
        ServerApi.Hooks.GameUpdate.Register(this, OnGameUpdate);
        ServerApi.Hooks.NpcAIUpdate.Register(this, ProgressLock.OnNpcAIUpdate);
        ServerApi.Hooks.NpcStrike.Register(this, ProgressLock.OnNPCStrike);
        ServerApi.Hooks.NpcKilled.Register(this, ProgressLock.OnNPCKilled);
        ServerApi.Hooks.DropBossBag.Register(this, DropBossBags.OnDropBossBag);
        ServerApi.Hooks.ServerChat.Register(this, this.OnChat);
        On.Terraria.GameContent.CraftingRequestsSystemContext.CanCraftFromChest += CanCraft.OnCanCraftFromChest;
        On.Terraria.GameContent.BossDamageTracker.OnBossKilled += DamageTrackers.OnBossKilled;
        TShockAPI.Commands.ChatCommands.Add(new Command(Prem, PoutCmd.Pouts, pt, "pt"));
        TShockAPI.Commands.ChatCommands.Add(new Command(string.Empty, BakCmd.bakCmd, bak));
        TShockAPI.Commands.ChatCommands.Add(new Command(string.Empty, TeamData.tvCmd, "tv"));
        AddBackupCommands();
        TShockAPI.Commands.ChatCommands.Add(new Command(Prem, ResetNow, "poutreset", "流光重置")
        {
            AllowServer = true,
            HelpText = "执行服务器完整重置流程"
        });
    }

    protected override void Retire()
    {
        if (!maintenanceOnly && legacyStarted)
        {
            TShockAPI.Commands.ChatCommands.RemoveAll(x =>
                x.CommandDelegate == PlayerBackupService.HandleBackupCommand ||
                x.CommandDelegate == PlayerBackupService.HandleRestoreCommand);
            ProgressControl.PControl.Disable();
            GeneralHooks.ReloadEvent -= ReloadConfig;
            ServerApi.Hooks.GamePostInitialize.Deregister(this, this.GamePost);
            ServerApi.Hooks.ServerJoin.Deregister(this, OnServerJoin);
            GetDataHandlers.PlayerSpawn.UnRegister(this.OnPlayerSpawn);
            GetDataHandlers.PlayerUpdate.UnRegister(this.OnPlayerUpdate);
            GetDataHandlers.KillMe.UnRegister(OnKillMe);
            GetDataHandlers.PlayerTeam.UnRegister(TeamData.OnPlayerTeam);
            ServerApi.Hooks.ServerLeave.Deregister(this, this.OnServerLeave);
            GetDataHandlers.PlaceObject.UnRegister(this.OnPlaceObject);
            GetDataHandlers.MassWireOperation.UnRegister(this.OnWire);
            ServerApi.Hooks.NetGetData.Deregister(this, OnNetGetData);
            ServerApi.Hooks.GameUpdate.Deregister(this, OnGameUpdate);
            ServerApi.Hooks.NpcAIUpdate.Deregister(this, ProgressLock.OnNpcAIUpdate);
            ServerApi.Hooks.NpcStrike.Deregister(this, ProgressLock.OnNPCStrike);
            ServerApi.Hooks.NpcKilled.Deregister(this, ProgressLock.OnNPCKilled);
            ServerApi.Hooks.DropBossBag.Deregister(this, DropBossBags.OnDropBossBag);
            ServerApi.Hooks.ServerChat.Deregister(this, this.OnChat);
            On.Terraria.GameContent.CraftingRequestsSystemContext.CanCraftFromChest -= CanCraft.OnCanCraftFromChest;
            On.Terraria.GameContent.BossDamageTracker.OnBossKilled -= DamageTrackers.OnBossKilled;
            TShockAPI.Commands.ChatCommands.RemoveAll(x =>
            x.CommandDelegate == PoutCmd.Pouts ||
            x.CommandDelegate == BakCmd.bakCmd ||
            x.CommandDelegate == TeamData.tvCmd ||
            x.CommandDelegate == ResetNow);
        }
        legacyStarted = false;
    }
    #endregion

    private static ServerContext Root => UnifiedServerCoordinator.Servers.FirstOrDefault(s => s != null && s.IsRunning)!;
    private static bool PluginLoaded(string n) => UnifierApi.PluginHosts.RegisteredPluginHosts.SelectMany(h => h.Plugins).Any(p => p.Name == n);

    private static void ResetNow(CommandArgs args)
    {
        PoutCmd.Pouts(new CommandArgs("reset yes", args.Executor, new List<string> { "reset", "yes" }));
    }

    #region 配置重载读取与写入方法
    internal static Configuration Config = new(); // 配置文件实例
    private static void ReloadConfig(ReloadEventArgs args = null!)
    {
        LoadConfig();
        args.Player.SendMessage($"[{PluginName}]：重新加载配置完毕。", color);
    }
    private static void MigrateLegacyData()
    {
        try
        {
            var legacyPaths = new[]
            {
                Path.Combine(TShock.SavePath, "145\u4FEE\u590D\u5C0F\u516C\u4E3E"),
                Path.Combine(TShock.SavePath, "[流光系统]")
            };

            foreach (var legacyPath in legacyPaths)
            {
                if (!Directory.Exists(legacyPath) || string.Equals(legacyPath, MainPath, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (!Directory.Exists(MainPath))
                {
                    Directory.Move(legacyPath, MainPath);
                    TShock.Log.ConsoleInfo($"[{PluginName}]：已迁移旧版插件数据目录。");
                    continue;
                }

                TShock.Log.ConsoleInfo($"[{PluginName}]：检测到旧版插件数据目录；新目录已存在，请手动合并：{legacyPath}");
            }
        }
        catch (Exception ex)
        {
            TShock.Log.ConsoleError($"[{PluginName}]：旧版插件数据目录迁移失败：{ex.Message}");
        }
    }

    protected override void ReloadMaintenance(ReloadEventArgs args)
    {
        LoadMaintenanceSettings();
        UpdateNotice(Config.MotdEnabled);
        Changed();
    }

    private static void ApplyMaintenance(Configuration config)
    {
        config.AutoRegister = config.AutoPerm = config.AutoAddGM = config.AutoGod = false;
        config.ProgressLock = config.NoVisualLimit = config.TeamMode = false;
        config.MotdMess = (config.MotdMess ?? []).Where(s => !string.IsNullOrWhiteSpace(s)).ToArray();
        config.MotdEnabled = config.MotdEnabled && config.MotdMess.Length != 0;
        config.GameVersion = -1;
        config.AllowRegionGroup ??= [];
        Config = config;
    }

    private static void LoadMaintenanceSettings()
    {
        Directory.CreateDirectory(MainPath);
        var config = File.Exists(ConfigPath) ? Configuration.Read() : new Configuration();
        ApplyMaintenance(config);
        if (!File.Exists(ConfigPath))
        {
            var settings = new Dictionary<string, object>
            {
                ["启用进服公告"] = false,
                ["进服公告1"] = Array.Empty<string>(),
                ["玩家进入补备份"] = config.BackupPlayerOnJoin,
                ["玩家退出备份"] = config.BackupPlayerOnLeave,
                ["玩家备份保留数量"] = config.PlayerBackupKeep,
                ["禁用区域箱子材料"] = config.NoUseRgionCheat,
                ["禁用区域箱子范围"] = config.NoUseCheatRange,
                ["允许区域合成组"] = config.AllowRegionGroup
            };
            File.WriteAllText(ConfigPath, Newtonsoft.Json.JsonConvert.SerializeObject(settings, Newtonsoft.Json.Formatting.Indented));
        }
    }

    private static void LoadConfig()
    {
        MigrateLegacyData();
        // 创建配置文件夹
        if (!Directory.Exists(MainPath))
            Directory.CreateDirectory(MainPath);
        // 创建复制源文件文件夹
        if (!Directory.Exists(PoutCmd.CopyDir))
            Directory.CreateDirectory(PoutCmd.CopyDir);
        // 创建复制地图文件夹
        if (!Directory.Exists(PoutCmd.MapDir))
            Directory.CreateDirectory(PoutCmd.MapDir);
        // 创建导出存档文件夹
        if (!Directory.Exists(WritePlayer.WriteDir))
            Directory.CreateDirectory(WritePlayer.WriteDir);
        // 创建导入存档文件夹
        if (!Directory.Exists(ReaderPlayer.ReaderDir))
            Directory.CreateDirectory(ReaderPlayer.ReaderDir);
        // 创建自动备份文件夹
        if (!Directory.Exists(WritePlayer.AutoSaveDir))
            Directory.CreateDirectory(WritePlayer.AutoSaveDir);

        Config = Configuration.Read();
        Config.Write();
    }
    #endregion

    #region 世界加载完结束事件
    public static bool IsResetting = false; // 标记是否正在重置服务器
    private void GamePost(EventArgs args)
    {
        // 标记重置服务器状态为false，避免在服务器启动时误判
        if (IsResetting)
            IsResetting = false;

        if (Config.ServerLogBc)
        {
            Console.WriteLine($"\n----------{PluginName} v{Version}----------");

            Console.WriteLine(string.Empty);
            Console.WriteLine($"[本插件支持]");
            TShock.Log.ConsoleInfo($"1.导入导出SSC存档、自动备份存档、禁用区域箱子材料");
            TShock.Log.ConsoleInfo($"2.智能进服公告、跨版本进服、修复地图区块缺失、boss伤害排行");
            TShock.Log.ConsoleInfo($"3.批量改权限、导出权限表、复制文件、宝藏袋传送、修复局部图格");
            TShock.Log.ConsoleInfo($"4.自动注册、自动建GM组、自动配权、进度锁、重置服务器");
            TShock.Log.ConsoleInfo($"5.修复召唤入侵事件、修复天塔柱刷物品BUG、投票回档");
            TShock.Log.ConsoleInfo($"6.进服恢复队伍与出生点、投票切换队伍、投票修改队伍出生点");
            TShock.Log.ConsoleInfo($"指令/{pt} 权限:{pt}.use");
            TShock.Log.ConsoleInfo($"配置文件路径:{ConfigPath}");
            Console.WriteLine(string.Empty);

            if (Config.PostCMD.Any())
            {
                Console.WriteLine($"[开服执行指令]");
                PoutCmd.DoCommand(CompatHooks.ServerTarget, Config.PostCMD);
                Console.WriteLine(string.Empty);
            }

            if (Config.AutoFixWorld)
            {
                PoutCmd.ExecuteFix(CompatHooks.ServerTarget, false);
                Console.WriteLine(string.Empty);
            }

            if (Config.AutoPerm)
            {
                Console.WriteLine($"[自动配权提醒]");
                PoutCmd.ManagePerm(CompatHooks.ServerTarget, true);
                TShock.Log.ConsoleInfo($"如果不需要可批量移除:/pout del");
                Console.WriteLine(string.Empty);
            }

            if (Config.AutoAddGM && !TShock.Groups.GroupExists("GM"))
            {
                Console.WriteLine($"[自动建GM组]");
                TShock.Groups.AddGroup("GM", string.Empty, "*,!tshock.ignore.ssc", "193,223,186");
                TShock.Log.ConsoleInfo($"已创建GM权限组，请使用角色进入游戏后:");
                TShock.Log.ConsoleInfo($"在本控制台指定管理:/user group 玩家名 GM");
                Console.WriteLine(string.Empty);
            }

            if (Config.AutoRegister)
            {
                Console.WriteLine($"[自动注册功能]");
                var caibot = "CaiBotLitePlugin";
                var hasCaibot = PluginLoaded(caibot);
                if (hasCaibot)
                {
                    Config.AutoRegister = false;
                    Config.Write();
                    TShock.Log.ConsoleInfo($"检测到已存在【{caibot}】插件，自动注册功能已禁用");
                }
                else
                {
                    TShock.Log.ConsoleInfo($"自动注册功能已启用，检测到新玩家将自动注册账号，");
                    TShock.Log.ConsoleInfo($"默认注册密码为: {Config.DefPass}");
                    TShock.Log.ConsoleInfo($"玩家自己改密码: /password {Config.DefPass} 新密码");
                    TShock.Log.ConsoleInfo($"帮玩家修改密码: /user password 玩家名 新密码");
                }
                Console.WriteLine(string.Empty);
            }

            Console.WriteLine("----------------------------------------------\n");
        }
        else
        {
            if (Config.PostCMD.Any())
                PoutCmd.DoCommand(CompatHooks.ServerTarget, Config.PostCMD);

            if (Config.AutoFixWorld)
            {
                PoutCmd.ExecuteFix(CompatHooks.ServerTarget, false);
                Console.WriteLine(string.Empty);
            }

            if (Config.AutoPerm)
                PoutCmd.ManagePerm(CompatHooks.ServerTarget, true);

            if (Config.AutoAddGM && !TShock.Groups.GroupExists("GM"))
                TShock.Groups.AddGroup("GM", string.Empty, "*,!tshock.ignore.ssc", "193,223,186");

            if (Config.AutoRegister)
            {
                var caibot = "CaiBotLitePlugin";
                var hasCaibot = PluginLoaded(caibot);
                if (hasCaibot)
                {
                    Config.AutoRegister = false;
                    Config.Write();
                }
            }
        }
    }
    #endregion

    #region 加入服务器事件
    private void OnServerJoin(JoinEventArgs args)
    {
        var plr = TShock.Players[args.Who];
        if (plr is null) return;

        // 检测服务器是否正在重置并踢出玩家
        if (IsResetting)
        {
            plr.Disconnect($"服务器正在重置中禁止加入");
            return;
        }

        var user = TShock.UserAccounts.GetUserAccountByName(plr.Name);
        var data = GetData(plr.Name);
        if (user is null)
        {
            // 如果有Caibot 或 假人插件则返回
            var hasCaibot = PluginLoaded("CaiBotLitePlugin") || PluginLoaded("假人插件");
            if (!Config.AutoRegister || hasCaibot) return;

            // 如果开启随机密码则应用随机,否则使用默认密码
            string RandPass = GetRandPass();
            var pass = Config.RandPass ? RandPass : Config.DefPass;
            var group = TShock.Config.GlobalSettings.DefaultRegistrationGroupName;
            var NewUser = new UserAccount(plr.Name, pass, plr.UUID, group,
                                          DateTime.UtcNow.ToString("s"),
                                          DateTime.UtcNow.ToString("s"), "");
            try
            {
                // 缓存一下随机密码，用于播报
                data.DefPass = pass;

                // 给密码上个哈希，不然玩家改不了密码
                NewUser.CreateBCryptHash(pass);
                TShock.UserAccounts.AddUserAccount(NewUser);

                data.Motd = 1;
                data.Register = true;
            }
            catch (Exception ex)
            {
                TShock.Log.ConsoleError($"[{PluginName}]：自动注册失败 [{plr.Name}]: \n{ex.Message}");
            }
        }
        else
        {
            data.Motd = 1;
        }
    }
    #endregion

    #region 玩家离开服务器事件
    private void OnServerLeave(LeaveEventArgs args)
    {
        if (PeList.Contains(args.Who))
            PeList.Remove(args.Who);

        var plr = TShock.Players[args.Who];
        if (plr is null) return;
        PlayerBackupService.BackupOnLeave(plr);

        var data = GetData(plr.Name);
        if (data != null)
        {
            data.Motd = 0;
            data.Register = false;

            // 清理该玩家残留的临时文件
            data.rwFix = false;
            data.rwSnap = string.Empty;
            data.rwSign = string.Empty;
        }

        if (Config.TeamMode)
            TeamData.ClearApply(plr.Name);

        // 如果离开的玩家是申请人，取消申请
        if (BakCmd.curName == plr.Name)
        {
            CompatHooks.AllTargets.SendMessage(Grad($"{plr.Name} 已离开,他的个人回档申请已取消"), color);
            BakCmd.ClearApply();
        }
    }
    #endregion

    #region 玩家生成事件
    private void OnPlayerSpawn(object? sender, GetDataHandlers.SpawnEventArgs e)
    {
        var plr = e.Player;
        if (plr == null || !plr.IsLoggedIn) return;
        PlayerBackupService.BackupOnJoinIfMissing(plr);
        var data = GetData(plr.Name);
        if (data is null) return;

        // 管理进服无敌
        if (Config.AutoGod && plr.HasPermission(Prem) && e.SpawnContext == PlayerSpawnContext.SpawningIntoWorld)
        {
            var srv385 = plr.GetCurrentServer(); var Power = srv385.CreativePowerManager.GetPower<CreativePowers.GodmodePower>();
            Power.SetEnabledState(srv385, plr.Index, true);

            // 切图会再次触发出生事件，静默开启管理员无敌。
            CompatHooks.AllTargets.SendMessage(Grad("当前进度:{进度}"), color);
        }

        if (Config.TeamMode)
        {
            TeamData.TeamSpawn(e, plr, data);
        }
    }
    #endregion

    #region 玩家更新事件推送进服公告+自动注册反馈+恢复存档+修复物品召唤入侵
    private void OnPlayerUpdate(object? sender, GetDataHandlers.PlayerUpdateEventArgs e)
    {
        var plr = e.Player;
        if (plr is null || !plr.RealPlayer ||
           !plr.Active || !plr.IsLoggedIn)
            return;

        var data = GetData(plr.Name);

        // 如果开启队伍申请模式,刚进服就恢复队伍回到此队出生点
        if (Config.TeamMode)
            TeamData.IsJoinBackTeam(plr, data);

        // 进服公告
        if (Config.MotdEnabled && data.Motd == 1)
        {
            if (Config.MotdMess.Any())
                plr.SendMessage($"{Grad(string.Join("\n", Config.MotdMess), plr: plr)}", color);

            if (Config.PETip)
                PeText(plr);

            if (Config.MotdMess2Enabled)
                data.Motd = 2;
            else
                data.Motd = 0;
        }

        // 注册成功提示
        if (data.Register)
        {
            var regText = $"[{PluginName}]：已为您自动注册，默认密码为: {data.DefPass}\n" +
                          $"使用指令修改密码: /password {data.DefPass} 新密码\n";

            plr.SendMessage(Grad(regText), color);
            TShock.Log.ConsoleInfo($"[{PluginName}]：");
            TShock.Log.ConsoleInfo($"自动为玩家 {plr.Name} 注册账号,密码为 {data.DefPass}");
            TShock.Log.ConsoleInfo($"帮玩家修改密码: /user password {plr.Name} 新密码");
            data.Register = false;
        }

        // 检查是否需要恢复存档（玩家复活后）
        if (data.NeedRestores != null && !plr.Dead)
        {
            try
            {
                data.NeedRestores.RestoreCharacter(plr);
                plr.SendMessage($"已自动为你恢复存档物品!", color);
            }
            finally
            {
                data.NeedRestores = null;
            }
        }

        // 修复玩家使用物品召唤入侵后未正确触发入侵事件的情况
        if (Config.FixStartInvasion)
            FixStartInvasion.StartInvasion(plr);
    }
    #endregion

    #region 玩家死亡事件
    public static void OnKillMe(object? sender, GetDataHandlers.KillMeEventArgs e)
    {
        var plr = TShock.Players[e.PlayerId];
        if (plr is null || !plr.RealPlayer) return;

        var data = GetData(plr.Name);
        if (data is null) return;

        // 队伍模式惩罚
        if (Config.TeamMode)
            TeamData.TeamKillMe(e, plr, data);
    }
    #endregion

    #region 游戏更新事件
    private static long Teamframe = 0;  // 队伍投票计时器
    private static long checkFrame = 0; // 申请检查计时器
    public static bool hasApply = false; // 是否有申请存在
    private void OnGameUpdate(EventArgs args)
    {
        // 已改为玩家进入/退出被动备份，不再按时间全服扫描。
        // 队伍投票时间检查
        if (Config.TeamMode)
        {
            // 当有人刚进服或者回到出生点时
            // 每帧检查是否需要传送会队伍出生点
            if (TeamData.needTP.Count > 0)
                TeamData.BackTeamSpawn();

            // 当有投票时，每秒检查投票是否过期
            if (TeamData.VoteData.Count > 0 && ++Teamframe >= 60)
            {
                TeamData.CheckTimeout();
                Teamframe = 0;
            }
        }

        // 有投票时每秒检查1次过期时间,没有投票则返回
        if (Config.ApplyVote && hasApply && ++checkFrame >= 60)
        {
            // 检查当前申请
            if (BakCmd.curVote != null && BakCmd.curName != null)
            {
                // 检查申请是否超时
                var remain = DateTime.Now - BakCmd.curVote.ApplyTime;
                if (remain.TotalSeconds > Config.ApplyTime)
                {
                    // 发送超时消息
                    CompatHooks.AllTargets.SendMessage(Grad($"[{PluginName}]：{BakCmd.curName}的回档申请[c/FF5E57:已超时]自动关闭"), color);

                    // 清理申请状态
                    BakCmd.ClearApply();
                    hasApply = false;
                }
                else
                {
                    // 检查投票条件
                    if (BakCmd.CheckVote())
                        BakCmd.DoApprove(CompatHooks.ServerTarget);
                }
            }

            checkFrame = 0;
        }
    }
    #endregion

    #region 玩家聊天事件显示功能相关信息（交互型方法）
    private void OnChat(ServerChatEventArgs args)
    {
        var plr = TShock.Players[args.Who];
        if (plr is null || !plr.RealPlayer ||
           !plr.Active || !plr.IsLoggedIn)
            return;

        // 原始消息
        var Text = args.Text;

        // 检查是否为命令
        if (Text.StartsWith(TShock.Config.GlobalSettings.CommandSpecifier) ||
            Text.StartsWith(TShock.Config.GlobalSettings.CommandSilentSpecifier))
            return;

        // 检查是否输入"宝藏袋"相关传送
        if (Config.AllowTpBagText is not null && Config.AllowTpBagText.Count > 0)
        {
            // 检查是否包含任意一个关键词
            if (Config.AllowTpBagText.Any(Text.Contains))
            {
                DropBossBags.TpBag(Text, plr);
                return;
            }
        }

        // 原有的Motd显示逻辑
        if (Config.MotdEnabled)
        {
            var data = GetData(plr.Name);

            if (Config.MotdMess2Enabled && data.Motd == 2)
            {
                if (Config.MotdMess2.Any())
                    plr.SendMessage($"{Grad(string.Join("\n", Config.MotdMess2), plr: plr)}", color);
                data.Motd = 3;
                data.SendTime = DateTime.Now;
                return; // 设置完 motd3 后直接返回，避免后续代码执行
            }

            if (Config.MotdMess3Enabled && data.Motd == 3)
            {
                TimeSpan sendTime = DateTime.Now - data.SendTime;
                if (sendTime.TotalSeconds > 1)
                {
                    if (Config.MotdMess3.Any())
                        plr.SendMessage($"{Grad(string.Join("\n", Config.MotdMess3), plr: plr)}", color);

                    data.Motd = 0;
                    data.SendTime = DateTime.MinValue;
                }
            }
        }
    }
    #endregion

    #region 跨版本进服方法
    private void OnNetGetData(GetDataEventArgs args)
    {
        if (args.MsgID == TrProtocol.MessageID.ConnectRequest)
        {
            if (!Config.NoVisualLimit) return;

            args.Handled = true;

            if (Main.netMode is not 2) return;

            RemoteClient client = Root.Netplay.Clients[args.Msg.whoAmI];
            RemoteAddress ip = client.Socket.GetRemoteAddress();

            if (Root.Main.dedServ && Netplay.IsBanned(ip))
            {
                // 因封禁,禁止玩家连接
                Root.NetMessage.TrySendData((int)MessageID.Kick, args.Msg.whoAmI, -1, Lang.mp[3].ToNetworkText());
            }
            else if (client.State == 0)
            {
                if (string.IsNullOrEmpty(UnifiedServerCoordinator.ServerPassword))
                {
                    // 无密码服务器，直接通过
                    client.State = 1;
                    Root.NetMessage.TrySendData((int)MessageID.PlayerInfo, args.Msg.whoAmI);
                }
                else
                {
                    // 需要密码验证
                    client.State = -1;
                    Root.NetMessage.TrySendData((int)MessageID.RequestPassword, args.Msg.whoAmI);
                }
            }
        }
        else if (args.MsgID == (TrProtocol.MessageID)164) // PlayerPlatformInfo（手机端）＝164（1.4.5 官方包号；TrProtocol 枚举未命名，按协议库补丁 MessageID.cs 校对）
        {
            // 定位到数据包内容（跳过 PacketId）
            args.Msg.reader.BaseStream.Position = args.Index;
            args.Msg.reader.ReadByte(); // 版本号
            byte platId = args.Msg.reader.ReadByte(); // 平台ID
            if (platId == 0) PeList.Add(args.Msg.whoAmI);
        }
    }
    #endregion

    #region 判断PE玩家方法
    private static HashSet<int> PeList = new();  // 存储手游玩家的索引
    public static void PeText(TSPlayer plr)
    {
        if (PeList.Contains(plr.Index))
        {
            var mess2 = $"\n[c/FC6F62:注:] 聊天按钮放左边[c/FBA562:背包]UI界面\n" +
                        "既能显示[c/56DD77:长文本],也能[c/F2F861:方便]看指令\n" +
                        "[c/AAAAAA:(仅进服显示1次,后续不再弹出)]\n";

            plr.SendMessage(Grad(mess2), color);

            // 清理PE索引表 确保只提示一次
            PeList.Remove(plr.Index);
        }
    }
    #endregion

    #region 修复天塔柱刷物品BUG
    private void OnPlaceObject(object? sender, GetDataHandlers.PlaceObjectEventArgs e)
    {
        var plr = e.Player;
        if (plr is null || !plr.RealPlayer ||
            !plr.Active || !plr.IsLoggedIn ||
            !Config.FixPlaceObject)
            return;

        // 修复天塔柱刷物品BUG
        if (FixPlaceObject.TargetItem(e.Type))
        {
            FixPlaceObject.FixPlace(e);
        }
    }
    #endregion

    #region 精密线控仪事件
    private void OnWire(object? sender, GetDataHandlers.MassWireOperationEventArgs e)
    {
        var plr = e.Player;
        if (plr is null || !plr.RealPlayer ||
           !plr.Active || !plr.IsLoggedIn)
            return;

        WorldTile.FixSnap(e, plr);
    }
    #endregion

}

