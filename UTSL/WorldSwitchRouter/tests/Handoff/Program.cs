using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using UnifierTSL.Plugins;
using TShockAPI;
using Terraria;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;

internal static class Handoff
{
    const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    static void Assert(bool value,string message) { if(!value) throw new Exception(message); }

    static void Main(string[] args)
    {
        args=args.Select(Path.GetFullPath).ToArray();
        AssemblyLoadContext.Default.Resolving+=(ctx,asm)=>{
            foreach(var dir in new[]{"lib","plugins","plugins/TShockAPI","plugins/TShockAPI/lib","Core","app"}){
                var p=Path.Combine(args[0],dir,asm.Name+".dll");
                if(File.Exists(p))return ctx.LoadFromAssemblyPath(p);
            }
            return null;
        };
        var temp=Directory.CreateTempSubdirectory("router-");
        var cwd=Environment.CurrentDirectory;
        try { Environment.CurrentDirectory=temp.FullName; Run(args); }
        finally { Environment.CurrentDirectory=cwd; temp.Delete(true); }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Run(string[] args)
    {
        Terraria.Program.SavePath=Environment.CurrentDirectory;
        Terraria.Main.SkipAssemblyLoad=true;
        Terraria.Main.rand=new Terraria.Utilities.UnifiedRandom(42);
        UnifiedServerProcess.GlobalInitializer.Initialize(new UnifiedServerProcess.RootContext("test"));
        var hub=typeof(UnifierTSL.UnifierApi).GetProperty("EventHub")!;
        hub.SetValue(null,Activator.CreateInstance(hub.PropertyType,true));
        typeof(TShock).GetProperty("SavePath")!.SetValue(null,Environment.CurrentDirectory);
        File.Copy(Path.Combine(args[1],"AntiCheatingTool.json"),"AntiCheatingTool.json");
        File.Copy(Path.Combine(args[1],"settings.json"),"settings.json");
        var config=(IPluginConfigRegistrar)Activator.CreateInstance(typeof(UnifierTSL.UnifierApi).Assembly.GetType(
            "UnifierTSL.PluginHost.Configs.ConfigRegistrar")!,[null,Environment.CurrentDirectory])!;
        Console.WriteLine("profile="+Path.GetFileName(args[1]));
        foreach(var path in args.Skip(2))
        {
            var oldPath=Path.Combine(args[0],"plugins",Path.GetFileName(path));
            Exchange(config,oldPath,path);
        }
    }

    static int Subscriptions() {
        var del=(Delegate)typeof(HookEvents.Terraria.NetMessage).GetField("CompressTileBlock",Any)!.GetValue(null);
        return del?.GetInvocationList().Length??0;
    }
    static void Pulse()
    {
        var tick=typeof(LazyAPI.RouterDispatch).GetMethod("Tick",Any)!
            .CreateDelegate<LazyAPI.RouterCallback<ReadonlyNoCancelEventArgs<ServerEvent>>>();
        ReadonlyNoCancelEventArgs<ServerEvent> evt=default;
        tick(ref evt);
    }
    static BasePlugin Plugin(string path)
    {
        var context=new AssemblyLoadContext(Guid.NewGuid().ToString("N"),isCollectible:true);
        context.Resolving+=(_,name)=>Assembly.Load(name);
        var lib=context.LoadFromAssemblyPath(path);
        var entry=lib.GetTypes().Single(t=>typeof(BasePlugin).IsAssignableFrom(t)&&!t.IsAbstract);
        return (BasePlugin)Activator.CreateInstance(entry)!;
    }
    static void Dispose(BasePlugin item)
    {
        item.DisposeAsync(true).GetAwaiter().GetResult();
        AssemblyLoadContext.GetLoadContext(item.GetType().Assembly)!.Unload();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Exchange(IPluginConfigRegistrar config, string oldPath, string path)
    {
        var old=Plugin(oldPath);
        var name=Path.GetFileNameWithoutExtension(path);
        bool router=name=="WorldSwitchRouter";
        var baseline=Subscriptions();
        old.InitializeAsync(config,[]).GetAwaiter().GetResult();
        var a=(IHotReloadPlugin)old;
        foreach(bool abort in new[]{true,false}){
            var next=Plugin(path);
            var b=(IHotReloadPlugin)next;
            var before=old.GetType().Assembly.GetName().Version!;
            var after=next.GetType().Assembly.GetName().Version!;
            HotReloadRuntimeSnapshot snapshot=new(DateTime.UtcNow,0,[]);
            var result=a.ExportHotReloadStateAsync(new(1,name,before,after,snapshot)).Result;
            Assert(result.Accepted,"export");
            var state=new HotReloadEnvelope(1,name,before,after,result.State!,snapshot);
            var preparation=b.PrepareHotReloadAsync(new(state,config)).Result;
            Assert(preparation.Accepted,"prepare");
            Assert(Subscriptions()==baseline,"premature callback");
            old.ShutdownAsync().GetAwaiter().GetResult();
            Assert(b.ActivateHotReloadAsync(new(state,config)).Result.Accepted,"activate");
            if(router){
                Pulse();Pulse();
                Assert(Subscriptions()==baseline+1,"router callback");
                if(!abort) CheckSettings(next);
            }
            else {
                var cfg=next.GetType().GetProperty("CurrentConfig")!.GetValue(next)!;
                var guard=cfg.GetType().GetProperty("MultiChestProtect")!.GetValue(cfg)!;
                Assert((int)guard.GetType().GetProperty("MaxOpenChests")!.GetValue(guard)! == 1,"limit");
            }
            if(abort){
                Assert(a.ResumeAfterHotReloadAbortAsync(new(state,HotReloadReasonCode.ActivateFailed,"test")).Result.Recovered,"abort");
                Dispose(next);
                if(router) Pulse();
            }else{
                Dispose(old);
                if(router){Pulse();Assert(Subscriptions()==baseline+1,"premature detach");}
                next.ShutdownAsync().GetAwaiter().GetResult();
                Dispose(next);
            }
            Assert(Subscriptions()==baseline,"leaked callback");
            Console.WriteLine($"PASS {name} {before} -> {after} {(abort?"abort/restore":"activate/dispose")} callbacks={baseline}");
        }
    }
    static void CheckSettings(BasePlugin next)
    {
        var t=next.GetType();
        var update=t.GetMethod("LoadSettings",Any)!.CreateDelegate<Action<bool>>();
        void Refresh(){ t.GetField("nextCheck",Any)!.SetValue(null,0L);update(false); }
        object Read()=>t.GetField("settings",Any)!.GetValue(null)!;
        Refresh();
        var stable=Read();
        for(int i=0;i<100;i++)Refresh();
        Assert(ReferenceEquals(stable,Read()),"unchanged config");
        var original=File.ReadAllText("settings.json");
        File.WriteAllText("settings.json","{");
        Refresh();
        Assert(ReferenceEquals(stable,Read()),"invalid config");
        File.WriteAllText("settings.json","{\"启用\":false}");
        Refresh();
        Assert((bool)Read().GetType().GetProperty("Enabled")!.GetValue(Read())! == false,"changed config");
        File.WriteAllText("settings.json",original);
        Refresh();
        Assert((bool)Read().GetType().GetProperty("Enabled")!.GetValue(Read())! == true,"restored config");
        Console.WriteLine("PASS settings unchanged x100 + invalid + changed + restored");
    }
}
