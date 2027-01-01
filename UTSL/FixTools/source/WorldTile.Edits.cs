using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Xna.Framework;
using TShockAPI;
using UnifierTSL.Servers;
using static FixTools.Utils;

namespace FixTools;

public static partial class WorldTile
{
    // One edit per world. A player leaving after the first write must not strand half a building.
    private sealed class Edit(ServerContext server, TSPlayer owner, Rectangle area, string label,
        TileData? source, Action<Rectangle, bool>? edit, bool undo, Action? completed)
    {
        private readonly Guid worldId = server.Main.ActiveWorldFileData.UniqueId;
        private readonly string name = owner.Name;
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private TileData? before;
        private int changed;
        private int offset;
        private bool hasInactive;
        private bool committed;

        private bool SameWorld => server.Main.ActiveWorldFileData.UniqueId == worldId;
        private bool SameSession => ReferenceEquals(TShock.Players[owner.Index], owner)
            && owner.ConnectionAlive && owner.Name == name && ReferenceEquals(owner.GetCurrentServer(), server);

        public bool Step()
        {
            if (!SameWorld) return true;
            if (before == null)
            {
                if (!SameSession) return true;
                if (area.Width <= 0 || area.Height <= 0 || area.Left < 0 || area.Top < 0 ||
                    area.Right > server.Main.maxTilesX || area.Bottom > server.Main.maxTilesY ||
                    (source != null && (source.Tiles?.GetLength(0) != area.Width || source.Tiles.GetLength(1) != area.Height)))
                    throw new InvalidDataException("编辑区域或快照尺寸无效");
                var snapshot = GetTileData(server, area);
                if (!undo)
                {
                    var stack = LoadUndo(server, name);
                    stack.Push(new UndoOperation { Area = area, BeforeState = snapshot, Timestamp = DateTime.Now });
                    SaveUndo(server, name, stack);
                }
                // Operation 13 toggles the entire selection according to its original state.
                hasInactive = snapshot.HasInactive;
                before = snapshot;
            }

            int end = Math.Min(area.Width * area.Height, offset + 256);
            if (source != null)
            {
                ClearRange(server, area, offset, end);
                changed = FixTile(server, area, source, changed, offset, end);
            }
            else
            {
                for (int n = offset; n < end;)
                {
                    int y = n % area.Height;
                    int length = Math.Min(end - n, area.Height - y);
                    edit!(new Rectangle(area.X + n / area.Height, area.Y + y, 1, length), hasInactive);
                    n += length;
                }
            }
            offset = end;
            if (offset < area.Width * area.Height) return false;
            if (source != null) FixItem(server, source);
            if (undo) PopUndo(server, name);
            committed = true;
            if (SameSession)
            {
                string count = source == null ? "" : $" {changed} 个图格，";
                string hint = undo ? "" : "\n撤销操作：/pt bk";
                owner.SendMessage($"{label}完成，{count}用时 {clock.ElapsedMilliseconds} ms{hint}", color);
            }
            completed?.Invoke();
            return true;
        }

        public void Rollback()
        {
            if (committed || !SameWorld || before == null) return;
            KillAll(server, area.Left, area.Right - 1, area.Top, area.Bottom - 1);
            FixTile(server, area, before, 0);
            FixItem(server, before);
            before = null;
        }
    }

    private static readonly ConcurrentDictionary<ServerContext, Edit> edits = new();
    private static volatile bool stopping;

    internal static void StartEdits() => stopping = false;

    private static bool QueueEdit(ServerContext server, TSPlayer player, Rectangle area, string label,
        TileData? source = null, Action<Rectangle, bool>? edit = null, bool undo = false, Action? completed = null)
    {
        if (!stopping && edits.TryAdd(server, new Edit(server, player, area, label, source, edit, undo, completed)))
            return true;
        player.SendMessage("当前世界有未完成的编辑，请稍后再试。", color);
        return false;
    }

    internal static void Advance(ServerContext server)
    {
        if (stopping || !edits.TryGetValue(server, out var job)) return;
        try
        {
            if (!job.Step()) return;
        }
        catch (Exception error)
        {
            TShock.Log.ConsoleError($"[FixTools] 编辑失败：{error}");
            TryRollback(job);
        }
        edits.TryRemove(new KeyValuePair<ServerContext, Edit>(server, job));
    }

    private static void TryRollback(Edit job)
    {
        try { job.Rollback(); }
        catch (Exception ex) { TShock.Log.ConsoleError($"[FixTools] 回滚失败，已保留原撤销文件：{ex}"); }
    }

    internal static void StopEdits()
    {
        stopping = true;
        foreach (var pair in edits)
        {
            if (!edits.TryRemove(pair)) continue;
            var server = pair.Key;
            if (!server.IsRunning || server.Netplay.Disconnect) continue;
            try
            {
                if (server.Dispatcher.CheckAccess()) TryRollback(pair.Value);
                else server.Dispatcher.Post(() => TryRollback(pair.Value));
            }
            catch (Exception ex) { TShock.Log.ConsoleError($"[FixTools] 世界已停止，保留撤销文件：{ex.Message}"); }
        }
    }
}
