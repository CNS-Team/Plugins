using System.Collections.Generic;

namespace TileHelper;

public class SwitchCommandConfig
{
	public string Name = "";

	public int X;

	public int Y;

	public int CooldownSeconds;

	public string CooldownScope = "Player";

	public string Permission = "";

	public bool IgnorePerms;

	public List<string> Commands = new List<string>();

	public string Feedback = "";
}
