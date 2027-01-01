namespace VeinMiner;

// Terraria has no placement flag for ore. Remember confirmed player placements by map, even after restart.
internal sealed class OreMarks
{
    private readonly HashSet<int> placed=new();
    private readonly string path;
    private bool failed;
    private const int Limit=1000000;
    internal OreMarks(string root,Guid map)
    {
        path=Path.Combine(root,"VeinMiner",map.ToString("N")+".bin");
        try
        {
            if(!File.Exists(path))return;
            using var stream=File.OpenRead(path);
            if(stream.Length>Limit*4 || stream.Length%4!=0)throw new InvalidDataException();
            using var reader=new BinaryReader(stream);
            while(stream.Position<stream.Length)placed.Add(reader.ReadInt32());
        }
        catch(Exception){failed=true;}
    }
    internal bool Blocked(int x,int y)=>failed || placed.Contains((x<<16)|y);
    internal void Add(int x,int y)
    {
        int packed=(x<<16)|y;
        if(failed || !placed.Add(packed))return;
        try
        {
            if(placed.Count>Limit)throw new InvalidDataException();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var file=new FileStream(path,FileMode.Append,FileAccess.Write,FileShare.Read);
            using var writer=new BinaryWriter(file);
            writer.Write(packed);
        }
        catch(Exception){failed=true;}
    }
}
