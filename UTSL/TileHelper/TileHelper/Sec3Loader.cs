using System.IO.Compression;
using Terraria;
using Terraria.ID;

namespace TileHelper;

// Existing .sec3/.secl files remain readable. All new saves use WorldEdit.
public static class Sec3Loader
{
    private static bool Header(FileStream file, string path, out int x, out int y, out int w, out int h)
    {
        x = y = 0;
        bool dat = path.EndsWith(".dat",StringComparison.OrdinalIgnoreCase);
        if (!dat && !path.EndsWith(".sec3",StringComparison.OrdinalIgnoreCase) &&
            !path.EndsWith(".secl",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("请使用 WorldEdit .dat 或旧版 .sec3、.secl");
        using var legacy = dat ? null : new GZipStream(file,CompressionMode.Decompress,true);
        using var reader = new BinaryReader((Stream)legacy ?? file,System.Text.Encoding.UTF8,true);
        if (dat) { x=reader.ReadInt32(); y=reader.ReadInt32(); }
        w=reader.ReadInt32(); h=reader.ReadInt32();
        if (w<=0 || h<=0 || w>8400 || h>2400) throw new InvalidDataException($"区域尺寸异常 {w}×{h}");
        return dat;
    }

    public static Sec3Buffer Load(string path) => Load(path,TileMetadata.TileFrameImportant);

    internal static Sec3Buffer Load(string path, bool[] important)
    {
        using var file=File.OpenRead(path);
        bool dat=Header(file,path,out int x,out int y,out int w,out int h);
        bool secl=path.EndsWith(".secl",StringComparison.OrdinalIgnoreCase);
        file.Position=file.Length-4;
        using var tail=new BinaryReader(file,System.Text.Encoding.UTF8,true);
        int length=tail.ReadInt32();
        if (length < w*h*(secl?6:7) || length>13*w*h+65536000+64+w*h)
            throw new InvalidDataException("压缩区块长度异常");
        file.Position=dat?16:0;
        using var gzip=new GZipStream(file,CompressionMode.Decompress);
        using var reader=new BinaryReader(new BufferedStream(gzip,32768));
        int used=0;
        if (!dat)
        {
            if (reader.ReadInt32()!=w || reader.ReadInt32()!=h) throw new InvalidDataException();
            used=8;
        }
        var buffer=new Sec3Buffer { X=x,Y=y,Width=w,Height=h,Tiles=new TileData[w*h] };
        for (int i=0;i<buffer.Tiles.Length;i++)
        {
            var tile=new TileData { sTileHeader=reader.ReadUInt16(),bTileHeader=reader.ReadByte(),bTileHeader2=reader.ReadByte() };
            used+=secl?6:7;
            if (tile.active())
            {
                tile.type=reader.ReadUInt16();
                used+=2;
                if (tile.type>=important.Length || tile.type>=TileID.Count) throw new InvalidDataException("未知物块");
                if (important[tile.type])
                {
                    tile.frameX=reader.ReadInt16();
                    tile.frameY=reader.ReadInt16();
                    used+=4;
                }
            }
            tile.wall=secl ? reader.ReadByte() : reader.ReadUInt16();
            if (tile.wall>=WallID.Count) throw new InvalidDataException("未知墙体");
            tile.liquid=reader.ReadByte();
            buffer.Tiles[i]=tile;
        }
        if (!secl)
        {
            int count=reader.ReadInt32();
            used+=4;
            if (count<0 || count>Math.Min(1000,w*h)) throw new InvalidDataException("标牌数量异常");
            for (int i=0;i<count;i++)
            {
                var sign=new Sec3Sign();
                if (!dat) sign.Text=ReadText(reader,ref used);
                sign.X=reader.ReadInt32(); sign.Y=reader.ReadInt32();
                used+=8;
                if (dat) sign.Text=ReadText(reader,ref used);
                if ((uint)sign.X>=w || (uint)sign.Y>=h) throw new InvalidDataException("标牌越界");
                buffer.Signs.Add(sign);
            }
        }
        if (dat)
        {
            for (int i=1;i<12;i++)
                if (reader.ReadInt32()!=0) throw new InvalidDataException("此建筑含未支持的容器或实体，已停止粘贴");
            used+=44;
            if (length-used==4+w*h && reader.ReadInt32()==0x33525541)
            {
                for (int row=0;row<h;row++)
                for (int col=0;col<w;col++)
                    buffer.Tiles[col*h+row].bTileHeader3=(byte)(reader.ReadByte()&0xe0);
                used+=4+w*h;
            }
        }
        if (used!=length || reader.BaseStream.ReadByte()!=-1) throw new InvalidDataException("区块不完整或存在不支持的附加数据");
        return buffer;
    }

    private static string ReadText(BinaryReader reader,ref int used)
    {
        int count=reader.Read7BitEncodedInt();
        if (count<0 || count>65536) throw new InvalidDataException("标牌文本过长");
        byte[] data=reader.ReadBytes(count);
        if (data.Length!=count) throw new EndOfStreamException();
        used+=count+(count<128?1:count<16384?2:3);
        return new System.Text.UTF8Encoding(false,true).GetString(data);
    }

    public static void Info(string path,out int width,out int height)
    {
        using var file=File.OpenRead(path);
        Header(file,path,out _,out _,out width,out height);
    }
}
