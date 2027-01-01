using System;

namespace TerrariaApi.Server;

public sealed class CompatMessageBuffer
{
	public byte[] readBuffer = Array.Empty<byte>();

	public int whoAmI;
}
