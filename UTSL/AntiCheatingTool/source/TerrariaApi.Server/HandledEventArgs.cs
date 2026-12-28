using System;

namespace TerrariaApi.Server;

public class HandledEventArgs : EventArgs
{
	public bool Handled { get; set; }
}
