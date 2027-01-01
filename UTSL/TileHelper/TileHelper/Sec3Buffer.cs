using System;
using System.Collections.Generic;
using Terraria;

namespace TileHelper;

public class Sec3Buffer
{
	public int X, Y;

	public int Width;

	public int Height;

#if UTSL
	public TileData[] Tiles = Array.Empty<TileData>();
#else
	public Tile[] Tiles = Array.Empty<Tile>();
#endif

	public List<Sec3Sign> Signs = new List<Sec3Sign>();

#if UTSL
	public TileData At(int x, int y)
#else
	public Tile At(int x, int y)
#endif
	{
		return Tiles[x * Height + y];
	}
}
