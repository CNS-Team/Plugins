using System;
using System.Collections.Generic;
using System.Linq;
using TShockAPI;
using UnifierTSL;

namespace TileHelper;

internal static class TileWorlds
{
	public static string Key(ServerContext world)
	{
		if (world == null)
		{
			return "";
		}
		try
		{
			string name = string.IsNullOrWhiteSpace(world.Name) ? world.Main.worldName : world.Name;
			if (!string.IsNullOrWhiteSpace(name))
			{
				return name.Trim();
			}
		}
		catch
		{
		}
		return (world.Name ?? "").Trim();
	}

	public static string DisplayName(ServerContext world)
	{
		if (world == null)
		{
			return "<null>";
		}
		string key = Key(world);
		string serverName = world.Name ?? "";
		if (!string.IsNullOrWhiteSpace(serverName) &&
			!string.Equals(key, serverName, StringComparison.OrdinalIgnoreCase))
		{
			return $"{key} (server={serverName})";
		}
		return string.IsNullOrWhiteSpace(key) ? "<unnamed>" : key;
	}

	public static string Identity(ServerContext world)
	{
		try
		{
			if (world?.Main?.ActiveWorldFileData != null)
			{
				return world.Main.ActiveWorldFileData.UniqueId.ToString();
			}
		}
		catch
		{
		}
		try
		{
			return world?.Main?.worldID.ToString() ?? "";
		}
		catch
		{
			return "";
		}
	}

	public static bool IsReady(ServerContext world)
	{
		try
		{
			return world != null &&
				world.IsRunning &&
				world.Main != null &&
				world.Main.ActiveWorldFileData != null &&
				!string.IsNullOrWhiteSpace(world.Main.worldName) &&
				world.Main.tile != null;
		}
		catch
		{
			return false;
		}
	}

	public static List<ServerContext> RunningWorlds()
	{
		try
		{
			return UnifiedServerCoordinator.Servers
				.Where(server => server != null && IsReady(server))
				.Select(server => (ServerContext)server)
				.ToList();
		}
		catch
		{
			return new List<ServerContext>();
		}
	}

	public static ServerContext? Find(string worldName)
	{
		if (string.IsNullOrWhiteSpace(worldName))
		{
			return null;
		}
		string wanted = worldName.Trim();
		List<ServerContext> worlds = RunningWorlds();
		return worlds.FirstOrDefault(world =>
				string.Equals(Key(world), wanted, StringComparison.OrdinalIgnoreCase) ||
				string.Equals(world.Name ?? "", wanted, StringComparison.OrdinalIgnoreCase));
	}

	public static ServerContext? ForPlayer(TSPlayer? player)
	{
		if (player == null || !player.Active)
		{
			return null;
		}
		try
		{
			ServerContext? world = player.GetCurrentServer();
			return world != null && IsReady(world) ? world : null;
		}
		catch
		{
			return null;
		}
	}

	public static AutoBuildConfig? RuleFor(Config cfg, ServerContext world)
	{
		if (cfg == null || world == null)
		{
			return null;
		}
		string key = Key(world);
		string serverName = world.Name ?? "";
		if (cfg.WorldAutoBuilds != null)
		{
			AutoBuildConfig? exact = cfg.WorldAutoBuilds.FirstOrDefault(rule =>
				rule != null &&
				rule.Enabled &&
				(!string.IsNullOrWhiteSpace(rule.WorldName)) &&
				(string.Equals(rule.WorldName.Trim(), key, StringComparison.OrdinalIgnoreCase) ||
				 string.Equals(rule.WorldName.Trim(), serverName, StringComparison.OrdinalIgnoreCase)));
			if (exact != null)
			{
				return exact;
			}
		}

		if (cfg.AutoBuild == null || !cfg.AutoBuild.Enabled)
		{
			return null;
		}

		// Legacy single-world configurations remain supported.  In a
		// multi-world process an unscoped legacy rule is deliberately ignored:
		// selecting "the first running world" is what caused the middle-world
		// paste to be written into the west world.
		if (!string.IsNullOrWhiteSpace(cfg.AutoBuild.WorldName))
		{
			return string.Equals(cfg.AutoBuild.WorldName.Trim(), key, StringComparison.OrdinalIgnoreCase) ||
				string.Equals(cfg.AutoBuild.WorldName.Trim(), serverName, StringComparison.OrdinalIgnoreCase)
				? cfg.AutoBuild
				: null;
		}
		return UnifiedServerCoordinator.Servers.Count() == 1 && !cfg.AutoBuild.AlignGround ? cfg.AutoBuild : null;
	}
}
