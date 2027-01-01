using UnifierTSL;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;
using Terraria;
using TerrariaApi.Server;
using TShockAPI;
using TShockAPI.Hooks;


namespace ProgressControl;

internal partial class PControl : TerrariaPlugin
{
    //xxx.foreach的return只会让他从=>{}的括号脱离，还是会接着循环，而foreach(var)则能从外部断开，彻底拜托外部函数
    //重置色EA00FF
    //重启色FF9000
    //NPC控制色28FFB8
    //指令色00A8FF
    //金表17，铂金表709，秒表3099，杀怪计数器3095，食人魔勋章3868，计划书903
    public override string Author => "z枳 羽学";
    public override string Description => GetString("计划书");
    public override string Name => System.Reflection.Assembly.GetExecutingAssembly().GetName().Name!;
    public override Version Version => new Version(1, 1, 0, 1);

    public static Config config = new Config();

    /// <summary>
    /// 用来防止一开服就重置/启，用来缓冲的时间间隔，单位分钟
    /// </summary>
    private static int AvoidTime => 5;
    //新权限
    internal readonly static string p_npc = "pco.npc";
    internal readonly static string p_com = "pco.com";
    internal readonly static string p_reload = "pco.reload";
    internal readonly static string p_reset = "pco.reset";
    internal readonly static string p_admin = "pco.admin";//p_admin最大，包括上面所有

    private static readonly Countdown countdownRestart = new();
    private static readonly Countdown countdownReset = new();
    private static readonly Countdown countdownCom = new();
    private long? started;
    private long nextAutomatic;
    private volatile bool stopped;
    /// <summary>
    /// NPC死亡次数触发器
    /// </summary>
    private static readonly Dictionary<int, bool> NpcAndKillCountTrigger = new Dictionary<int, bool>();

    private void Update(ref ReadonlyNoCancelEventArgs<ServerEvent> args)
    {
        var world = args.Content.Server;
        if (stopped || !world.IsRunning || world.Netplay.Disconnect) return;
        FixTools.WorldTile.Advance(world);
        if (!ReferenceEquals(Root, world)) return;

        long now = Environment.TickCount64;
        FixTools.PoutCmd.AdvanceMaintenance(now);
        if (started is long origin && now >= nextAutomatic)
        {
            long elapsed = (now - origin) / 1000;
            nextAutomatic = origin + (elapsed + 1) * 1000;
            RunAutomatic(elapsed);
        }
        RunManual(countdownReset, now, "重置", "EA00FF", ResetGame);
        RunManual(countdownRestart, now, "重启", "FF9000", RestartGame);
        if (countdownCom.TryAdvance(now, out int seconds) && seconds == 0) ActiveCommands();
    }

    private static void RunManual(Countdown plan, long now, string action, string color, Action execute)
    {
        if (!plan.TryAdvance(now, out int seconds)) return;
        if (seconds == 0)
        {
            execute();
            return;
        }
        int interval = seconds switch { >= 18000 => 3600, >= 3600 => 1800, >= 600 => 600, >= 60 => 60, >= 20 => 5, _ => 1 };
        if (seconds % interval != 0) return;
        var duration = seconds >= 60 ? HoursToM(seconds / 3600d, color) : $"[c/{color}:{seconds}] 秒";
        CompatHooks.AllTargets.SendInfoMessage(GetString($"服务器将在{duration}后{action}"));
        Console.WriteLine(GetString($"服务器将在 {seconds} 秒后{action}"));
    }

    private void RunAutomatic(long elapsed)
    {
        //刚开服的 AvoidTime 分钟内不要自动重置和重启，手动指令存在则不用执行
        if (config.OpenAutoReset && elapsed >= 60 * AvoidTime && !countdownReset.enable)
        {
            var span = config.StartServerDate.AddHours(config.HowLongTimeOfAotuResetServer) - DateTime.Now;
            var time_temp = span.TotalSeconds % 1;
            var time = time_temp >= 0.5 ? (int) span.TotalSeconds + 1 : (int) span.TotalSeconds;
            if (time >= 5 * 3600) //大于[5小时时，一小时一次广播
            {
                if (time % 3600 == 0)
                {
                    CompatHooks.AllTargets.SendInfoMessage(GetString($"世界将于{HoursToM(span.TotalHours, "EA00FF")}后重置"));
                    Console.WriteLine(GetString($"世界将于{HoursToM(span.TotalHours)}后重置"));
                }
            }
            else if (time >= 3600)// [1h ~ 5h)，30m一次广播
            {
                if (time % 1800 == 0)
                {
                    CompatHooks.AllTargets.SendInfoMessage(GetString($"世界将于{HoursToM(span.TotalHours, "EA00FF")}后重置"));
                    Console.WriteLine(GetString($"世界将于{HoursToM(span.TotalHours)}后重置"));
                }
            }
            else if (time >= 600)// [10m ~ 60m)，10m一次
            {
                if (time % 600 == 0)
                {
                    CompatHooks.AllTargets.SendInfoMessage(GetString($"世界将于{HoursToM(span.TotalHours, "EA00FF")}后重置"));
                    Console.WriteLine(GetString($"世界将于{HoursToM(span.TotalHours)}后重置"));
                }
            }
            else if (time >= 60)//[60s ~ 10m), 1m一次
            {
                if (time % 60 == 0)
                {
                    CompatHooks.AllTargets.SendInfoMessage(GetString($"世界将于{HoursToM(span.TotalHours, "EA00FF")}后重置"));
                    Console.WriteLine(GetString($"世界将于{HoursToM(span.TotalHours)}后重置"));
                }
            }
            else if (time >= 0)//[0 , 60)
            {
                CompatHooks.AllTargets.SendInfoMessage(GetString($"世界将于 [c/EA00FF:{span.Seconds}] 秒后重置"));
                Console.WriteLine(GetString($"世界将于 {span.Seconds} 秒后重置"));
            }
            else
            {
                started = null;
                ResetGame();
                return;
            }
        }
        //刚开服的 AvoidTime 分钟内不要自动重置和重启，手动指令存在时不用执行
        if (config.AutoRestartServer && elapsed >= 60 * AvoidTime && !countdownRestart.enable)
        {
            var span = config.LasetServerRestartDate.AddHours(config.HowLongTimeOfRestartServer) - DateTime.Now;
            var time_temp = span.TotalSeconds % 1;
            var time = time_temp >= 0.5 ? (int) span.TotalSeconds + 1 : (int) span.TotalSeconds;
            if (time >= 3600 * 5)//[5h, +oo)
            {
                if (time % 3600 == 0)
                {
                    CompatHooks.AllTargets.SendInfoMessage(GetString($"服务器将于{HoursToM(span.TotalHours, "FF9000")}后重启"));
                    Console.WriteLine(GetString($"服务器将于{HoursToM(span.TotalHours)}后重启"));
                }
            }
            else if (time >= 3600)//[1h, 5h)
            {
                if (time % 1800 == 0)
                {
                    CompatHooks.AllTargets.SendInfoMessage(GetString($"服务器将于{HoursToM(span.TotalHours, "FF9000")}后重启"));
                    Console.WriteLine(GetString($"服务器将于{HoursToM(span.TotalHours)}后重启"));
                }
            }
            else if (time >= 600)//[10m, 1h)
            {
                if (time % 600 == 0)
                {
                    CompatHooks.AllTargets.SendInfoMessage(GetString($"服务器将于{HoursToM(span.TotalHours, "FF9000")}后重启"));
                    Console.WriteLine(GetString($"服务器将于{HoursToM(span.TotalHours)}后重启"));
                }
            }
            else if (time >= 60)//[1m, 10m)
            {
                if (time % 60 == 0)
                {
                    CompatHooks.AllTargets.SendInfoMessage(GetString($"服务器将于{HoursToM(span.TotalHours, "FF9000")}后重启"));
                    Console.WriteLine(GetString($"服务器将于{HoursToM(span.TotalHours)}后重启"));
                }
            }
            else if (time >= 0)//[0s, 1m)
            {
                CompatHooks.AllTargets.SendInfoMessage(GetString($"世界将于 [c/FF9000:{span.Seconds}] 秒后重启"));
                Console.WriteLine(GetString($"世界将于 {span.Seconds} 秒后重启"));
            }
            else
            {
                started = null;
                RestartGame();
                return;
            }
        }
        //刚开服的 1 分钟里不要自动执行指令
        if (config.OpenAutoCommand && elapsed >= 60 && !countdownCom.enable)
        {
            if ((DateTime.Now - config.LasetAutoCommandDate).TotalHours >= config.HowLongTimeOfAutoCommand)
            {
                ActiveCommands();
            }
        }
    }

    private static PControl? _instance;
    internal static bool IsEnabled => _instance != null;

    internal static void Enable(Main game)
    {
        if (_instance != null) return;
        config = Config.LoadConfigFile();
        _instance = new PControl(game);
        _instance.Initialize();
    }

    internal static void Disable()
    {
        if (_instance == null) return;
        _instance.Dispose(true);
        _instance = null;
    }

    public PControl(Main game) : base(game) { }

    public override void Initialize()
    {
        FixTools.WorldTile.StartEdits();
        UnifierApi.EventHub.Game.PostUpdate.Register(Update, HandlerPriority.Normal);
        UnifierApi.EventHub.Game.IdleUpdate.Register(Update, HandlerPriority.Normal);
        ServerApi.Hooks.NpcAIUpdate.Register(this, this.NPCAIUpdate);
        ServerApi.Hooks.NpcStrike.Register(this, this.NPCStrike);
        ServerApi.Hooks.GamePostInitialize.Register(this, this.PostInit);
        ServerApi.Hooks.NpcKilled.Register(this, this.OnNPCKilled);
        GeneralHooks.ReloadEvent += this.OnReload;

        Commands.ChatCommands.Add(new Command("", this.PCO, "pco")
        {
            HelpText = GetString("输入 /pco help 来获取该插件的帮助")
        });
        /*
        Commands.ChatCommands.Add(new Command("", Test, "t")
        {
            HelpText = "输入 /t"
        });
        */
    }


    /*
    private void Test(CommandArgs args)
    {
        foreach (var v in config.NpcKillCountForAutoReset)
        {
            CompatHooks.AllTargets.SendInfoMessage(Lang.GetNPCNameValue(v.Key) + "死了：" + Main.BestiaryTracker.Kills.GetKillCount(ContentSamples.NpcBestiaryCreditIdsByNpcNetIds[v.Key]) + "次");
        }

    }
    */

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            stopped = true;
            UnifierApi.EventHub.Game.PostUpdate.UnRegister(Update);
            UnifierApi.EventHub.Game.IdleUpdate.UnRegister(Update);
            countdownReset.Cancel();
            countdownRestart.Cancel();
            countdownCom.Cancel();
            FixTools.PoutCmd.CancelMaintenance();
            FixTools.WorldTile.StopEdits();

            ServerApi.Hooks.NpcAIUpdate.Deregister(this, this.NPCAIUpdate);
            ServerApi.Hooks.NpcStrike.Deregister(this, this.NPCStrike);
            ServerApi.Hooks.GamePostInitialize.Deregister(this, this.PostInit);
            ServerApi.Hooks.NpcKilled.Deregister(this, this.OnNPCKilled);
            GeneralHooks.ReloadEvent -= this.OnReload;
            Commands.ChatCommands.RemoveAll(x => x.CommandDelegate == this.PCO);
        }
        base.Dispose(disposing);
    }


    private void OnReload(ReloadEventArgs e)
    {
        var config = Config.LoadConfigFile();
        e.Player.SendSuccessMessage(GetString("[流光系统]：重新加载配置完毕。"));

        if (config.HowLongTimeOfAotuResetServer < 0)
        {
            config.HowLongTimeOfAotuResetServer = 0;
        }

        if (config.HowLongTimeOfRestartServer < 0)
        {
            config.HowLongTimeOfRestartServer = 0;
        }

        if (config.HowLongTimeOfAutoCommand < 0)
        {
            config.HowLongTimeOfAutoCommand = 0;
        }
        //对自动重置的加载判断下
        if ((config.StartServerDate.AddHours(config.HowLongTimeOfAotuResetServer) - DateTime.Now).TotalHours <= AvoidTime * 1.0 / 60.0 && config.OpenAutoReset)
        {
            var temp = (DateTime.Now.AddMinutes(AvoidTime) - config.StartServerDate.AddHours(config.HowLongTimeOfAotuResetServer)).TotalHours;
            e.Player.SendInfoMessage(GetString($"重置世界倒计时过短，需Time大于 {temp:0.00} 来避免立刻重置(最短重置时间5分钟)，修改失败。若要立刻重置，请使用 /pco reset hand 指令"));
            config.HowLongTimeOfAotuResetServer = PControl.config.HowLongTimeOfAotuResetServer;
            config.OpenAutoReset = PControl.config.OpenAutoReset;
        }
        //对重启的判断下
        if ((config.LasetServerRestartDate.AddHours(config.HowLongTimeOfRestartServer) - DateTime.Now).TotalHours <= AvoidTime * 1.0 / 60.0 && config.AutoRestartServer)
        {
            var temp = (DateTime.Now.AddMinutes(AvoidTime) - config.LasetServerRestartDate.AddHours(config.HowLongTimeOfRestartServer)).TotalHours;
            e.Player.SendInfoMessage(GetString($"重启服务器倒计时过短，需Time大于 {temp:0.00} 来避免立刻重启(最短重启时间{AvoidTime}分钟)，修改失败。若要立刻重启，请使用 /pco reload hand 指令"));
            config.HowLongTimeOfRestartServer = PControl.config.HowLongTimeOfRestartServer;
            config.AutoRestartServer = PControl.config.AutoRestartServer;
        }
        //对自动执行指令的警告下
        if ((config.LasetAutoCommandDate.AddHours(config.HowLongTimeOfAutoCommand) - DateTime.Now).TotalSeconds <= 60.0 && config.OpenAutoCommand)
        {
            e.Player.SendInfoMessage(GetString("自动执行指令倒计时过短，可能即将开始自动执行指令"));
        }
        //对自动指令的情况过滤下
        var com_temp = new HashSet<string>();
        config.AutoCommandList.ForEach(x =>
        {
            var t = CorrectCommand(x);
            if (t != x && !string.IsNullOrWhiteSpace(t))
            {
                e.Player.SendInfoMessage(GetString($"你在配置文件中提供自动执行的指令：[/{x}] 含有多余斜杠和空格，已转化为等价指令：[/{t}]"));
            }
            if (!string.IsNullOrWhiteSpace(t))
            {
                com_temp.Add(t);
            }
            else
            {
                e.Player.SendInfoMessage(GetString("你在配置文件中提供了一个空白指令，已删除"));
            }
        });
        config.AutoCommandList = com_temp;
        //对预设重置地图名字的修正
        var world_name = new HashSet<string>();
        config.ExpectedUsageWorldFileNameForAotuReset.ForEach(x =>
        {
            var tempname = CorrectFileName(x);
            world_name.Add(tempname);
            if (tempname != x)
            {
                e.Player.SendInfoMessage(GetString($"你在配置文件中提供用于重置的地图名称：[{x}] 含有一些不规则的字符或不必要的后缀，已过滤：[{tempname}]"));
            }
        });
        config.ExpectedUsageWorldFileNameForAotuReset = world_name;
        //对预设重置地图名字和这次开服的名字相同警告下
        var world_name_temp = config.ExpectedUsageWorldFileNameForAotuReset.Count > 0 ? config.ExpectedUsageWorldFileNameForAotuReset.First() : "";
        if (world_name_temp == Root.Main.worldName && (config.OpenAutoReset || countdownReset.enable) && !config.DeleteWorldForReset)
        {
            e.Player.SendWarningMessage(GetString("警告：你当前在配置文件中提供的第一个用于重置的地图名称和当前地图名称相同，这会导致下次重置直接调用本次地图"));
        }

        //更新npc的死亡次数触发器
        NpcAndKillCountTrigger.Clear();
        foreach (var v in config.NpcKillCountForAutoReset)
        {
            NpcAndKillCountTrigger.TryAdd(v.Key, true);
        }
        //对自动指令的情况过滤下
        foreach (var npc in config.NpcKillCountForAutoReset)
        {
            for (var i = 1; i < npc.Value.Count; i++)
            {
                var t = CorrectCommand(npc.Value[i]!.ToString());
                if (t != npc.Value[i]!.ToString() && !string.IsNullOrWhiteSpace(t))
                {
                    e.Player.SendInfoMessage(GetString($"你在配置文件中提供的指令：[/{npc.Value[i]}] 含有多余斜杠和空格，已转化为等价指令：[/{t}]"));
                }
                if (!string.IsNullOrWhiteSpace(t))
                {
                    npc.Value[i] = t;
                }
                else
                {
                    e.Player.SendInfoMessage(GetString("你在配置文件中提供了一个空白指令，已删除"));
                }
            }
        }

        PControl.config = config;
        PControl.config.SaveConfigFile();
    }
}
