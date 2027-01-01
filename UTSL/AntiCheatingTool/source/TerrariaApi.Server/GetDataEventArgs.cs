using System.Runtime.CompilerServices;
using TrProtocol;

namespace TerrariaApi.Server;

public sealed class GetDataEventArgs : HandledEventArgs
{
	public CompatMessageBuffer Msg { get; set; }

	public MessageID MsgID
	{
		[CompilerGenerated]
		get
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			return field;
		}
		[CompilerGenerated]
		set
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0002: Unknown result type (might be due to invalid IL or missing references)
			field = value;
		}
	}

	public int Index { get; set; }

	public int Length { get; set; }
}
