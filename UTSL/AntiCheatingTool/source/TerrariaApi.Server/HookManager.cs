using System.Collections.Generic;

namespace TerrariaApi.Server;

public sealed class HookManager<T>
{
	private readonly List<HookHandler<T>> _handlers = new List<HookHandler<T>>();

	public void Register(TerrariaPlugin plugin, HookHandler<T> handler)
	{
		if (handler != null)
		{
			_handlers.Add(handler);
		}
	}

	public void Deregister(TerrariaPlugin plugin, HookHandler<T> handler)
	{
		_handlers.Remove(handler);
	}

	public void Invoke(T args)
	{
		HookHandler<T>[] array = _handlers.ToArray();
		foreach (HookHandler<T> hookHandler in array)
		{
			try
			{
				hookHandler(args);
			}
			catch
			{
			}
		}
	}
}
