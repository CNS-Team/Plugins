namespace TileHelper;

public class AutoBuildConfig
{
	public string WorldName = "";

	public bool Enabled;

	public string Trigger = "OnWorldLoad";

	public string SchematicPath = "schematic-spawn_hub.dat";

	public string Anchor = "Spawn";

	public int FixedX;

	public int FixedY;

	public int OffsetX;

	public int OffsetY;

	public bool Overwrite = true;

	public bool IdempotentCheck = true;

	public int MarkerTileType = 4;

	public bool AlignGround;

	public bool SaveAfterPaste = true;
}
