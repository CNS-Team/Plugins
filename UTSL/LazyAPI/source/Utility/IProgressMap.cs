using LazyAPI.Enums;
using Terraria;

namespace ProgressHelper;

public interface IProgressMap
{
    bool GetStatus(Player? ply = null);
}

public class ProgressMatchAttribute(ProgressType type, params string[] names) : Attribute
{
    public ProgressType Type { get; } = type;
    public string[] Names { get; } = names;
}
