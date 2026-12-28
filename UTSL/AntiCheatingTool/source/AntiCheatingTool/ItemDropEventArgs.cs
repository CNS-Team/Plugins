using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework;

namespace AntiCheatingTool;

public sealed class ItemDropEventArgs : GetDataHandledEventArgs
{
	public Vector2 Position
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

	public int ID { get; set; }

	public int Type { get; set; }
}
