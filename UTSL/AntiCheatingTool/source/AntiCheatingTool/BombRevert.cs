using System;
using System.Collections.Generic;
using TShockAPI;
using Terraria;
using Terraria.ID;
using UnifierTSL.Logging;

namespace AntiCheatingTool;

public static class BombRevert
{
	public static bool TryGetItemId(Config cfg, int projType, out int itemId)
	{
		itemId = 0;
		Dictionary<string, int> projToItem = cfg.BombHandling.ProjToItem;
		if (projToItem == null)
		{
			return false;
		}
		if (!projToItem.TryGetValue(projType.ToString(), out var value))
		{
			return false;
		}
		if (value <= 0 || value >= ItemID.Count)
		{
			return false;
		}
		itemId = value;
		return true;
	}

	public static void RevertToItem(Projectile proj, int itemId)
	{
		LogQuiet("兼容层暂不生成掉落物，直接移除弹幕: " + itemId);
		RemoveSilently(proj);
	}

	public static void RemoveSilently(Projectile proj)
	{
		try
		{
			proj.active = false;
			proj.type = 0;
		}
		catch
		{
		}
	}

	private static void LogQuiet(string msg)
	{
		try
		{
			if (TShock.Log != null)
			{
				LoggerExt.Error<RoleLogger>(TShock.Log, "[AntiCheatingTool] " + msg, (Exception)null, (string)null, 0, "BombRevert.cs", "LogQuiet", 56);
			}
		}
		catch
		{
		}
	}
}
