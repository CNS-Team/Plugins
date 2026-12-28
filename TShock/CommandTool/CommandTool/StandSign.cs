using Microsoft.Xna.Framework;
using Newtonsoft.Json;

namespace CommandTool;

internal class StandSign
{
    [JsonProperty("启用")]
    public bool Enable { get; set; }

    [JsonProperty("颜色")]
    public Color Color { get; set; }

    [JsonProperty("进入提示")]
    public string? OnEnter { get; set; }

    [JsonProperty("循环提示")]
    public string? Loop { get; set; }
}
