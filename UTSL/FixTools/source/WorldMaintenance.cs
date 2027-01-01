using System.Runtime.CompilerServices;
using TShockAPI;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;
using UnifierTSL.Servers;

namespace FixTools;

public partial class FixTools
{
    // The native stopwatch belongs to the world. Keep its initialization, pause,
    // reset and save path. Only defer the dedicated server's ten-minute trigger.
    internal static void NativeAutoSave(On.Terraria.MainSystemContext.orig_DoUpdate_AutoSave orig,
        Terraria.MainSystemContext self)
    {
        if (self.root is ServerContext && Terraria.Main.netMode == 2 && Terraria.Main.autoSave &&
            !self.gameMenu && self.saveTime is { IsRunning: true, ElapsedMilliseconds: < 900000 }) return;
        orig(self);
    }

    // World timing and pending saves survive promotion. Cache only the file index per revision.
    private readonly ConditionalWeakTable<WorldState, WorldArchive> archives = new();

    protected override void ActiveWorld(ref ReadonlyNoCancelEventArgs<ServerEvent> e) => Poll(e.Content.Server, true);
    protected override void IdleWorld(ref ReadonlyNoCancelEventArgs<ServerEvent> e) => Poll(e.Content.Server, false);

    private void Poll(ServerContext world, bool active)
    {
        if (!world.IsRunning) return;
        var state = worlds.GetOrCreateValue(world);
        long tick = Environment.TickCount64;
        if (tick < state.NextPoll) return;
        state.NextPoll = tick + 250;
        var id = world.Main.ActiveWorldFileData?.UniqueId ?? Guid.Empty;
        if (id == Guid.Empty) return;
        if (state.Id != id)
        {
            state.Id = id;
            state.Requested = state.LastActivity = null;
            state.NextArchive = tick + 8000 + (uint)id.GetHashCode() % 12000;
            archives.Remove(state);
        }
        if (active)
        {
            state.LastActivity = DateTime.UtcNow;
            if (Config.MotdEnabled)
            {
                for (int slot = 0; slot < TShock.Players.Length; slot++)
                {
                    if (world.Main.player[slot] is not { active: true } live ||
                        TShock.Players[slot] is not { Active:true, FinishedHandshake:true, IsLoggedIn:true } player ||
                        player.GetCurrentServer() != world || !ReferenceEquals(live, player.TPlayer) ||
                        !welcomed.TryAdd(player, new object())) continue;
                    Welcome(player, world);
                }
            }
        }
        if (tick < state.NextArchive) return;
        state.NextArchive = tick + 5000;
        try { UpdateArchive(world, state, active, DateTime.UtcNow); }
        catch (Exception ex)
        {
            state.NextArchive = tick + 60000;
            TShock.Log.ConsoleError($"[FixTools] {world.Name} 地图备份暂缓，1 分钟后重试。{ex.Message}");
        }
    }

    private void UpdateArchive(ServerContext world, WorldState state, bool active, DateTime utc)
    {
        var settings = TShock.Config.GetServerSettings(world.Name);
        var archive = archives.GetValue(state, key => new WorldArchive(Path.Combine(TShock.SavePath, "backups"), key.Id));
        bool due = archive.Due(utc, settings.BackupInterval, settings.BackupKeepFor);
        // A deserted map stops receiving native ticks. Finish its last dirty
        // interval on the existing save queue, never from the disconnect hook.
        bool idleSave = !active && settings.AutoSave && state.LastActivity.HasValue &&
            (world.Main.saveTime?.ElapsedMilliseconds >= 900000 ||
                (utc - state.LastActivity.Value).TotalMinutes >= 15);
        if (!due && !idleSave && !state.Requested.HasValue) return;
        string path = world.Main.worldPathName;
        if (!File.Exists(path)) throw new IOException("找不到世界存档");
        DateTime write = File.GetLastWriteTimeUtc(path);
        if (state.Requested is DateTime requested)
        {
            if (write == state.PreviousWrite)
            {
                if ((utc - requested).TotalMinutes < 2) return;
                state.Requested = null;
                throw new IOException("等待地图保存超时");
            }
            state.Requested = null;
        }
        if (state.LastActivity <= write) state.LastActivity = null;
        if (settings.AutoSave && state.LastActivity != null && (idleSave || due && archive.HasSnapshot)
            && (utc - write).TotalSeconds > 15)
        {
            state.PreviousWrite = write;
            if (idleSave) world.Main.saveTime?.Reset();
            SaveManager.SaveWorld(world, wait: false);
            state.Requested = utc;
            return;
        }
        if (!due) return;
        archive.Capture(path, utc);
        TShock.Log.ConsoleInfo($"[FixTools] {world.Name} 地图备份完成，间隔 {settings.BackupInterval} 分钟，保留 {settings.BackupKeepFor} 分钟");
        if (settings.ShowBackupAutosaveMessages)
            TShockAPI.Utils.Broadcast(world, "地图备份完成。", Microsoft.Xna.Framework.Color.LightGreen);
    }

    private static void Welcome(TSPlayer player, ServerContext world)
    {
        foreach (var line in Config.MotdMess)
            player.SendMessage(line.Replace("{地图}", world.Main.worldName), Microsoft.Xna.Framework.Color.White);
    }

}
