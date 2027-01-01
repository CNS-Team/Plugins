using Terraria;

namespace TileHelper;

public class OffsetManager
{
	private readonly Config _cfg;

	private readonly PluginState _state;

	public OffsetManager(Config cfg, PluginState state)
	{
		_cfg = cfg;
		_state = state;
	}

	public bool HasCompleted(ServerContext world) =>
		_state.Worlds.TryGetValue(TileWorlds.Key(world), out var state) &&
		state.WorldIdentity == TileWorlds.Identity(world) && state.AutoBuildDone;

	public int ResolveX(ServerContext world, int relX, int localOffX = 0)
	{
		WorldBuildState state = _state.GetWorld(TileWorlds.Key(world));
		return relX + state.ActualOriginX + _cfg.GlobalOffset.X + localOffX;
	}

	public int ResolveY(ServerContext world, int relY, int localOffY = 0)
	{
		WorldBuildState state = _state.GetWorld(TileWorlds.Key(world));
		return relY + state.ActualOriginY + _cfg.GlobalOffset.Y + localOffY;
	}

	public WorldBuildState ComputeOrigin(ServerContext world, AutoBuildConfig rule)
	{
		string identity = TileWorlds.Identity(world);
		WorldBuildState state = _state.Select(TileWorlds.Key(world), identity);
		state.WorldName = TileWorlds.Key(world);
		state.WorldIdentity = identity;

		int num;
		int num2;
		if (string.Equals(rule.Anchor, "Fixed", StringComparison.OrdinalIgnoreCase))
		{
			num = rule.FixedX;
			num2 = rule.FixedY;
		}
		else
		{
			num = world.Main.spawnTileX;
			num2 = world.Main.spawnTileY;
		}
		state.ActualOriginX = num + rule.OffsetX;
		state.ActualOriginY = num2 + rule.OffsetY;
		return state;
	}

	public WorldBuildState EnsureOrigin(ServerContext world, AutoBuildConfig rule)
	{
		string identity = TileWorlds.Identity(world);
		WorldBuildState state = _state.Select(TileWorlds.Key(world), identity);
		if (string.IsNullOrWhiteSpace(state.WorldIdentity))
		{
			return ComputeOrigin(world, rule);
		}
		return state;
	}
}
