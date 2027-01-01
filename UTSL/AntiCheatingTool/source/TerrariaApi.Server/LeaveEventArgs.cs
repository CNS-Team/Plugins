using System;

namespace TerrariaApi.Server;

public sealed class LeaveEventArgs : EventArgs
{
	public int Who { get; set; }
}
