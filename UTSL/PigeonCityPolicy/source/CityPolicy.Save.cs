using Terraria;
using TShockAPI;
using UnifierTSL;
using UnifierTSL.Servers;

namespace PigeonCityPolicy;

public sealed partial class CityPolicy
{
    protected override void StartServer(On.Terraria.NetplaySystemContext.orig_StartServer orig, NetplaySystemContext self)
    {
        orig(self);
        if (!IsCity(self.root)) return;
        SetClearDay(self.root);
    }

    private ServerContext? RunningDefaultCity() => UnifiedServerCoordinator.Servers
        .SingleOrDefault(server => server.IsRunning && string.Equals(server.Name, world, StringComparison.Ordinal));

    protected override void SaveFromCommand(CommandArgs args)
    {
        var server = args.Server ?? RunningDefaultCity();
        if (args.Executor.IsRest || args.Parameters.Count != 0 || server is null || !server.IsRunning || !IsCity(server))
        {
            args.Executor.SendErrorMessage("请在流光城或启动器控制台使用 citysave。");
            return;
        }


        // Let TShock serialize this alias with /save and its scheduled saves.
        if (args.Executor.IsClient && (TShock.Players[args.Executor.UserId] is not { } actor ||
            actor.GetCurrentServer() != server || !actor.HasPermission(Permissions.worldsave)))
        {
            args.Executor.SendErrorMessage("玩家已离开主城或不再具有地图保存权限。");
            return;
        }

        if (server.Netplay.Disconnect || !File.Exists(server.Main.worldPathName))
        {
            args.Executor.SendErrorMessage("主城未处于可保存状态，或正式地图文件不存在。");
            return;
        }

        SaveManager.SaveWorld(server, wait: false);
    }
}
