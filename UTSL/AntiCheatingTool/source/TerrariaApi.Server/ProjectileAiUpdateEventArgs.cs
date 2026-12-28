using Terraria;

namespace TerrariaApi.Server;

public sealed class ProjectileAiUpdateEventArgs : HandledEventArgs
{
	public Projectile Projectile { get; set; }
}
