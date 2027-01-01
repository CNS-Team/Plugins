using System;
using System.Collections.Generic;

namespace TileHelper;

public class CooldownTracker
{
	private readonly Dictionary<string, DateTime> _last = new Dictionary<string, DateTime>();

	public bool IsCooling(string key, int seconds)
	{
		if (seconds <= 0)
		{
			return false;
		}
		if (_last.TryGetValue(key, out var value))
		{
			return (DateTime.Now - value).TotalSeconds < (double)seconds;
		}
		return false;
	}

	public void Touch(string key)
	{
		_last[key] = DateTime.Now;
	}

	public void ClearPlayer(string keyPrefix)
	{
		List<string> list = new List<string>();
		foreach (string key in _last.Keys)
		{
			if (key.StartsWith(keyPrefix, StringComparison.Ordinal))
			{
				list.Add(key);
			}
		}
		foreach (string item in list)
		{
			_last.Remove(item);
		}
	}
}
