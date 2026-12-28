using System;
using static LazyAPI.TileSession;
using System.Collections.Generic;
using TShockAPI;

namespace TileHelper;

public class RegionTriggerService
{
	private readonly Config _cfg;

	private readonly OffsetManager _offset;

	private readonly CooldownTracker _cd;

	private readonly List<AbsRect> _rects = LazyAPI.TileHooks.Session.Rects;

	private readonly int[] _playerRect = LazyAPI.TileHooks.Session.PlayerRect;

	private readonly RectState[] _playerState = LazyAPI.TileHooks.Session.PlayerState;

	private readonly DateTime[] _enterTime = LazyAPI.TileHooks.Session.EnterTime;

	public RegionTriggerService(Config cfg, OffsetManager offset, CooldownTracker cd)
	{
		_cfg = cfg;
		_offset = offset;
		_cd = cd;

	}

	internal void ResetAllPlayers()
	{
		for (int i = 0; i < 256; i++)
		{
			_playerRect[i] = -1;
			_playerState[i] = RectState.Unset;
			_enterTime[i] = DateTime.MinValue;
		}
	}

	public void OnJoin(int who)
	{
		if (who >= 0 && who < 256)
		{
			_playerRect[who] = -1;
			_playerState[who] = RectState.Unset;
			_enterTime[who] = DateTime.MinValue;
		}
	}

	public void OnLeave(int who, string playerName)
	{
		if (who >= 0 && who < 256)
		{
			OnJoin(who);
		}
		_cd.ClearPlayer("region:" + playerName + ":");
	}

	public void RebuildAbsoluteRects()
	{
		_rects.Clear();
		foreach (ServerContext world in TileWorlds.RunningWorlds())
		{
			AutoBuildConfig? rule = TileWorlds.RuleFor(_cfg, world);
			if (rule == null)
			{
				continue;
			}
			if (rule.AlignGround && !_offset.HasCompleted(world)) continue;
			_offset.EnsureOrigin(world, rule);
			foreach (RegionTriggerConfig regionTrigger in _cfg.RegionTriggers)
			{
				if (!string.IsNullOrWhiteSpace(regionTrigger.WorldName) &&
					!string.Equals(regionTrigger.WorldName.Trim(), TileWorlds.Key(world), System.StringComparison.OrdinalIgnoreCase)) continue;
				_rects.Add(new AbsRect
				{
					WorldKey = TileWorlds.Key(world),
					XMin = _offset.ResolveX(world, regionTrigger.XMin),
					XMax = _offset.ResolveX(world, regionTrigger.XMax),
					YMin = _offset.ResolveY(world, regionTrigger.YMin),
					YMax = _offset.ResolveY(world, regionTrigger.YMax),
					Cfg = regionTrigger
				});
			}
		}
	}

	public void HandlePlayerUpdate(TSPlayer player, ServerContext world)
	{
		if (!_cfg.Enable || player == null || !player.Active || world == null)
		{
			return;
		}
		int index = player.Index;
		if (index < 0 || index >= 256)
		{
			return;
		}
		int tileX = (int)(player.TPlayer.Center.X / 16f);
		int tileY = (int)((player.TPlayer.Bottom.Y - 1) / 16f);
		int num = _playerRect[index];
		bool flag = num >= 0 && num < _rects.Count &&
			string.Equals(_rects[num].WorldKey, TileWorlds.Key(world), StringComparison.OrdinalIgnoreCase) &&
			_rects[num].Contains(tileX, tileY);
		switch (_playerState[index])
		{
		case RectState.Completed:
			if (!flag)
			{
				_playerRect[index] = -1;
				_playerState[index] = RectState.Unset;
			}
			return;
		case RectState.Doing:
			if (!flag)
			{
				_playerRect[index] = -1;
				_playerState[index] = RectState.Unset;
			}
			else if (!((DateTime.Now - _enterTime[index]).TotalSeconds < (double)_rects[num].Cfg.WaitSeconds))
			{
				RunEnterCommands(player, _rects[num]);
				_playerState[index] = RectState.Completed;
			}
			return;
		}
		for (int i = 0; i < _rects.Count; i++)
		{
			if (string.Equals(_rects[i].WorldKey, TileWorlds.Key(world), StringComparison.OrdinalIgnoreCase) &&
				_rects[i].Contains(tileX, tileY))
			{
				_playerRect[index] = i;
				_playerState[index] = RectState.Doing;
				_enterTime[index] = DateTime.Now;
				string key = CdKey(player.Name, _rects[i].Cfg.Name);
				if (_cd.IsCooling(key, _rects[i].Cfg.CooldownSeconds))
				{
					_playerState[index] = RectState.Completed;
				}
				else if (_rects[i].Cfg.WaitSeconds <= 0)
				{
					_playerState[index] = RectState.Completed;
					RunEnterCommands(player, _rects[i]);
				}
				break;
			}
		}
	}

	private static string CdKey(string playerName, string regionName)
	{
		return "region:" + playerName + ":" + regionName;
	}

	private void RunEnterCommands(TSPlayer player, AbsRect rect)
	{
		string key = CdKey(player.Name, rect.Cfg.Name);
		if (_cd.IsCooling(key, rect.Cfg.CooldownSeconds))
		{
			return;
		}
		foreach (StandCommand enterCommand in rect.Cfg.EnterCommands)
		{
			if (string.IsNullOrWhiteSpace(enterCommand.Text) || (!string.IsNullOrEmpty(enterCommand.Group) && !GroupMatches(player.Group, enterCommand.Group)))
			{
				continue;
			}
			if (!string.IsNullOrEmpty(enterCommand.Permission) && !player.HasPermission(enterCommand.Permission)) continue;
			try
			{
				CommandRunner.Run(player, enterCommand.Text);
			}
			catch (Exception ex)
			{
				TShock.Log.ConsoleError("[TileHelper] 区域指令执行失败: " + enterCommand.Text + " -> " + ex.Message);
			}
		}
		_cd.Touch(key);
	}

	private static bool GroupMatches(Group g, string name)
	{
		int num = 0;
		while (g != null && num++ < 32)
		{
			if (g.Name == name)
			{
				return true;
			}
			g = g.Parent;
		}
		return false;
	}
}
