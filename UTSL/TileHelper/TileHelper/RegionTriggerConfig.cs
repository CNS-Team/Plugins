using System.Collections.Generic;

namespace TileHelper;

public class RegionTriggerConfig
{
	public string Name = "";

	public string WorldName = "";

	public int XMin;

	public int XMax;

	public int YMin;

	public int YMax;

	public int WaitSeconds;

	public int CooldownSeconds;

	public List<StandCommand> EnterCommands = new List<StandCommand>();
}
