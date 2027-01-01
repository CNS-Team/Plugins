using System.Text.Json;
using System.Text.Json.Serialization;

namespace HouseRegion;

internal readonly record struct Plot(int Left, int Top, int Right, int Bottom)
{
    public static Plot From(int x, int y, int x2, int y2) =>
        new(Math.Min(x, x2), Math.Min(y, y2), Math.Max(x, x2), Math.Max(y, y2));
    [JsonIgnore] public int Width => Right - Left + 1;
    [JsonIgnore] public int Height => Bottom - Top + 1;
    [JsonIgnore] public bool Valid => Width is >= 10 and <= 120 && Height is >= 10 and <= 120;
    public bool Contains(int x, int y) => x >= Left && x <= Right && y >= Top && y <= Bottom;
    public bool Intersects(Plot other) => Left <= other.Right && other.Left <= Right &&
        Top <= other.Bottom && other.Top <= Bottom;
}

internal sealed record House(string Name, Guid World, string Map, Plot Area, int Owner)
{
    public int[] Managers { get; init; } = [];
    public int[] Users { get; init; } = [];
    public float? X { get; init; }
    public float? Y { get; init; }
    public bool PublicTravel { get; init; }
    public bool Manages(int id) => id > 0 && (Owner == id || Managers.Contains(id));
    public bool Allows(int id) => id > 0 && (Manages(id) || Users.Contains(id));
}

// No shared coordinates between maps, even after a season replaces a file under its old name.
internal sealed class Book
{
    private sealed class Snapshot(House[] rows)
    {
        internal readonly House[] Rows = rows;
        internal readonly ILookup<Guid, House> ByMap = rows.ToLookup(h => h.World);
        internal readonly Dictionary<string, House> Names = rows.ToDictionary(h => h.Name, StringComparer.OrdinalIgnoreCase);
        // A plot touches at most four 128-tile cells. Rebuild only on edits.
        internal readonly Dictionary<(Guid, int, int), House[]> Cells = rows
            .SelectMany(h => CellsOf(h.Area).Select(c => (Key: (h.World, c.X, c.Y), House: h)))
            .GroupBy(pair => pair.Key).ToDictionary(g => g.Key, g => g.Select(p => p.House).ToArray());
        private static IEnumerable<(int X, int Y)> CellsOf(Plot a)
        {
            for (int x = a.Left >> 7; x <= a.Right >> 7; x++)
            for (int y = a.Top >> 7; y <= a.Bottom >> 7; y++)
                yield return (x, y);
        }
    }
    private readonly object gate = new();
    private readonly string file;
    private volatile Snapshot state;
    public Book(string path)
    {
        file = path;
        var rows = File.Exists(file) ? JsonSerializer.Deserialize<House[]>(File.ReadAllBytes(file))
            ?? throw new InvalidDataException("房屋记录为空") : [];
        if (rows.Any(h => !h.Area.Valid || h.Owner <= 0 || h.World == Guid.Empty || !ValidName(h.Name) ||
            h.Users == null || h.Managers == null)) throw new InvalidDataException("房屋数据不完整");
        state = new(rows);
    }

    public bool MatchesDisk()
    {
        lock (gate)
        {
            var loaded = new Book(file);
            return JsonSerializer.SerializeToUtf8Bytes(loaded.state.Rows).AsSpan()
                .SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(state.Rows));
        }
    }

    public static bool ValidName(string name) => name.Length is >= 1 and <= 18 && name is not ("1" or "2" or "clear")
        && name.All(c => char.IsLetterOrDigit(c) || c is '_' or '-');
    public House? Find(string name) => state.Names.GetValueOrDefault(name);
    public IEnumerable<House> All => state.Rows;
    public House? At(Guid world, int x, int y)
    {
        if (state.Cells.TryGetValue((world, x >> 7, y >> 7), out var cells))
            foreach (var h in cells) if (h.Area.Contains(x, y)) return h;
        return null;
    }
    public bool AnyDenied(Guid world, Plot bounds, Func<House, bool> allows)
    {
        var snapshot = state;
        for (int x = bounds.Left >> 7; x <= bounds.Right >> 7; x++)
        for (int y = bounds.Top >> 7; y <= bounds.Bottom >> 7; y++)
            if (snapshot.Cells.TryGetValue((world, x, y), out var cells))
                foreach (var h in cells) if (h.Area.Intersects(bounds) && !allows(h)) return true;
        return false;
    }
    public string? Add(House h)
    {
        lock (gate)
        {
            if (h.World == Guid.Empty || h.Owner <= 0 || !ValidName(h.Name)) return "屋名限 1～18 个中文、字母、数字、横线或下划线，不能用 1、2、clear。";
            if (!h.Area.Valid) return "宽和高都要在 10～120 格之间，含两端。";
            if (Find(h.Name) != null) return "已有同名房屋，请换个屋名。";
            if (state.Rows.Count(a => a.Owner == h.Owner) >= 3) return "三图合计最多创建 3 处房屋。";
            if (state.ByMap[h.World].Any(a => a.Area.Intersects(h.Area))) return "与已有房屋重叠。";
            Save([.. state.Rows, h]);
            return null;
        }
    }
    public bool Replace(House previous, House? next)
    {
        lock (gate)
        {
            if (!ReferenceEquals(Find(previous.Name), previous)) return false;
            if (next != null && (!next.Area.Valid || previous.World != next.World || previous.Owner != next.Owner ||
                previous.Name != next.Name || state.ByMap[next.World].Any(h => h != previous && h.Area.Intersects(next.Area))))
                return false;
            Save(next == null ? state.Rows.Where(h => h != previous).ToArray()
                : state.Rows.Select(h => h == previous ? next : h).ToArray());
            return true;
        }
    }
    private void Save(House[] rows)
    {
        var snapshot = new Snapshot(rows);
        var tmp = file + ".new";
        using (var output = File.Create(tmp))
        {
            JsonSerializer.Serialize(output, rows);
            output.Flush(true);
        }
        File.Move(tmp, file, overwrite: true);
        state = snapshot;
    }
}
