using System.Collections.Generic;

namespace CommandTool;

internal class SwitchCommandInfo
{
    [Newtonsoft.Json.JsonProperty("指令列表")]
    public List<string> commandList = new ();

    [Newtonsoft.Json.JsonProperty("冷却秒")]
    public float cooldown = 0f;

    [Newtonsoft.Json.JsonProperty("忽略权限")]
    public bool ignorePerms = false;
}
