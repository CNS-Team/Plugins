namespace AntiCheatingTool;

public class Protection
{
	public string WorldName { get; set; } = "";

	public string BuildingRegion { get; set; } = "";

	public bool UseSurface { get; set; }

	public int SpawnXRadius { get; set; } = 250;

	public bool SkyToSurface { get; set; } = true;

	public int UndergroundDepth { get; set; } = 1500;

	public int UndergroundXRadius { get; set; } = 250;

	public bool ShowEnterTip { get; set; } = false;

	public bool ShowLeaveTip { get; set; } = false;

	public string EnterTipText { get; set; } = "你已进入出生点保护区";

	public string LeaveTipText { get; set; } = "你已离开出生点保护区";

	public int TipCooldownSeconds { get; set; } = 5;
}
