using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using TShockAPI;

namespace TileHelper;

public class Config
{
	public int Version = 1;

	public bool Enable = true;

	public string BuildingFolder = "Data/TileHelper/buildings";

	public bool ProtectSec3Regions = true;

	public GlobalOffsetConfig GlobalOffset = new GlobalOffsetConfig();

	public AutoBuildConfig AutoBuild = new AutoBuildConfig();

	public List<AutoBuildConfig> WorldAutoBuilds = new List<AutoBuildConfig>();

	public List<SwitchCommandConfig> SwitchCommands = new List<SwitchCommandConfig>();

	public List<RegionTriggerConfig> RegionTriggers = new List<RegionTriggerConfig>();

	[JsonIgnore]
	public static string FolderPath => Path.Combine(TShock.SavePath, "TileHelper");

	[JsonIgnore]
	public static string FilePath => Path.Combine(FolderPath, "config.json");

	public static Config Load()
	{
		try
		{
			if (!Directory.Exists(FolderPath))
			{
				Directory.CreateDirectory(FolderPath);
			}
			if (!File.Exists(FilePath))
			{
				Config config = new Config();
				config.Save();
				return config;
			}
			return ConfigText.Parse(File.ReadAllText(FilePath)) ?? new Config();
		}
		catch
		{
			return new Config();
		}
	}

	public void Save()
	{
		if (!Directory.Exists(FolderPath))
		{
			Directory.CreateDirectory(FolderPath);
		}
		string text = ConfigText.BuildTemplate(this);
		if (ConfigText.Parse(text) != null)
		{
			File.WriteAllText(FilePath, text);
			return;
		}
		UnifierTSL.UnifierApi.Logger.Error("[TileHelper] 中文配置模板自检失败，已退回标准 JSON 写出 -> " + ConfigText.LastError);
		File.WriteAllText(FilePath, JsonConvert.SerializeObject((object)this, (Formatting)1));
	}
}
