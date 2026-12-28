using TShockAPI;
using TerrariaApi.Server;

namespace AntiCheatingTool;

public class GetDataHandledEventArgs : HandledEventArgs
{
	public TSPlayer Player { get; set; }
}
