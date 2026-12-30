using AurCore.API;

namespace AurCore.WorldInfo;

public sealed class WorldInfo : IWorldArrivalQuery
{
    public string ArrivalPermission => "aurcore.world.arrival";
    public string OnArrival(in WorldView destination) => $"已进入 {destination.WorldName}。";

    public QueryDefinition Definition { get; } = new("AurCore.WorldInfo", "aurworld",
        "aurcore.world.info", "查看当前地图和尺寸。");

    public string Execute(in WorldView world) =>
        $"{world.PlayerName} · {world.WorldName}（{world.Width} × {world.Height} 格）";
}
