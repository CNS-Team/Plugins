using System;

namespace TerrariaApi.Server;

public sealed class GreetPlayerEventArgs : EventArgs
{
	public int Who { get; set; }
}
