namespace CommandTool;

internal class StandCommand
{
    [Newtonsoft.Json.JsonProperty("文本")]
    public string Text { get; set; } = "";


    [Newtonsoft.Json.JsonProperty("权限")]
    public string Permission { get; set; } = "";


    [Newtonsoft.Json.JsonProperty("用户组")]
    public string Group { get; set; } = "";
}
