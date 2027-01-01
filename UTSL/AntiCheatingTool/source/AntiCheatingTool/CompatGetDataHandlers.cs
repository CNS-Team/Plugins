using System;
using System.IO;
using Microsoft.Xna.Framework;
using TShockAPI;

namespace AntiCheatingTool;

public static class CompatGetDataHandlers
{
	public static event EventHandler<ItemDropEventArgs>? ItemDrop;

	internal static void InvokeItemDrop(ItemDropEventArgs args)
	{
		ItemDrop?.Invoke(null, args);
	}

	internal static bool TryInvokeFromPacket(byte[] raw, int who)
	{
		if (raw.Length < 25 || raw[0] != 21 || ItemDrop == null)
			return false;
		if (who < 0 || who >= TShock.Players.Length)
			return false;

		TSPlayer player = TShock.Players[who];
		if (player == null || string.IsNullOrEmpty(player.Name))
			return false;

		try
		{
			using var stream = new MemoryStream(raw, 1, raw.Length - 1, writable: false);
			using var reader = new BinaryReader(stream);
			var id = reader.ReadInt16();
			var position = new Vector2(reader.ReadSingle(), reader.ReadSingle());
			var velocity = new Vector2(reader.ReadSingle(), reader.ReadSingle());
			var stacks = reader.ReadInt16();
			var prefix = reader.ReadByte();
			var flags = reader.ReadByte();
			var noDelay = (flags & 0b11) <= 1;
			var type = reader.ReadInt16();

			var args = new ItemDropEventArgs
			{
				Player = player,
				ID = id,
				Position = position,
				Type = type
			};
			InvokeItemDrop(args);
			return args.Handled;
		}
		catch
		{
			return false;
		}
	}
}
