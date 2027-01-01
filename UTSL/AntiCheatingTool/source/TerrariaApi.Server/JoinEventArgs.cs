using System;

namespace TerrariaApi.Server;

public sealed class JoinEventArgs : EventArgs
{
	public int Who { get; set; }
}
