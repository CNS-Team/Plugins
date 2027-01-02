using System.Reflection;
using System.Runtime.CompilerServices;
using AntiCheatingTool;
using TerrariaApi.Server;
using TrProtocol;
using TShockAPI;

internal static class ChestCheck
{
    static int Main(string[] args)
    {
        if (args.Length != 1) throw new ArgumentException("Supply an isolated runtime directory");
        string runtime = Path.GetFullPath(args[0]);
        AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
        {
            string name = new AssemblyName(e.Name).Name + ".dll";
            foreach (var dir in new[] { "lib", "plugins", "plugins/TShockAPI", "plugins/TShockAPI/lib", "app" })
            {
                string file = Path.Combine(runtime, dir, name);
                if (File.Exists(file)) return Assembly.LoadFrom(file);
            }
            return null;
        };
        var temp = Directory.CreateTempSubdirectory("chests-");
        string cwd = Environment.CurrentDirectory;
        try { Environment.CurrentDirectory = temp.FullName; return Run(); }
        finally { Environment.CurrentDirectory = cwd; temp.Delete(true); }
    }

    private sealed class Player : TSPlayer
    {
        public Player() : base("offline-check") { }
        public int Closed;
        public override void SendData(MessageID type, string text, int number, float number2, float number3, float number4, int number5)
        {
            if ((int)type != 33 || number != -1) throw new InvalidOperationException("unknown response");
            Closed++;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static int Run()
    {
        Terraria.Program.SavePath = Environment.CurrentDirectory;
        Terraria.Main.SkipAssemblyLoad = true;
        Terraria.Main.rand = new Terraria.Utilities.UnifiedRandom(42);
        UnifiedServerProcess.GlobalInitializer.Initialize(new UnifiedServerProcess.RootContext("check"));
        var method = typeof(AntiCheatingToolPlugin).GetMethod("HandleChestProtection", BindingFlags.NonPublic | BindingFlags.Static)!
            .CreateDelegate<Action<Config, GetDataEventArgs, TSPlayer>>();
        var config = new Config();
        var player = new Player();
        int count = 0, failed = 0;
        void Verify(string name, bool pass)
        {
            count++;
            if (!pass) { Console.WriteLine("FAIL " + name); failed++; }
        }
        byte[] open = [31, 200, 0, 100, 0];
        static byte[] State(short id) => [33, (byte)id, (byte)(id >> 8), 0, 0, 0, 0, 0];
        bool Blocked(byte[] body, int cached, int actual, int limit = 1)
        {
            config.MultiChestProtect.MaxOpenChests = limit;
            player.ActiveChest = cached;
            player.TPlayer.chest = actual;
            player.Closed = 0;
            var args = new GetDataEventArgs
            {
                MsgID = (MessageID)body[0], Index = 1, Length = body.Length - 1,
                Msg = new CompatMessageBuffer { whoAmI = 1, readBuffer = body }
            };
            method(config, args, player);
            return args.Handled;
        }
        Verify("ordinary open", !Blocked(open, -1, -1));
        Verify("first click after transfer", !Blocked(open, 15, -1) && player.ActiveChest == -1 && player.Closed == 0);
        Verify("other player occupied previous chest", !Blocked(open, 0, -1) && player.Closed == 0);
        for (short n = -5; n <= -2; n++)
        {
            Verify("personal storage " + n, !Blocked(open, n, n) && player.Closed == 0);
            Verify("personal sync " + n, !Blocked(State(n), -1, -1));
        }
        Verify("close", !Blocked(State(-1), 0, 0));
        Verify("same chest update", !Blocked(State(4), -1, 4));
        Verify("actually open", Blocked(open, 4, 4) && player.Closed == 1 && player.TPlayer.chest == -1);
        Verify("retry following close", !Blocked(open, player.ActiveChest, player.TPlayer.chest));
        Verify("uncached open", Blocked(open, -1, 4) && player.Closed == 1);
        Verify("different chest sync", Blocked(State(0), 0, 7));
        Verify("sync without open", Blocked(State(4), -1, -1));
        Verify("limit zero", Blocked(open, -1, -1, 0));
        Verify("close under limit zero", !Blocked(State(-1), 0, 0, 0));
        Verify("config allows multiple", !Blocked(open, 0, 0, 2));
        Console.WriteLine($"AntiCheatingTool {typeof(AntiCheatingToolPlugin).Assembly.GetName().Version}: {count-failed}/{count} checks passed");
        return failed > 0 ? 1 : 0;
    }
}
