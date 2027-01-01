using System.Globalization;
using System.Text;

namespace FixTools;

// A folder belongs to one world generation. Only files written with our exact
// naming scheme participate in scheduling and retention.
internal sealed class WorldArchive(string root, Guid id)
{
    private const string Stamp = "'utsl-'yyyyMMdd-HHmmssfff'Z.wld'";
    private readonly string folder = Path.Combine(root, id.ToString("N"));
    private DateTime latest;
    private DateTime nextScan;

    internal bool Due(DateTime utc, int interval, int keep)
    {
        if (interval <= 0 || id == Guid.Empty) return false;
        if (utc >= nextScan)
        {
            var files = Owned(utc);
            latest = files.Count == 0 ? DateTime.MinValue : files.Max(x => x.Time);
            if (keep > 0)
                foreach (var file in files)
                    if (file.Time < latest && (utc - file.Time).TotalMinutes >= keep)
                        File.Delete(file.Path);
            nextScan = utc.AddMinutes(5);
        }
        return latest == DateTime.MinValue || (utc - latest).TotalMinutes >= interval;
    }

    internal bool HasSnapshot => latest != DateTime.MinValue;

    private List<(DateTime Time, string Path)> Owned(DateTime utc)
    {
        var result = new List<(DateTime, string)>();
        if (!Directory.Exists(folder)) return result;
        CheckDirectory();
        foreach (var file in new DirectoryInfo(folder).EnumerateFiles("utsl-*.wld"))
            if ((file.Attributes & FileAttributes.ReparsePoint) == 0 &&
                DateTime.TryParseExact(file.Name, Stamp, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var time) && time <= utc)
                result.Add((time, file.FullName));
        return result;
    }

    private void CheckDirectory()
    {
        if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0 ||
            (File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("备份目录不能是链接");
    }

    internal void Capture(string source, DateTime utc)
    {
        if (id == Guid.Empty || !string.Equals(Path.GetExtension(source), ".wld", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("世界标识或地图路径无效");
        Directory.CreateDirectory(root);
        if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("备份目录不能是链接");
        Directory.CreateDirectory(folder);
        CheckDirectory();
        var target = Path.Combine(folder, utc.ToString(Stamp, CultureInfo.InvariantCulture));
        string temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read);
        Validate(input);
        input.Position = 0;
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                input.CopyTo(output);
                output.Flush(true);
                if (output.Length != input.Length) throw new IOException("世界副本长度不符");
                output.Position = 0;
                Validate(output);
            }
            File.Move(temporary, target);
            latest = utc;
            nextScan = utc;
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    // Check the Terraria 1.4 world header, identity and matching footer before
    // publishing. A partial save or a replacement world must never rotate a good copy.
    private void Validate(Stream stream)
    {
        using var r = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        if (r.ReadInt32() < 179 || !r.ReadBytes(7).AsSpan().SequenceEqual("relogic"u8) || r.ReadByte() != 2)
            throw new InvalidDataException("非当前版本世界文件");
        stream.Position = 24;
        int count = r.ReadInt16();
        if (count is < 5 or > 64) throw new InvalidDataException("地图分段数异常");
        int header = r.ReadInt32(), footer = header;
        if (header < 26 + 4 * count) throw new InvalidDataException("世界头偏移异常");
        for (int i = 1; i < count; i++)
        {
            int next = r.ReadInt32();
            if (next < footer || next >= stream.Length) throw new InvalidDataException("世界分段不完整");
            footer = next;
        }
        stream.Position = header;
        string name = r.ReadString();
        r.ReadString();
        r.ReadUInt64();
        if (new Guid(r.ReadBytes(16)) != id) throw new InvalidDataException("世界已更换");
        int worldId = r.ReadInt32();
        stream.Position = footer;
        if (!r.ReadBoolean() || r.ReadString() != name || r.ReadInt32() != worldId || stream.Position != stream.Length)
            throw new InvalidDataException("地图尾部校验失败");
    }
}
