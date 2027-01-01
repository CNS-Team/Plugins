using System.IO.Compression;
using Microsoft.Xna.Framework;
using Terraria;

namespace TileHelper;

public static class Sec3Saver
{
    internal static string FileName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
            Path.GetFileName(name)!=name || name is "." or "..") throw new InvalidDataException("建筑名称无效");
        if (name.EndsWith(".dat",StringComparison.OrdinalIgnoreCase) || name.EndsWith(".sec3",StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".secl",StringComparison.OrdinalIgnoreCase)) name=Path.GetFileNameWithoutExtension(name);
        if (name.StartsWith("schematic-",StringComparison.OrdinalIgnoreCase)) name=name[10..];
        if (string.IsNullOrWhiteSpace(name)) throw new InvalidDataException("请填写建筑名");
        return "schematic-"+name+".dat";
    }

    internal static string Resolve(string folder,string name)
    {
        var standard=Path.Combine(folder,FileName(name));
        if (Path.HasExtension(name)) return Path.Combine(folder,name);
        if (File.Exists(standard)) return standard;
        foreach (var ext in new[]{".dat",".sec3",".secl"})
        {
            var path=Path.Combine(folder,name+ext);
            if (File.Exists(path)) return path;
        }
        return standard;
    }

    public static Rectangle Save(ServerContext world,int x,int y,int x2,int y2,string name,string folder)
    {
        var area=new Rectangle(x,y,x2-x+1,y2-y+1);
        if (x2<x || y2<y || !world.WorldGen.InWorld(x,y,0) || !world.WorldGen.InWorld(x2,y2,0))
            throw new InvalidDataException("建筑超出地图边界");
        if (world.Main.chest.Any(c=>c!=null && new Rectangle(c.x,c.y,2,2).Intersects(area)) ||
            world.TileEntity.ByPosition.Keys.Any(p=>area.Contains(p.X,p.Y)))
            throw new InvalidDataException("请避开容器或方块实体，避免丢失数据");
        var signs=new List<Sec3Sign>();
        foreach (var s in world.Main.sign)
        {
            if (s==null || s.text==null || !area.Contains(s.x,s.y)) continue;
            var t=world.Main.tile[s.x,s.y];
            if (t.active() && TileMetadata.TileSign[t.type])
                signs.Add(new Sec3Sign { X=s.x-x,Y=s.y-y,Text=s.text });
        }
        Directory.CreateDirectory(folder);
        string path=Path.Combine(folder,FileName(name));
        string temp=Path.Combine(folder,Guid.NewGuid().ToString("N")+".tmp");
        try
        {
            using(var stream=File.Open(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                Write(stream,area,(col,row)=>world.Main.tile[x+col,y+row],signs,TileMetadata.TileFrameImportant);
            File.Move(temp,path,true);
        }
        finally { if(File.Exists(temp))File.Delete(temp); }
        return area;
    }

    internal static void Write(Stream stream,Rectangle area,Func<int,int,TileData> at,
        IReadOnlyList<Sec3Sign> signs,bool[] important)
    {
        using(var header=new BinaryWriter(stream,System.Text.Encoding.UTF8,true))
        {
            header.Write(area.X);header.Write(area.Y);header.Write(area.Width);header.Write(area.Height);
        }
        using var gzip=new GZipStream(stream,CompressionLevel.Fastest,true);
        using var writer=new BinaryWriter(new BufferedStream(gzip,32768));
        bool coatings=false;
        for(int col=0;col<area.Width;col++)
        for(int row=0;row<area.Height;row++)
        {
            var tile=at(col,row);
            writer.Write(tile.sTileHeader);
            writer.Write(tile.bTileHeader);
            writer.Write(tile.bTileHeader2);
            if(tile.active())
            {
                writer.Write(tile.type);
                if(important[tile.type]) { writer.Write(tile.frameX);writer.Write(tile.frameY); }
            }
            writer.Write(tile.wall);
            writer.Write(tile.liquid);
            coatings|=(tile.bTileHeader3&0xe0)!=0;
        }
        writer.Write(signs.Count);
        foreach(var s in signs) { writer.Write(s.X);writer.Write(s.Y);writer.Write(s.Text); }
        for(int i=1;i<12;i++)writer.Write(0);
        if(coatings)
        {
            writer.Write(0x33525541);
            for(int row=0;row<area.Height;row++)
            for(int col=0;col<area.Width;col++)writer.Write((byte)(at(col,row).bTileHeader3&0xe0));
        }
    }
}
