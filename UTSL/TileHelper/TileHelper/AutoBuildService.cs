using Microsoft.Xna.Framework;
using TShockAPI;

namespace TileHelper;

public class AutoBuildService
{
    private readonly Config _cfg;
    private readonly PluginState _state;
    private readonly OffsetManager _offset;
    private readonly object _gate = new();
    private bool warned;

    public AutoBuildService(Config cfg, PluginState state, OffsetManager offset)
    {
        _cfg = cfg;
        _state = state;
        _offset = offset;
    }

    public static string CurrentWorldIdentity(ServerContext world) => TileWorlds.Identity(world);
    public IReadOnlyList<ServerContext> RunningWorlds() => TileWorlds.RunningWorlds();

    public void RunForRunningWorlds()
    {
        foreach (var world in RunningWorlds())
            world.Dispatcher.Post(() => PasteIfNeeded(world, false));
    }

    public bool PasteIfNeeded(ServerContext world, bool force)
    {
        lock (_gate)
        {
            if (!_cfg.Enable || !TileWorlds.IsReady(world)) return false;
            var rule = TileWorlds.RuleFor(_cfg, world);
            if (rule == null)
            {
                if (!warned && _cfg.AutoBuild?.Enabled == true && string.IsNullOrWhiteSpace(_cfg.AutoBuild.WorldName))
                {
                    warned = true;
                    TShock.Log.ConsoleWarn("[TileHelper] 未指定目标世界，已跳过自动建筑。");
                }
                return false;
            }
            if (!force && rule.Trigger == "ManualOnly") return false;
            var id = TileWorlds.Identity(world);
            if (!Guid.TryParse(id, out var guid) || guid == Guid.Empty)
                throw new InvalidDataException("未读取到有效世界 UUID");
            var state = _offset.EnsureOrigin(world, rule);
            if (!force && state.AutoBuildDone) return false;
            if (!force && state.LastResult == "pending")
                throw new IOException("上次粘贴未确认，已保留备份，请先检查地图和建筑记录。");

            string path = Path.GetFullPath(Path.Combine(_cfg.BuildingFolder, rule.SchematicPath));
            Sec3Loader.Info(path, out int width, out int height);
            if (width < 1 || height < 1 || width > world.Main.maxTilesX || height > world.Main.maxTilesY)
                throw new InvalidDataException("建筑尺寸超出世界");
            var buffer = Sec3Loader.Load(path);
            int x = state.ActualOriginX, y = state.ActualOriginY;
            int ground = world.Main.spawnTileY;
            if (rule.AlignGround)
            {
                if (string.IsNullOrWhiteSpace(rule.WorldName) || rule.Anchor != "Spawn" || !rule.SaveAfterPaste || !rule.Overwrite)
                    throw new InvalidDataException("地面对齐需要指定世界、出生点锚点、覆盖并立即保存");
                ground = FindGround(world);
                x = checked(world.Main.spawnTileX + rule.OffsetX);
                y = checked(ground + rule.OffsetY);
                CheckSpawn(buffer, -rule.OffsetX, -rule.OffsetY);
            }
            var area = new Rectangle(x, y, buffer.Width, buffer.Height);
            if (!world.WorldGen.InWorld(x, y, 3) || !world.WorldGen.InWorld(area.Right - 1, area.Bottom - 1, 3))
                throw new InvalidDataException("建筑超出世界边界");
            if (!force && rule.IdempotentCheck && !rule.AlignGround)
            {
                var marker = world.Main.tile[x,y];
                if (marker.active() && marker.type == rule.MarkerTileType) return false;
            }
            if (world.Main.chest.Any(c => c != null && new Rectangle(c.x,c.y,2,2).Intersects(area)) ||
                world.TileEntity.ByPosition.Keys.Any(p => new Rectangle(p.X-2,p.Y-2,6,6).Intersects(area)) ||
                world.Main.sign.Any(s => s != null && new Rectangle(s.x,s.y,2,2).Intersects(area)) ||
                world.Main.sign.Count(s => s == null) < buffer.Signs.Count)
                throw new InvalidDataException("建筑与箱子、标牌或方块实体冲突，已取消");
            foreach (var sign in buffer.Signs)
            {
                if ((uint)sign.X >= buffer.Width || (uint)sign.Y >= buffer.Height)
                    throw new InvalidDataException("标牌超出建筑");
                var tile = buffer.At(sign.X, sign.Y);
                if (!tile.active() || tile.type >= TileMetadata.TileSign.Length || !TileMetadata.TileSign[tile.type])
                    throw new InvalidDataException("标牌缺少方块");
            }
            string worldId = world.Main.worldID.ToString();
            string region = Path.GetFileNameWithoutExtension(path);
            if (region.StartsWith("schematic-",StringComparison.OrdinalIgnoreCase)) region=region[10..];
            if (TShock.Regions.ListAllRegions(worldId).Any(r => r.Name == region || r.Area.Intersects(area)))
                throw new InvalidDataException("已有同名或相交的保护区域，请先确认现有建筑");

            string file = world.Main.worldPathName;
            string backups = Path.Combine(Config.FolderPath, "backups");
            Directory.CreateDirectory(backups);
            var backup = Path.Combine(backups, $"{guid:N}-{DateTime.UtcNow:yyyyMMddHHmmssfff}.wld");
            File.Copy(file, backup);
            var before = Digest(backup);
            if (!before.SequenceEqual(Digest(file))) throw new IOException("备份核对失败");
            state.ActualOriginX = x;
            state.ActualOriginY = y;
            state.LastAttemptUtc = DateTime.UtcNow;
            state.SchematicPath = rule.SchematicPath;
            state.AutoBuildDone = false;
            state.LastResult = "pending";
            _state.Save();

            // Region.InArea includes both endpoints. Store the coordinate deltas.
            if (_cfg.ProtectSec3Regions && !TShock.Regions.AddRegion(x, y, buffer.Width - 1, buffer.Height - 1, region, "Server", worldId))
                throw new IOException("创建保护区域失败，未粘贴");
            Sec3Paster.Paste(world, buffer, x, y, rule.Overwrite);
            if (rule.AlignGround) world.Main.spawnTileY = ground;
            if (rule.SaveAfterPaste)
            {
                world.WorldFile.SaveWorld(false);
                if (before.SequenceEqual(Digest(file))) throw new IOException("未确认地图已写入，保留 pending 记录");
            }
            state.LastResult = "pasted";
            state.AutoBuildDone = true;
            _state.Save();
            TShock.Log.ConsoleInfo($"[TileHelper] 已粘贴 {region} 到 {world.Name} ({x},{y}) {buffer.Width}x{buffer.Height}，备份 {Path.GetFileName(backup)}");
            return true;
        }
    }

    static byte[] Digest(string file)
    {
        using var input = File.OpenRead(file);
        return System.Security.Cryptography.SHA256.HashData(input);
    }

    static int FindGround(ServerContext world)
    {
        int x = world.Main.spawnTileX, y = world.Main.spawnTileY;
        for (int delta = 0; delta <= 20; delta++)
            foreach (int row in new[] { y + delta, y - delta })
                if (world.WorldGen.InWorld(x, row, 4) && world.WorldGen.SolidTile(x, row)
                    && !world.WorldGen.SolidTile(x, row - 1)) return row;
        throw new InvalidDataException("出生点上下 20 格内无合适地面");
    }

    static void CheckSpawn(Sec3Buffer buffer, int x, int y)
    {
        if (x < 1 || x >= buffer.Width - 1 || y < 3 || y >= buffer.Height)
            throw new InvalidDataException("出生点不在建筑内");
        for (int i = x - 1; i <= x + 1; i++)
        {
            var floor = buffer.At(i, y);
            if (!floor.active() || floor.inActive()) throw new InvalidDataException("建筑出生点缺少地面");
            for (int j = y - 3; j < y; j++)
            {
                var tile = buffer.At(i, j);
                if ((tile.active() && !tile.inActive()) || tile.liquid > 0)
                    throw new InvalidDataException("建筑出生点未留足空间");
            }
        }
    }
}
