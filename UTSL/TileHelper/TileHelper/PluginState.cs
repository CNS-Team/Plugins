using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using TShockAPI;

namespace TileHelper;

public class PluginState
{
	public Dictionary<string, WorldBuildState> Worlds = new Dictionary<string, WorldBuildState>();

	// Keep previous worlds when a new map reuses the same launcher slot.
	public Dictionary<string, WorldBuildState> History = new();

	public WorldBuildState Select(string key, string identity)
	{
		var old = GetWorld(key);
		if (old.WorldIdentity == identity) return old;
		if (!string.IsNullOrWhiteSpace(old.WorldIdentity))
			History[old.WorldIdentity] = old;
		if (History.TryGetValue(identity, out var restored))
			return Worlds[key] = restored;
		return Worlds[key] = new WorldBuildState { WorldName = key };
	}

	// Legacy fields are retained only for backward-compatible JSON loading.
	// Runtime code never uses them to choose a world.
	public string WorldSeed = "";

	public int ActualOriginX;

	public int ActualOriginY;

	public bool AutoBuildDone;

	public Dictionary<string, string> SwitchStates = new Dictionary<string, string>();

	public WorldBuildState GetWorld(string worldKey)
	{
		string key = string.IsNullOrWhiteSpace(worldKey) ? "<unknown>" : worldKey.Trim();
		if (!Worlds.TryGetValue(key, out WorldBuildState? state))
		{
			state = new WorldBuildState { WorldName = key };
			Worlds[key] = state;
		}
		return state;
	}

	[JsonIgnore]
	public static string FilePath => Path.Combine(Path.Combine(TShock.SavePath, "TileHelper"), "state.json");

	public static PluginState Load()
	{
		if (!File.Exists(FilePath)) return new PluginState();
		var state = JsonConvert.DeserializeObject<PluginState>(File.ReadAllText(FilePath));
		if (state?.Worlds == null || state.History == null)
			throw new InvalidDataException("建筑记录损坏，请先恢复 state.json");
		return state;
	}

	public void Save()
	{
		Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
		string temp = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
		try
		{
			File.WriteAllText(temp, JsonConvert.SerializeObject(this, Formatting.Indented));
			File.Move(temp, FilePath, true);
		}
		finally { if (File.Exists(temp)) File.Delete(temp); }
	}
}
public class WorldBuildState
{
	public string WorldName = "";

	public string WorldIdentity = "";

	public int ActualOriginX;

	public int ActualOriginY;

	public bool AutoBuildDone;

	public string SchematicPath = "";

	public string LastResult = "";

	public DateTime LastAttemptUtc;
}
