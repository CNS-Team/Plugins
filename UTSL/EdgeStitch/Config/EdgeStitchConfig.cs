using System.Text.Json;
using System.Text.Json.Serialization;

namespace EdgeStitch.Config;

/// <summary>
/// EdgeStitch 配置。
///
/// 「世界链」决定谁接在谁旁边：链中第 i 个世界的【东边缘】出去 → 第 i+1 个世界的【西边缘】。
/// 例如 ["West", "Dev", "East"] 表示 West — Dev — East 首尾相接成一条链。
/// </summary>
public sealed class EdgeStitchConfig
{
    /// <summary>世界名顺序，必须与 config.json 里的 autoStartServers.name 一致。</summary>
    [JsonPropertyName("世界链")]
    public List<string> WorldChain { get; set; } = [];

    /// <summary>链的两端是否相连（West 的西边直接通到 East 的东边），可做成环。</summary>
    [JsonPropertyName("首尾相连成环")]
    public bool Loop { get; set; }

    [JsonPropertyName("魔法海螺跨图")]
    public bool OceanTravel { get; set; }

    /// <summary>边缘带宽度（图格）。未配置「陆地边缘」的世界用它：距世界边缘这么多格内触发。</summary>
    [JsonPropertyName("边缘带宽度_格")]
    public int EdgeBandTiles { get; set; } = 40;

    /// <summary>同一玩家的两次换乘最小间隔，防止在接缝处来回弹。</summary>
    [JsonPropertyName("传送冷却_毫秒")]
    public int CooldownMs { get; set; } = 250;

    /// <summary>触地优先找地面，空中优先原高度。搜索上下各 10 到 20 格。</summary>
    [JsonPropertyName("地面搜索范围_格")]
    public int GroundSearchTiles { get; set; } = 20;

    /// <summary>是否只在玩家朝世界外侧移动时才触发（强烈建议开启）。</summary>
    [JsonPropertyName("仅朝外移动时触发")]
    public bool RequireOutwardVelocity { get; set; } = true;

    /// <summary>
    /// 各世界「可通行区域的陆地边缘」（图格 X 坐标）。
    ///
    /// 抹海缝合之后，世界两端是【虚空】而不是海洋，换乘边界不能再按"世界边缘"算，
    /// 必须按各世界自己的陆地边缘算 —— 而且每个世界、每一侧都不同（海洋宽度不一样）。
    /// 没配置的世界退回「边缘带宽度_格」的旧行为。
    /// </summary>
    [JsonPropertyName("陆地边缘")]
    public Dictionary<string, WorldLandEdges> LandEdges { get; set; } = [];

    /// <summary>兼容旧配置。触边换乘不使用提前量。</summary>
    [JsonPropertyName("边缘触发余量_格")]
    public int TriggerMarginTiles { get; set; } = 0;

    [JsonPropertyName("落点内缩_格")]
    public int LandingInsetTiles { get; set; } = 1;

    /// <summary>兼容旧配置。落点按邻图可达边界计算。</summary>
    [JsonPropertyName("切片间距_格")]
    public int SliceDeltaTiles { get; set; }

    [JsonPropertyName("生存模式")]
    public string Mode { get; set; } = "兼容";

    [JsonPropertyName("RPG准入必需")]
    public bool RequireRpgAdmission { get; set; }

    [JsonIgnore] public bool Split => Mode == "分区生存";
    [JsonIgnore] public bool Survival => Split || Mode == "统一生存";

    internal int Index(string name) => WorldChain.FindIndex(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));

    // World sync is opt-in. The named middle world is preferred while active.
    [JsonPropertyName("昼夜天气基准世界")]
    public string ReferenceWorld { get; set; } = "";
    [JsonPropertyName("同步昼夜")]
    public bool SyncClock { get; set; }
    [JsonPropertyName("同步天气")]
    public bool SyncWeather { get; set; }
    [JsonPropertyName("同步击败进度")]
    public bool SyncProgress { get; set; }
    [JsonPropertyName("同步原版困难转化")]
    public bool SyncHardmode { get; set; }

    [JsonIgnore]
    public bool SyncEnabled => SyncClock || SyncWeather || SyncProgress || SyncHardmode;

    // ===== 运维开关 =====

    /// <summary>总开关：关掉后不再触发换乘（已在途的换乘仍会收尾）。</summary>
    [JsonPropertyName("启用")]
    public bool Enabled { get; set; } = true;

    /// <summary>每次换乘输出一条明细日志。</summary>
    [JsonPropertyName("换乘日志")]
    public bool TransferLog { get; set; } = true;

    /// <summary>诊断日志：玩家接近边缘时输出判定依据（默认关，排查时才开）。</summary>
    [JsonPropertyName("诊断日志")]
    public bool DiagnosticLog { get; set; }

    /// <summary>诊断日志的最小输出间隔（毫秒）。</summary>
    [JsonPropertyName("诊断间隔_毫秒")]
    public int DiagnosticIntervalMs { get; set; } = 5000;

    /// <summary>写回配置文件（/stitch on|off 用）。</summary>
    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOptions));

    /// <summary>按世界名取陆地边缘（大小写不敏感）。</summary>
    public WorldLandEdges? Resolve(string worldName)
    {
        foreach (KeyValuePair<string, WorldLandEdges> kv in LandEdges)
        {
            if (string.Equals(kv.Key, worldName, StringComparison.OrdinalIgnoreCase))
            {
                return kv.Value;
            }
        }
        return null;
    }

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static EdgeStitchConfig Load(string path, EdgeStitchConfig? running = null)
    {
        // 插件的配置目录不一定预先存在，先确保建好
        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        EdgeStitchConfig config = new();
        if (File.Exists(path))
        {
            try
            {
                config = JsonSerializer.Deserialize<EdgeStitchConfig>(File.ReadAllText(path), JsonOptions) ?? throw new InvalidDataException("配置不可为空。");
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException("接缝配置解析失败，已保留原文件。", ex);
            }
        }

        if (config.WorldChain == null || config.WorldChain.Any(string.IsNullOrWhiteSpace))
            throw new InvalidDataException("世界链含空名称。");
        if (config.RequireRpgAdmission && !config.Split)
            throw new InvalidDataException("RPG准入必需仅可用于分区生存。");
        if (config.Survival)
        {
            if (!config.Enabled || config.WorldChain.Count != 3 || config.WorldChain.Distinct(StringComparer.OrdinalIgnoreCase).Count() != 3)
                throw new InvalidDataException("生存模式需要启用接缝并指定互不重复的西、中、东三图。");
            config.ReferenceWorld = config.WorldChain[1];
            config.SyncClock = config.SyncWeather = config.SyncProgress = config.SyncHardmode = true;
        }
        else if (config.Mode == "独立世界")
            config.SyncClock = config.SyncWeather = config.SyncProgress = config.SyncHardmode = false;
        else if (config.Mode != "兼容")
            throw new InvalidDataException("生存模式只支持兼容、独立世界、统一生存、分区生存。");
        if (running != null && (running.Mode != config.Mode || running.RequireRpgAdmission != config.RequireRpgAdmission ||
            (running.Survival && !running.WorldChain.SequenceEqual(config.WorldChain, StringComparer.OrdinalIgnoreCase))))
            throw new InvalidDataException("请停服核对地图和进度后再切换生存模式、RPG准入必需或更换世界链。");
        if (config.WorldChain.Count == 0)
        {
            config.WorldChain = ["West", "Dev", "East"];
        }

        File.WriteAllText(path, JsonSerializer.Serialize(config, JsonOptions));
        return config;
    }
}

/// <summary>某个世界两侧的陆地边缘（图格 X）。null 表示该侧没有接缝（整张大地图的外端）。</summary>
public sealed class WorldLandEdges
{
    [JsonPropertyName("西")]
    public int? West { get; set; }

    [JsonPropertyName("东")]
    public int? East { get; set; }
}
