using MonoMod.RuntimeDetour;
using TrProtocol.Models;
using TrProtocol.NetPackets.Modules;
using TShockAPI;
using UnifierTSL;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;
using UnifierTSL.Servers;

namespace PigeonCityPolicy;

public sealed partial class CityPolicy
{
    protected override void QuietCityTransfer(TransferPlayer original, byte slot, ServerContext destination, bool ignoreChecks)
    {
        var player = TShock.Players[slot];
        if (!IsCity(destination) || player is null)
        {
            original(slot, destination, ignoreChecks);
            return;
        }

        var previous = player.SilentJoinInProgress;
        player.SilentJoinInProgress = true;
        try { original(slot, destination, ignoreChecks); }
        finally { player.SilentJoinInProgress = previous; }
    }

    protected override void RejectCitySpawnRate(ref ReceivePacketEvent<NetCreativePowersModule> args)
    {
        if (!IsCity(args.Server) || args.Packet.CreativePower.PowerType != CreativePowerTypes.SetSpawnRate)
            return;

        var player = TShock.Players[args.Who];
        if (player?.HasPermission(Permissions.journey_setspawnrate) == true)
            return;

        args.HandleMode = PacketHandleMode.Cancel;
        args.StopPropagation = true;
    }
}
