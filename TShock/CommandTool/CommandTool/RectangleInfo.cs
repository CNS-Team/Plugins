using System;
using Newtonsoft.Json;

namespace CommandTool;

internal class RectangleInfo
{
    [JsonProperty("X最小")]
    public int XMin = 0;

    [JsonProperty("X最大")]
    public int XMax = 0;

    [JsonProperty("Y最小")]
    public int YMin = 0;

    [JsonProperty("Y最大")]
    public int YMax = 0;

    [JsonProperty("停留秒")]
    public int Time = 0;

    [JsonProperty("指令")]
    public StandCommand[] Commands = Array.Empty<StandCommand>();

    [JsonProperty("牌子")]
    public StandSign Sign = new ();

    public bool Contains(int x, int y)
    {
        return x <= this.XMax && x >= this.XMin && y <= this.YMax && y >= this.YMin;
    }
}
