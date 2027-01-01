using System.Globalization;

namespace EdgeStitch.Core;

// A snapshot of earned unlocks. Never substitute it for Terraria's per-map hardMode flag.
internal sealed class SeasonProgress
{
    // 旧 .flags 的肉山位可能来自任一图。必需模式只信任本模式的独立记录。
    internal const ulong WallBit = 1UL << SurvivalPolicy.Wall;
    private const ulong WestStarted = 1UL << 38, EastStarted = 1UL << 39;
    private const ulong WestDone = 1UL << 40, EastDone = 1UL << 41;
    private readonly string path;
    private readonly bool rpg;
    public ulong Flags { get; private set; }

    public SeasonProgress(string directory, Guid[] worlds, bool rpg = false)
    {
        this.rpg = rpg;
        if (worlds.Length != 3 || worlds.Contains(Guid.Empty) || worlds.Distinct().Count() != 3)
            throw new InvalidDataException("三图必须有独立且有效的地图标识。");
        Directory.CreateDirectory(directory);
        path = Path.Combine(directory, string.Join("-", worlds.Select(id => id.ToString("N"))) +
            (rpg ? ".rpg.flags" : ".flags"));
        if (!File.Exists(path)) return;
        if (!ulong.TryParse(File.ReadAllText(path), NumberStyles.None, CultureInfo.InvariantCulture, out var flags)
            || flags >= (rpg ? EastDone << 1 : WestStarted)
            || (flags >= WestStarted && (flags & WallBit) == 0)
            || ((flags & WestDone) != 0 && (flags & WestStarted) == 0)
            || ((flags & EastDone) != 0 && (flags & EastStarted) == 0))
            throw new InvalidDataException("生存进度记录异常，已保留原文件。");
        Flags = flags;
    }

    private static ulong Started(int index) => index switch { 0 => WestStarted, 2 => EastStarted, _ => 0 };
    private static ulong Done(int index) => index switch { 0 => WestDone, 2 => EastDone, _ => 0 };

    public bool CanStart(int index, bool hardMode) =>
        rpg && index is 0 or 2 && !hardMode && (Flags & (WallBit | Started(index))) == WallBit;

    public void Begin(int index)
    {
        if (!CanStart(index, false)) throw new InvalidOperationException("目标图不能重复启动困难转化。");
        Add(Started(index));
    }

    public void Complete(int index)
    {
        if (!rpg || (Flags & Started(index)) == 0) throw new InvalidOperationException("没有对应的困难转化记录。");
        Add(Done(index));
    }

    public string? SideDenial(int index, bool hardMode)
    {
        if (!rpg || index is not (0 or 2)) return "目标地图不属于本季两侧。";
        if ((Flags & WallBit) == 0) return "需要先在中图击败血肉墙。";
        return hardMode && (Flags & Done(index)) != 0 ? null : "目标地图尚未完成困难转化。";
    }

    public void Add(ulong earned)
    {
        ulong next = Flags | earned;
        if (next == Flags) return;
        using (var stream = new FileStream(path + ".new", FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(System.Text.Encoding.ASCII.GetBytes(next.ToString(CultureInfo.InvariantCulture)));
            stream.Flush(true);
        }
        File.Move(path + ".new", path, overwrite: true);
        Flags = next;
    }
}
