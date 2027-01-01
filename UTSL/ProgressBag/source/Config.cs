using LazyAPI.Attributes;
using LazyAPI.ConfigFiles;
using LazyAPI.Utility;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnifierTSL.Plugins;

namespace ProgressBag;

[JsonConverter(typeof(AwardConverter))]
public class Award
{
    public int netID = 22;

    public int prefix = 0;

    public int stack = 99;
}

internal sealed class AwardConverter : JsonConverter<Award>
{
    private static string Label(string field) => ChineseJson.FieldName("progressbag", field, write: true);

    public override Award ReadJson(JsonReader reader, Type objectType, Award? existingValue,
        bool hasExistingValue, JsonSerializer serializer)
    {
        var path = string.IsNullOrEmpty(reader.Path) ? "礼包奖励" : reader.Path;
        JObject obj;
        try
        {
            obj = JObject.Load(reader, new JsonLoadSettings {
                DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error
            });
        }
        catch (JsonException error)
        {
            throw new InvalidDataException($"{path} 奖励格式错误或字段重复，位置 {reader.Path}。", error);
        }

        // 物品、数量必填。旧配置可省略前缀，仍表示无前缀，拼错的字段必须拒绝。
        var fields = new Dictionary<string, int>(3, StringComparer.Ordinal);
        foreach (var property in obj.Properties())
        {
            var key = ChineseJson.FieldName("progressbag", property.Name, write: false);
            if (key is not (nameof(Award.netID) or nameof(Award.stack) or nameof(Award.prefix)))
                throw new InvalidDataException($"{path} 无法识别的奖励字段 {property.Name}。");
            if (property.Value.Type != JTokenType.Integer || !int.TryParse(property.Value.ToString(), out int value))
                throw new InvalidDataException($"{path} 的{Label(key)}必须是有效整数。");
            if (!fields.TryAdd(key, value))
                throw new InvalidDataException($"{path} 的{Label(key)}重复。");
        }

        int Number(string field, int min, int max = int.MaxValue)
        {
            if (!fields.TryGetValue(field, out int value))
                throw new InvalidDataException($"{path} 缺少{Label(field)}。");
            if (value < min || value > max)
                throw new InvalidDataException($"{path} 的{Label(field)}超出范围。");
            return value;
        }
        return new Award {
            netID = Number(nameof(Award.netID), 1),
            stack = Number(nameof(Award.stack), 1),
            prefix = fields.ContainsKey(nameof(Award.prefix)) ? Number(nameof(Award.prefix), 0, byte.MaxValue) : 0
        };
    }

    public override void WriteJson(JsonWriter writer, Award? item, JsonSerializer serializer)
    {
        if (item == null) { writer.WriteNull(); return; }
        writer.WriteStartObject();
        writer.WritePropertyName(Label(nameof(Award.netID))); writer.WriteValue(item.netID);
        writer.WritePropertyName(Label(nameof(Award.prefix))); writer.WriteValue(item.prefix);
        writer.WritePropertyName(Label(nameof(Award.stack))); writer.WriteValue(item.stack);
        writer.WriteEndObject();
    }
}

public class Bag
{
    [LocalizedPropertyName(CultureType.Chinese, "礼包名称")]
    [LocalizedPropertyName(CultureType.English, "Name")]
    public string Name { get; set; } = "新手礼包";

    [LocalizedPropertyName(CultureType.Chinese, "进度限制")]
    [LocalizedPropertyName(CultureType.English, "ProgressLimit")]
    public List<string> Limit { get; set; } = new();

    [LocalizedPropertyName(CultureType.Chinese, "礼包奖励")]
    [LocalizedPropertyName(CultureType.English, "Award")]
    public List<Award> Award { get; set; } = new();

    [LocalizedPropertyName(CultureType.Chinese, "执行命令")]
    [LocalizedPropertyName(CultureType.English, "Commands")]
    public List<string> Command { get; set; } = new();

    [LocalizedPropertyName(CultureType.Chinese, "已领取玩家")]
    [LocalizedPropertyName(CultureType.English, "ReceivePlayers")]
    public List<string> Receive { get; set; } = new();

    [LocalizedPropertyName(CultureType.Chinese, "可领取组")]
    [LocalizedPropertyName(CultureType.English, "Groups")]
    public List<string> Group { get; set; } = new();
}

[Config]
public class Config : JsonConfigBase<Config>
{
    [LocalizedPropertyName(CultureType.Chinese, "礼包")]
    [LocalizedPropertyName(CultureType.English, "Bags")]
    public List<Bag> Bag = new();

    protected override void SetDefault()
    {
        foreach (var (name, _) in GameProgress.DefaultProgressNames)
        {
            Bag bag = new();
            bag.Limit.Add(name);
            bag.Name = name + "礼包";
            bag.Award.Add(new Award());
            this.Bag.Add(bag);
        }
    }

    internal static bool TryClaim(Bag bag, string name)
    {
        // All world dispatchers share this file. Reserve once before invoking any external command.
        lock (Gate)
        {
            if (!Instance.Bag.Contains(bag) || bag.Receive.Contains(name)) return false;
            bag.Receive.Add(name);
            try { Save(); }
            catch
            {
                bag.Receive.Remove(name);
                throw;
            }
            return true;
        }
    }

    public void Reset()
    {
        lock (Gate)
        {
            foreach (var bag in Instance.Bag) bag.Receive.Clear();
            Save();
        }
    }
}
