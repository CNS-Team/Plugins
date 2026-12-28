namespace TerrariaApi.Server;

public sealed class ServerChatEventArgs : HandledEventArgs
{
	public int Who { get; set; }

	public string Text { get; set; } = "";
}
