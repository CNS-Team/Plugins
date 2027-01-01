using System.Linq;
using TShockAPI;
using Terraria;

namespace TileHelper;

public static class Sec3Paster
{
	public static void Paste(ServerContext world, Sec3Buffer buf, int ox, int oy, bool overwrite)
	{
		for (int i = 0; i < buf.Width; i++)
		{
			for (int j = 0; j < buf.Height; j++)
			{
				int num = ox + i;
				int num2 = oy + j;
				if (world.WorldGen.InWorld(num, num2, 2))
				{
					TileData val = buf.At(i, j);
					TileData val2 = world.Main.tile[num, num2];
					if (overwrite || (!val2.active() && val2.wall <= 0))
					{
						val2.sTileHeader = val.sTileHeader;
						val2.bTileHeader = val.bTileHeader;
						val2.bTileHeader2 = val.bTileHeader2;
						val2.bTileHeader3 = val.bTileHeader3;
						val2.type = val.type;
						val2.frameX = val.frameX;
						val2.frameY = val.frameY;
						val2.wall = val.wall;
						val2.liquid = val.liquid;
						val2.skipLiquid(true);
						// TileCollection's indexer returns a value copy in UTSL.
						// Mutating that local copy only changed server memory in the
						// log path; assigning the complete tile is what persists.
						world.Main.tile[num, num2] = val2;
					}
				}
			}
		}
		FillSigns(world, buf, ox, oy);
		ResetSection(world, ox, oy, ox + buf.Width - 1, oy + buf.Height - 1);
	}

	public static void FillSigns(ServerContext world, Sec3Buffer buf, int ox, int oy)
	{
		//IL_0109: Unknown result type (might be due to invalid IL or missing references)
		//IL_010e: Unknown result type (might be due to invalid IL or missing references)
		//IL_011a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0121: Unknown result type (might be due to invalid IL or missing references)
		//IL_0129: Expected Obj, but got Unknown
		if (buf.Signs.Count == 0)
		{
			return;
		}
		foreach (Sec3Sign sign in buf.Signs)
		{
			int num = ox + sign.X;
			int num2 = oy + sign.Y;
			if (!world.WorldGen.InWorld(num, num2, 2))
			{
				continue;
			}
			ITile val = world.Main.tile[num, num2];
			if (!val.active() || val.type >= TileMetadata.TileSign.Length || !TileMetadata.TileSign[val.type])
			{
#if UTSL
				TShockAPI.Utils.Broadcast(world, "写牌子失败：该位置没有牌子瓦片", 255, 255, 0);
#else
				TSPlayer.All.SendWarningMessage("写牌子失败：该位置没有牌子瓦片");
#endif
				continue;
			}
			int num3 = -1;
			for (int i = 0; i < world.Main.sign.Length; i++)
			{
				if (world.Main.sign[i] != null && world.Main.sign[i].x == num && world.Main.sign[i].y == num2)
				{
					num3 = i;
					break;
				}
				if (world.Main.sign[i] == null && num3 == -1)
				{
					num3 = i;
				}
			}
			if (num3 == -1)
			{
#if UTSL
				TShockAPI.Utils.Broadcast(world, "写牌子失败：牌子数量已达上限", 255, 80, 80);
#else
				TSPlayer.All.SendErrorMessage("写牌子失败：牌子数量已达上限");
#endif
				continue;
			}
			world.Main.sign[num3] = new Sign
			{
				text = sign.Text,
				x = num,
				y = num2
			};
		}
	}

	public static void ResetSection(ServerContext world, int x, int y, int x2, int y2)
	{
		int sectionX = Netplay.GetSectionX(x);
		int sectionX2 = Netplay.GetSectionX(x2);
		int sectionY = Netplay.GetSectionY(y);
		int sectionY2 = Netplay.GetSectionY(y2);
		foreach (RemoteClient item in world.Netplay.Clients.Where((RemoteClient c) => c?.IsActive ?? false))
		{
			for (int num = sectionX; num <= sectionX2; num++)
			{
				for (int num2 = sectionY; num2 <= sectionY2; num2++)
				{
					item.TileSections[num, num2] = false;
				}
			}
		}
	}
}
