namespace TileHelper;

internal static class TileMetadata
{
	private static readonly bool[] FrameImportantTiles = BuildFrameImportantTiles();
	private static readonly bool[] SignTiles = BuildSignTiles();

	public static bool[] TileFrameImportant => FrameImportantTiles;
	public static bool[] TileSign => SignTiles;

	private static bool[] BuildFrameImportantTiles()
	{
		int length = Math.Max(TrProtocol.Constants.tileFrameImportant.Length, (int)Terraria.ID.TileID.Count);
		var result = new bool[length];
		Array.Copy(TrProtocol.Constants.tileFrameImportant, result, TrProtocol.Constants.tileFrameImportant.Length);
		return result;
	}

	private static bool[] BuildSignTiles()
	{
		var result = new bool[1024];
		foreach (int type in new[]
		{
			(int)Terraria.ID.TileID.Signs,
			(int)Terraria.ID.TileID.Tombstones,
			(int)Terraria.ID.TileID.AnnouncementBox,
			(int)Terraria.ID.TileID.ArrowSign,
			(int)Terraria.ID.TileID.PaintedArrowSign,
			(int)Terraria.ID.TileID.TatteredWoodSign
		})
		{
			if ((uint)type < (uint)result.Length)
			{
				result[type] = true;
			}
		}
		return result;
	}
}
