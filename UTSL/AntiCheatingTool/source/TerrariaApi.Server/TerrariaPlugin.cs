using System;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Terraria;
using UnifierTSL.Plugins;

namespace TerrariaApi.Server;

public abstract class TerrariaPlugin : LazyAPI.AntiCheatHooks
{
	public virtual string Name => ((object)this).GetType().Name;

	public virtual string Author => "Unknown";

	public virtual string Description => "";

	public virtual Version Version => new Version(1, 0);

	public int Order { get; set; }

	protected TerrariaPlugin(Main game)
	{
	}

	public abstract void Initialize();

	protected virtual void Dispose(bool disposing)
	{
	}

    protected override void InitializeStorage() => Initialize();
}
