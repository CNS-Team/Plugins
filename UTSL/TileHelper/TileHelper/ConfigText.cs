#nullable disable warnings
using System;
using System.Collections.Generic;
using System.Text;
using Newtonsoft.Json.Linq;

namespace TileHelper;

public static class ConfigText
{
	private static readonly Dictionary<string, string> Cn = new Dictionary<string, string>
	{
		["Version"] = "配置版本",
		["Enable"] = "启用插件",
		["BuildingFolder"] = "建筑目录",
		["ProtectSec3Regions"] = "保护建筑区域",
		["GlobalOffset"] = "全局偏移",
		["AutoBuild"] = "自动贴建筑",
		["WorldAutoBuilds"] = "分世界自动建筑",
		["WorldName"] = "世界名",
		["SwitchCommands"] = "拉杆开关",
		["RegionTriggers"] = "区域触发",
		["X"] = "X坐标",
		["Y"] = "Y坐标",
		["Enabled"] = "启用",
		["Trigger"] = "触发时机",
		["SchematicPath"] = "建筑文件",
		["Anchor"] = "锚点",
		["FixedX"] = "固定X坐标",
		["FixedY"] = "固定Y坐标",
		["OffsetX"] = "偏移X",
		["OffsetY"] = "偏移Y",
		["Overwrite"] = "覆盖原有地形",
		["IdempotentCheck"] = "幂等检查",
		["MarkerTileType"] = "标记方块类型",
		["AlignGround"] = "对齐地面",
		["SaveAfterPaste"] = "贴完立即保存",
		["Name"] = "名字",
		["CooldownSeconds"] = "冷却秒数",
		["CooldownScope"] = "冷却范围",
		["Permission"] = "权限",
		["IgnorePerms"] = "无视权限执行",
		["Commands"] = "指令列表",
		["Feedback"] = "提示文字",
		["XMin"] = "最小X",
		["XMax"] = "最大X",
		["YMin"] = "最小Y",
		["YMax"] = "最大Y",
		["WaitSeconds"] = "站定秒数",
		["EnterCommands"] = "进入指令",
		["Text"] = "指令",
		["Group"] = "限定组"
	};

	private static readonly Dictionary<string, string> En = BuildReverse();

	private static readonly Dictionary<string, Dictionary<string, string>> ValueCnToEn = new Dictionary<string, Dictionary<string, string>>
	{
		["Anchor"] = new Dictionary<string, string>
		{
			["出生点"] = "Spawn",
			["固定点"] = "Fixed"
		},
		["CooldownScope"] = new Dictionary<string, string>
		{
			["每人"] = "Player",
			["全服"] = "Global"
		},
		["Trigger"] = new Dictionary<string, string>
		{
			["换图时"] = "OnWorldLoad",
			["服务器启动时"] = "OnServerStart",
			["只能手动"] = "ManualOnly"
		}
	};

	public static string LastError { get; private set; } = "";

	private static Dictionary<string, string> BuildReverse()
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>();
		foreach (KeyValuePair<string, string> item in Cn)
		{
			dictionary[item.Value] = item.Key;
		}
		return dictionary;
	}

	public static Config? Parse(string json)
	{
		try
		{
			LastError = "";
			return Translate(JToken.Parse(json)).ToObject<Config>();
		}
		catch (Exception ex)
		{
			LastError = ex.GetType().Name + ": " + ex.Message;
			return null;
		}
	}

	private static JToken Translate(JToken token)
	{
		//IL_000d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0013: Expected Obj, but got Unknown
		//IL_00e0: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e7: Expected Obj, but got Unknown
		//IL_006b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0071: Invalid comparison between Unknown and I4
		//IL_00ac: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b3: Expected Obj, but got Unknown
		JObject val = (JObject)(object)((token is JObject) ? token : null);
		if (val != null)
		{
			JObject val2 = new JObject();
			{
				foreach (JProperty item in val.Properties())
				{
					string text = (En.TryGetValue(item.Name, out string value) ? value : item.Name);
					JToken val3 = Translate(item.Value);
					JValue val4 = (JValue)(object)((val3 is JValue) ? val3 : null);
					if (val4 != null && (int)((JToken)val4).Type == 8 && ValueCnToEn.TryGetValue(text, out Dictionary<string, string> value2) && value2.TryGetValue(val4.Value?.ToString() ?? "", out var value3))
					{
						val3 = (JToken)new JValue(value3);
					}
					val2[text] = val3;
				}
				return (JToken)(object)val2;
			}
		}
		JArray val5 = (JArray)(object)((token is JArray) ? token : null);
		if (val5 != null)
		{
			JArray val6 = new JArray();
			{
				foreach (JToken item2 in val5)
				{
					val6.Add(Translate(item2));
				}
				return (JToken)(object)val6;
			}
		}
		return token.DeepClone();
	}

	public static string BuildTemplate(Config c)
	{
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.AppendLine("{");
		stringBuilder.AppendLine("  // ==================== 基础 ====================");
		stringBuilder.AppendLine("  \"配置版本\": " + c.Version + ",");
		stringBuilder.AppendLine("  // 插件总开关。false = 拉杆开关和区域触发全部不响应（/th 指令仍然可用）");
		stringBuilder.AppendLine("  \"启用插件\": " + Bool(c.Enable) + ",");
		stringBuilder.AppendLine("  // WorldEdit .dat 建筑文件目录（相对服务端根目录，跟原版一致）");
		stringBuilder.AppendLine("  \"建筑目录\": " + Q(c.BuildingFolder) + ",");
		stringBuilder.AppendLine("  // true = TShock 区域名与 建筑目录\\schematic-区域名.dat 同名时，玩家对该区域的改动会被整块复原");
		stringBuilder.AppendLine("  \"保护建筑区域\": " + Bool(c.ProtectSec3Regions) + ",");
		stringBuilder.AppendLine("  // 全局微调偏移：最终世界坐标 = 配置里的相对值 + 落点原点 + 全局偏移");
		stringBuilder.AppendLine("  // 可以用 /th offset set <x> <y> 在运行时改（改完会立刻重建拉杆表和区域表）");
		stringBuilder.AppendLine("  \"全局偏移\": { \"X坐标\": " + c.GlobalOffset.X + ", \"Y坐标\": " + c.GlobalOffset.Y + " },");
		stringBuilder.AppendLine();
		stringBuilder.AppendLine("  // ==================== 换图/重置后自动贴建筑 ====================");
		stringBuilder.AppendLine("  \"自动贴建筑\": {");
		stringBuilder.AppendLine("    // 关掉就完全不动世界（/th build 仍可手动贴一次）");
		stringBuilder.AppendLine("    \"启用\": " + Bool(c.AutoBuild.Enabled) + ",");
		stringBuilder.AppendLine("    // 多世界进程必须填写目标世界名；留空时仅单世界进程可用，禁止用“第一个有人世界”猜测");
		stringBuilder.AppendLine("    \"世界名\": " + Q(c.AutoBuild.WorldName) + ",");
		stringBuilder.AppendLine("    // 贴哪个 WorldEdit .dat（相对上面的\"建筑目录\"，也可以写绝对路径）");
		stringBuilder.AppendLine("    \"建筑文件\": " + Q(c.AutoBuild.SchematicPath) + ",");
		stringBuilder.AppendLine("    // 触发时机：目前只有\"换图时\"这一种行为，其它写法等价");
		stringBuilder.AppendLine("    \"触发时机\": " + Q(CnValue("Trigger", c.AutoBuild.Trigger)) + ",");
		stringBuilder.AppendLine("    // 锚点：出生点 = 拿世界出生点当基准；固定点 = 拿下面两个固定坐标当基准");
		stringBuilder.AppendLine("    \"锚点\": " + Q(CnValue("Anchor", c.AutoBuild.Anchor)) + ",");
		stringBuilder.AppendLine("    \"固定X坐标\": " + c.AutoBuild.FixedX + ",");
		stringBuilder.AppendLine("    \"固定Y坐标\": " + c.AutoBuild.FixedY + ",");
		stringBuilder.AppendLine("    // 落点原点 = 锚点 + 偏移X/偏移Y  （拉杆和区域坐标都从这个原点算）");
		stringBuilder.AppendLine("    \"偏移X\": " + c.AutoBuild.OffsetX + ",");
		stringBuilder.AppendLine("    \"偏移Y\": " + c.AutoBuild.OffsetY + ",");
		stringBuilder.AppendLine("    // true = 覆盖该位置原有地形；false = 只贴空白格");
		stringBuilder.AppendLine("    \"覆盖原有地形\": " + Bool(c.AutoBuild.Overwrite) + ",");
		stringBuilder.AppendLine("    // true = 贴之前先看落点那格是不是\"标记方块类型\"，是就跳过（防重复贴）");
		stringBuilder.AppendLine("    \"幂等检查\": " + Bool(c.AutoBuild.IdempotentCheck) + ",");
		stringBuilder.AppendLine("    // 建议改成你建筑左上角那格的瓦片ID（默认 4 = 火把）");
		stringBuilder.AppendLine("    \"标记方块类型\": " + c.AutoBuild.MarkerTileType + ",");
		stringBuilder.AppendLine("    \"对齐地面\": " + Bool(c.AutoBuild.AlignGround) + ",");
		stringBuilder.AppendLine("    \"贴完立即保存\": " + Bool(c.AutoBuild.SaveAfterPaste));
		stringBuilder.AppendLine("  },");
		stringBuilder.AppendLine();
		stringBuilder.AppendLine("  // ==================== 分世界自动建筑（优先级高于上面的旧版单规则） ====================");
		if (c.WorldAutoBuilds == null || c.WorldAutoBuilds.Count == 0)
		{
			stringBuilder.AppendLine("  \"分世界自动建筑\": [],");
			stringBuilder.AppendLine("  // 多世界示例: [ { \"世界名\": \"泰拉大陆\", \"启用\": true, \"建筑文件\": \"schematic-出生点.dat\",");
			stringBuilder.AppendLine("  //   \"锚点\": \"出生点\", \"偏移X\": -18, \"偏移Y\": -18, \"覆盖原有地形\": true, \"幂等检查\": true, \"标记方块类型\": 4 } ]");
		}
		else
		{
			stringBuilder.AppendLine("  \"分世界自动建筑\": [");
			for (int w = 0; w < c.WorldAutoBuilds.Count; w++)
			{
				AutoBuildConfig rule = c.WorldAutoBuilds[w];
				stringBuilder.AppendLine("    {");
				stringBuilder.AppendLine("      \"世界名\": " + Q(rule.WorldName) + ",");
				stringBuilder.AppendLine("      \"启用\": " + Bool(rule.Enabled) + ",");
				stringBuilder.AppendLine("      \"建筑文件\": " + Q(rule.SchematicPath) + ",");
				stringBuilder.AppendLine("      \"触发时机\": " + Q(CnValue("Trigger", rule.Trigger)) + ",");
				stringBuilder.AppendLine("      \"锚点\": " + Q(CnValue("Anchor", rule.Anchor)) + ",");
				stringBuilder.AppendLine("      \"固定X坐标\": " + rule.FixedX + ",");
				stringBuilder.AppendLine("      \"固定Y坐标\": " + rule.FixedY + ",");
				stringBuilder.AppendLine("      \"偏移X\": " + rule.OffsetX + ",");
				stringBuilder.AppendLine("      \"偏移Y\": " + rule.OffsetY + ",");
				stringBuilder.AppendLine("      \"覆盖原有地形\": " + Bool(rule.Overwrite) + ",");
				stringBuilder.AppendLine("      \"幂等检查\": " + Bool(rule.IdempotentCheck) + ",");
				stringBuilder.AppendLine("      \"标记方块类型\": " + rule.MarkerTileType + ",");
				stringBuilder.AppendLine("      \"对齐地面\": " + Bool(rule.AlignGround) + ",");
		stringBuilder.AppendLine("      \"贴完立即保存\": " + Bool(rule.SaveAfterPaste));
				stringBuilder.Append("    }");
				stringBuilder.AppendLine(w < c.WorldAutoBuilds.Count - 1 ? "," : "");
			}
			stringBuilder.AppendLine("  ],");
		}
		stringBuilder.AppendLine();
		stringBuilder.AppendLine("  // ==================== 拉杆开关 ====================");
		stringBuilder.AppendLine("  // 坐标全部【相对落点原点】。拉杆是 2x2，请填拉杆【右下角那一格】的坐标");
		if (c.SwitchCommands.Count == 0)
		{
			stringBuilder.AppendLine("  \"拉杆开关\": [],");
			stringBuilder.AppendLine("  // 目前没有配置拉杆。加一条的写法（把上面 [] 换成下面这段）：");
			stringBuilder.AppendLine("  // [ { \"名字\": \"夜景开关\", \"X坐标\": 100, \"Y坐标\": 20, \"冷却秒数\": 30, \"冷却范围\": \"每人\",");
			stringBuilder.AppendLine("  //     \"权限\": \"\", \"无视权限执行\": false, \"指令列表\": [ \"/time set night\" ], \"提示文字\": \"已切换成夜晚\" } ]");
		}
		else
		{
			stringBuilder.AppendLine("  \"拉杆开关\": [");
			for (int i = 0; i < c.SwitchCommands.Count; i++)
			{
				SwitchCommandConfig switchCommandConfig = c.SwitchCommands[i];
				stringBuilder.AppendLine("    {");
				stringBuilder.AppendLine("      \"名字\": " + Q(switchCommandConfig.Name) + ",");
				stringBuilder.AppendLine("      \"X坐标\": " + switchCommandConfig.X + ",");
				stringBuilder.AppendLine("      \"Y坐标\": " + switchCommandConfig.Y + ",");
				stringBuilder.AppendLine("      \"冷却秒数\": " + switchCommandConfig.CooldownSeconds + ",");
				stringBuilder.AppendLine("      // 每人 = 每个玩家各自冷却；全服 = 全服共用一个冷却");
				stringBuilder.AppendLine("      \"冷却范围\": " + Q(CnValue("CooldownScope", switchCommandConfig.CooldownScope)) + ",");
				stringBuilder.AppendLine("      // 留空 = 谁都能扳；填权限名 = 玩家要有该权限才能扳这个拉杆");
				stringBuilder.AppendLine("      \"权限\": " + Q(switchCommandConfig.Permission) + ",");
				stringBuilder.AppendLine("      // 兼容旧配置。UTSL 始终按玩家真实权限执行。");
				stringBuilder.AppendLine("      \"无视权限执行\": " + Bool(switchCommandConfig.IgnorePerms) + ",");
				stringBuilder.AppendLine("      // 带不带 \"/\" 都行，插件会自动补；支持 %player%(玩家名) %world%(世界名)");
				stringBuilder.AppendLine("      \"指令列表\": " + StrArray(switchCommandConfig.Commands) + ",");
				stringBuilder.AppendLine("      \"提示文字\": " + Q(switchCommandConfig.Feedback));
				stringBuilder.Append("    }");
				stringBuilder.AppendLine((i < c.SwitchCommands.Count - 1) ? "," : "");
			}
			stringBuilder.AppendLine("  ],");
		}
		stringBuilder.AppendLine();
		stringBuilder.AppendLine("  // ==================== 区域站定触发 ====================");
		stringBuilder.AppendLine("  // 四边界全部【相对落点原点】，闭区间（往左/往上就是负值）。站够\"站定秒数\"才触发");
		if (c.RegionTriggers.Count == 0)
		{
			stringBuilder.AppendLine("  \"区域触发\": []");
			stringBuilder.AppendLine("  // 目前没有配置区域。加一条的写法（把上面 [] 换成下面这段）：");
			stringBuilder.AppendLine("  // [ { \"名字\": \"门口提示\", \"最小X\": -6, \"最大X\": 6, \"最小Y\": -4, \"最大Y\": 4, \"站定秒数\": 2, \"冷却秒数\": 60,");
			stringBuilder.AppendLine("  //     \"进入指令\": [ { \"指令\": \"broadcast %player% 来到了大厅\", \"权限\": \"\", \"限定组\": \"\" } ] } ]");
		}
		else
		{
			stringBuilder.AppendLine("  \"区域触发\": [");
			for (int j = 0; j < c.RegionTriggers.Count; j++)
			{
				RegionTriggerConfig regionTriggerConfig = c.RegionTriggers[j];
				stringBuilder.AppendLine("    {");
				stringBuilder.AppendLine("      \"名字\": " + Q(regionTriggerConfig.Name) + ",");
				if (!string.IsNullOrWhiteSpace(regionTriggerConfig.WorldName))
					stringBuilder.AppendLine("      \"世界名\": " + Q(regionTriggerConfig.WorldName) + ",");
				stringBuilder.AppendLine("      \"最小X\": " + regionTriggerConfig.XMin + ",");
				stringBuilder.AppendLine("      \"最大X\": " + regionTriggerConfig.XMax + ",");
				stringBuilder.AppendLine("      \"最小Y\": " + regionTriggerConfig.YMin + ",");
				stringBuilder.AppendLine("      \"最大Y\": " + regionTriggerConfig.YMax + ",");
				stringBuilder.AppendLine("      // 站在里面满多少秒才触发（0 = 进去立刻触发）");
				stringBuilder.AppendLine("      \"站定秒数\": " + regionTriggerConfig.WaitSeconds + ",");
				stringBuilder.AppendLine("      \"冷却秒数\": " + regionTriggerConfig.CooldownSeconds + ",");
				stringBuilder.AppendLine("      // 权限 = 执行这一条之前临时授予的权限；限定组 = 只对该组及其子组生效（留空 = 所有人）");
				if (regionTriggerConfig.EnterCommands.Count == 0)
				{
					stringBuilder.AppendLine("      \"进入指令\": []");
				}
				else
				{
					stringBuilder.AppendLine("      \"进入指令\": [");
					for (int k = 0; k < regionTriggerConfig.EnterCommands.Count; k++)
					{
						StandCommand standCommand = regionTriggerConfig.EnterCommands[k];
						stringBuilder.Append("        { \"指令\": " + Q(standCommand.Text) + ", \"权限\": " + Q(standCommand.Permission) + ", \"限定组\": " + Q(standCommand.Group) + " }");
						stringBuilder.AppendLine((k < regionTriggerConfig.EnterCommands.Count - 1) ? "," : "");
					}
					stringBuilder.AppendLine("      ]");
				}
				stringBuilder.Append("    }");
				stringBuilder.AppendLine((j < c.RegionTriggers.Count - 1) ? "," : "");
			}
			stringBuilder.AppendLine("  ]");
		}
		stringBuilder.AppendLine("}");
		return stringBuilder.ToString();
	}

	public static string ExampleTemplate()
	{
		return BuildTemplate(Sample());
	}

	private static Config Sample()
	{
		return new Config
		{
			AutoBuild =
			{
				SchematicPath = "schematic-spawn_hub.dat",
				Anchor = "Spawn",
				OffsetX = 100,
				OffsetY = 20
			},
			SwitchCommands =
			{
				new SwitchCommandConfig
				{
					Name = "大厅传送",
					X = 12,
					Y = 5,
					CooldownSeconds = 10,
					CooldownScope = "Player",
					IgnorePerms = true,
					Commands = new List<string> { "/warp hub" },
					Feedback = "已传送到大厅"
				}
			},
			RegionTriggers =
			{
				new RegionTriggerConfig
				{
					Name = "门口提示",
					XMin = -6,
					XMax = 6,
					YMin = -4,
					YMax = 4,
					WaitSeconds = 2,
					CooldownSeconds = 60,
					EnterCommands = new List<StandCommand>
					{
						new StandCommand
						{
							Text = "broadcast %player% 来到了大厅"
						}
					}
				}
			}
		};
	}

	private static string Bool(bool b)
	{
		if (!b)
		{
			return "false";
		}
		return "true";
	}

	private static string CnValue(string key, string internalValue)
	{
		if (ValueCnToEn.TryGetValue(key, out Dictionary<string, string> value))
		{
			foreach (KeyValuePair<string, string> item in value)
			{
				if (string.Equals(item.Value, internalValue, StringComparison.OrdinalIgnoreCase))
				{
					return item.Key;
				}
			}
		}
		return internalValue;
	}

	private static string StrArray(List<string> values)
	{
		if (values == null || values.Count == 0)
		{
			return "[]";
		}
		StringBuilder stringBuilder = new StringBuilder("[ ");
		for (int i = 0; i < values.Count; i++)
		{
			if (i > 0)
			{
				stringBuilder.Append(", ");
			}
			stringBuilder.Append(Q(values[i]));
		}
		stringBuilder.Append(" ]");
		return stringBuilder.ToString();
	}

	private static string Q(string? s)
	{
		if (s == null)
		{
			return "\"\"";
		}
		StringBuilder stringBuilder = new StringBuilder("\"");
		foreach (char c in s)
		{
			switch (c)
			{
			case '"':
				stringBuilder.Append("\\\"");
				continue;
			case '\\':
				stringBuilder.Append("\\\\");
				continue;
			case '\n':
				stringBuilder.Append("\\n");
				continue;
			case '\r':
				stringBuilder.Append("\\r");
				continue;
			case '\t':
				stringBuilder.Append("\\t");
				continue;
			}
			if (c < ' ')
			{
				StringBuilder stringBuilder2 = stringBuilder.Append("\\u");
				int num = c;
				stringBuilder2.Append(num.ToString("x4"));
			}
			else
			{
				stringBuilder.Append(c);
			}
		}
		stringBuilder.Append("\"");
		return stringBuilder.ToString();
	}
}
