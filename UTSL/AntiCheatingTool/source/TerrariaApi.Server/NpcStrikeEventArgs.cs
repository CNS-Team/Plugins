using Terraria;

namespace TerrariaApi.Server;

public sealed class NpcStrikeEventArgs : HandledEventArgs
{
	public NPC Npc { get; set; }

	public Player Player { get; set; }

	public int Damage { get; set; }
}
