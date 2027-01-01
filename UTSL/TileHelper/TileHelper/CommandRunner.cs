using System;
using TShockAPI;
using Terraria;
using TShockAPI.Commanding;
using UnifierTSL.Commanding;
using UnifierTSL.Commanding.Composition;
using UnifierTSL.Commanding.Endpoints;

namespace TileHelper;

internal static class CommandRunner
{
	private static int generation, pending;
    internal static bool Busy => Volatile.Read(ref pending) != 0;
	internal static void Invalidate() => System.Threading.Interlocked.Increment(ref generation);

	public static void Run(TSPlayer player, string text)
	{
		if (player != null)
		{
			string text2 = Normalize(text);
			if (text2.Length != 0)
			{
#if UTSL
				ServerContext world = TileWorlds.ForPlayer(player);
				if (world == null || player.Index < 0 || player.Index >= byte.MaxValue)
				{
					return;
				}
				_ = Dispatch(player, world, ApplyPlaceholders(text2, player), System.Threading.Volatile.Read(ref generation));
#else
				Commands.HandleCommand(player, ApplyPlaceholders(text2, player));
#endif
			}
		}
	}

	private static async Task Dispatch(TSPlayer player, ServerContext world, string line, int epoch)
	{
        Interlocked.Increment(ref pending);
		try
		{
			if (!world.Dispatcher.CheckAccess()) await world.Dispatcher.SwitchAsync();
			if (epoch != System.Threading.Volatile.Read(ref generation) || !player.IsLoggedIn || !player.ConnectionAlive || TileWorlds.ForPlayer(player) != world || !ReferenceEquals(TShock.Players[player.Index], player)) return;
			var executor = new CommandExecutor(world, checked((byte)player.Index));
			string name = line[1..].Split(' ', 2)[0];
			if (Commands.GetRegisteredLegacyCommands().Any(c => c.Names.Contains(name, StringComparer.OrdinalIgnoreCase)))
			{
				Commands.HandleCommand(executor, line);
				return;
			}
			var result = await CommandDispatchCoordinator.DispatchAsync(new CommandDispatchRequest
			{
				EndpointId = new("tshock-player"),
				ExecutionContext = new TSExecutionContext(executor, true, new("player")),
				RawInput = line,
				CommandPrefixes = [Commands.Specifier, Commands.SilentSpecifier]
			}).ConfigureAwait(false);
			await world.Dispatcher.SwitchAsync();
			if (epoch == System.Threading.Volatile.Read(ref generation) && result.Matched && result.Handled && result.Outcome is { } outcome &&
				ReferenceEquals(TShock.Players[player.Index], player) && player.IsLoggedIn && player.ConnectionAlive && TileWorlds.ForPlayer(player) == world)
				CommandSystem.GetOutcomeWriter<CommandExecutor>().Write(executor, outcome);
		}
		catch (Exception error) { TShock.Log.ConsoleError($"[TileHelper] 触发指令失败：{error.GetType().Name}"); }
        finally { Interlocked.Decrement(ref pending); }
	}

	public static string Normalize(string text)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return "";
		}
		string text2 = text.Trim();
		string specifier = Commands.Specifier;
		string silentSpecifier = Commands.SilentSpecifier;
		if (!string.IsNullOrEmpty(specifier) && text2.StartsWith(specifier, StringComparison.Ordinal))
		{
			return text2;
		}
		if (!string.IsNullOrEmpty(silentSpecifier) && text2.StartsWith(silentSpecifier, StringComparison.Ordinal))
		{
			return text2;
		}
		return specifier + text2;
	}

	private static string ApplyPlaceholders(string text, TSPlayer player)
	{
		if (text.IndexOf('%') < 0)
		{
			return text;
		}
		string newValue = player.Name ?? "";
		string newValue2 = TileWorlds.Key(TileWorlds.ForPlayer(player)) ?? "";
		return text.Replace("%player%", newValue).Replace("%name%", newValue).Replace("%world%", newValue2);
	}
}
