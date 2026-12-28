using System.Collections.Generic;
using TShockAPI;

namespace TileHelper;

public class SwitchManager
{
	private readonly Config _cfg;

	private readonly OffsetManager _offset;

	private readonly CooldownTracker _cd;

	private readonly Dictionary<string, SwitchCommandConfig> _absTable = LazyAPI.TileHooks.Session.Switches;

	public SwitchManager(Config cfg, OffsetManager offset, CooldownTracker cd)
	{
		_cfg = cfg;
		_offset = offset;
		_cd = cd;
	}

	public void RebuildAbsoluteTable()
	{
		_absTable.Clear();
		foreach (ServerContext world in TileWorlds.RunningWorlds())
		{
			AutoBuildConfig? rule = TileWorlds.RuleFor(_cfg, world);
			if (rule == null)
			{
				continue;
			}
			if (rule.AlignGround && !_offset.HasCompleted(world)) continue;
			_offset.EnsureOrigin(world, rule);
			foreach (SwitchCommandConfig switchCommand in _cfg.SwitchCommands)
			{
				int num = _offset.ResolveX(world, switchCommand.X);
				int num2 = _offset.ResolveY(world, switchCommand.Y);
				_absTable[TableKey(world, num, num2)] = switchCommand;
			}
		}
	}

	private static string TableKey(ServerContext world, int x, int y)
	{
		return TileWorlds.Key(world) + "|" + x + "," + y;
	}

	public void HandleHitSwitch(TSPlayer player, ServerContext world, int absX, int absY)
	{
		//IL_00ba: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c4: Expected Obj, but got Unknown
		if (!_cfg.Enable || player == null || world == null || !_absTable.TryGetValue(TableKey(world, absX, absY), out SwitchCommandConfig value) || (!string.IsNullOrEmpty(value.Permission) && !player.HasPermission(value.Permission)))
		{
			return;
		}
		string key = ((value.CooldownScope == "Global") ? ("sw:g:" + value.Name) : ("sw:" + player.Name + ":" + value.Name));
		if (_cd.IsCooling(key, value.CooldownSeconds))
		{
			return;
		}
		// Never elevate the shared player while a command can complete asynchronously.
		RunCommands(player, value.Commands);
		_cd.Touch(key);
		if (!string.IsNullOrEmpty(value.Feedback))
		{
			player.SendInfoMessage(value.Feedback);
		}
	}

	private static void RunCommands(TSPlayer player, List<string> commands)
	{
		foreach (string command in commands)
		{
			CommandRunner.Run(player, command);
		}
	}
}
