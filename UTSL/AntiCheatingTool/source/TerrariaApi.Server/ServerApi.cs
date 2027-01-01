using System;
using AntiCheatingTool;
using TShockAPI.Hooks;
using TrProtocol;
using UnifierTSL;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;

namespace TerrariaApi.Server;

public static class ServerApi
{
	public static class Hooks
	{
		public static readonly HookManager<JoinEventArgs> ServerJoin = new HookManager<JoinEventArgs>();

		public static readonly HookManager<LeaveEventArgs> ServerLeave = new HookManager<LeaveEventArgs>();

		public static readonly HookManager<GetDataEventArgs> NetGetData = new HookManager<GetDataEventArgs>();

		public static readonly HookManager<NpcStrikeEventArgs> NpcStrike = new HookManager<NpcStrikeEventArgs>();

		public static readonly HookManager<ProjectileAiUpdateEventArgs> ProjectileAIUpdate = new HookManager<ProjectileAiUpdateEventArgs>();

		public static readonly HookManager<ServerEvent> GamePostInitialize = new HookManager<ServerEvent>();

		public static readonly HookManager<ServerChatEventArgs> ServerChat = new HookManager<ServerChatEventArgs>();

		public static readonly HookManager<GreetPlayerEventArgs> NetGreetPlayer = new HookManager<GreetPlayerEventArgs>();
	}

	internal static bool IsSummon(short type) => type > 0 || (type >= -8 && type <= -1) || type == -10 || type == -16 || type == -19;

	internal static void OnRawPacket(ref ReadonlyEventArgs<ProcessPacketEvent> args)
	{
		var content = args.Content;
		ReadOnlySpan<byte> rawData = content.RawData;
		if (rawData.Length < 3) return;
		// Stop manual boss/invasion requests before TShock announces them.
		// Licenses and permanent world upgrades also use packet 61.
		if (rawData[0] is 61 or 113)
		{
			if (content.EventType != ProcessPacketEventType.BeforeAllLogic || rawData.Length < 5) return;
			short type = System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(rawData[3..]);
			if (rawData[0] == 61 && !IsSummon(type)) return;
		}
		else if (content.EventType != ProcessPacketEventType.BeforeAllLogic) return;
		if (rawData[0] is 13 or 21 or 31 or 33 or 61 or 113)
		{
			CompatMessageBuffer msg = new CompatMessageBuffer
			{
				readBuffer = rawData[0] is 13 or 61 or 113 ? Array.Empty<byte>() : rawData.ToArray(),
				whoAmI = content.Who
			};
			GetDataEventArgs e = new GetDataEventArgs
			{
				Msg = msg,
				MsgID = (MessageID)rawData[0],
				Index = 1,
				Length = rawData.Length - 1
			};
			bool itemDropHandled = CompatGetDataHandlers.TryInvokeFromPacket(msg.readBuffer, content.Who);
			Hooks.NetGetData.Invoke(e);
			if (itemDropHandled || e.Handled)
			{
				args.Handled = true;
			}
		}
	}
}
