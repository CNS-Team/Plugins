using System.IO.Compression;
using Terraria;
using UnifierTSL.Servers;
using TilePackets = HookEvents.Terraria.NetMessage;

namespace WorldSwitchRouter;

public sealed partial class WorldSwitchRouterPlugin
{
    // Only a published router receives ticks. Preparation must not change the live codec.
    private int listening;

    private void AttachSections()
    {
        if (Volatile.Read(ref listening) != 0 || Interlocked.CompareExchange(ref listening, 1, 0) != 0)
            return;
        TilePackets.CompressTileBlock += WriteSection;
        if (Volatile.Read(ref listening) < 0)
            TilePackets.CompressTileBlock -= WriteSection;
    }

    protected override void Retire()
    {
        if (Interlocked.Exchange(ref listening, -1) == 1)
            TilePackets.CompressTileBlock -= WriteSection;
    }

    private void WriteSection(NetMessageSystemContext net, TilePackets.CompressTileBlockEventArgs args)
    {
        if (!args.ContinueExecution || !settings.Enabled || Volatile.Read(ref listening) != 1
            || net.root is not ServerContext || args.width != 200 || args.height != 150)
            return;

        // A section is a raw DEFLATE stream. Keep OTAPI's inner serializer and its hooks.
        // Stage the output so that an oversize packet never gets half of each encoding.
        using var encoded = new MemoryStream(8192);
        using (var deflate = new DeflateStream(encoded, CompressionLevel.Optimal, leaveOpen: true))
        using (var buffered = new BufferedStream(deflate, 16384))
        using (var writer = new BinaryWriter(buffered))
        {
            writer.Write(args.xStart);
            writer.Write(args.yStart);
            writer.Write(args.width);
            writer.Write(args.height);
            net.CompressTileBlock_Inner(writer, args.xStart, args.yStart, args.width, args.height);
        }

        // Two bytes for length, one for the packet id. Let the original codec handle outliers.
        if (encoded.Length > ushort.MaxValue - 3)
            return;
        args.stream.Write(encoded.GetBuffer(), 0, (int)encoded.Length);
        args.ContinueExecution = false;
    }
}
