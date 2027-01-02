using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using TShockAPI;
using Terraria;
using TerrariaApi.Server;
using TrProtocol;
using UnifierTSL.Logging;
using UnifierTSL.Plugins;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;
using TShockAPI.Hooks;

namespace AntiCheatingTool;

[PluginMetadata("AntiCheatingTool", "2.1.4.0", "yu", "出生点保护区拓展版")]
public partial class AntiCheatingToolPlugin : TerrariaPlugin, IHotReloadPlugin
{
	private const int MaxPlayers = 256;

	private Config _config = new Config();

	private readonly ViolationTracker _summonViolations = Summons;

	private readonly ViolationTracker _floodViolations = Flood;

	private readonly ZoneTipService _zoneTips = new ZoneTipService(Tips, Initialized);

	private HashSet<int> _projSet = new HashSet<int>();

	private HashSet<int> _npcSet = new HashSet<int>();

	public override string Name => "AntiCheatingTool";

	public override string Author => "yu";

	public override Version Version => new Version(2, 1, 4, 0);

	public override string Description => "出生点保护区拓展版：弹幕/召唤拦截 + 地表防爆 + 防物品洪水 + 多箱保护";

	public Config CurrentConfig => _config;

	public HashSet<int> CurrentProjSet => _projSet;

	public HashSet<int> CurrentNpcSet => _npcSet;

	public ViolationTracker SummonViolations => _summonViolations;

	public ViolationTracker FloodViolations => _floodViolations;

	public AntiCheatingToolPlugin()
		: this(null)
	{
	}

	public AntiCheatingToolPlugin(Main game)
		: base(game)
	{
	}

    public override void Initialize()
    {
        _config = Config.Load();
        WireLocalHandlers();
        LogInfo("已加载 v" + Version + "，" + ProtectionZone.Describe(_config));
    }

    protected override string EffectiveSettings => Newtonsoft.Json.JsonConvert.SerializeObject(_config);
    protected override void LoadCandidate()
    {
        _config = ConfigText.Parse(File.ReadAllText(Config.FilePath))
            ?? throw new InvalidDataException("保护配置无效，保留运行版");
        _config.Normalize();
        WireLocalHandlers();
    }

    // Only this assembly can raise these two compatibility events.
    private void WireLocalHandlers()
    {
        RebuildSets();
        ServerApi.Hooks.NetGetData.Register(this, OnNetGetData);
        CompatGetDataHandlers.ItemDrop += OnItemDrop;
    }

    protected override void Login(PlayerPostLoginEventArgs args) => OnServerJoin(new JoinEventArgs { Who = args.Player.Index });
    protected override void Logout(PlayerLogoutEventArgs args) => OnServerLeave(new LeaveEventArgs { Who = args.Player.Index });
    protected override void Raw(ref ReadonlyEventArgs<ProcessPacketEvent> args) => ServerApi.OnRawPacket(ref args);

	public void Reload()
	{
		Changed();
		_config = Config.Load();
		RebuildSets();
	}

	private void RebuildSets()
	{
		_projSet = new HashSet<int>(_config.NoSummon.Projs ?? Array.Empty<int>());
		_npcSet = new HashSet<int>(_config.NoSummon.SummonNpcs ?? Array.Empty<int>());
	}

	private void OnServerJoin(JoinEventArgs args)
	{
		int who = args.Who;
		if (who >= 0 && who < 256)
		{
			_summonViolations.Reset(who);
			_floodViolations.Reset(who);
			_zoneTips.Reset(who);
		}
	}

	private void OnServerLeave(LeaveEventArgs args)
	{
		int who = args.Who;
		if (who >= 0 && who < 256)
		{
			_summonViolations.Reset(who);
			_floodViolations.Reset(who);
			_zoneTips.Reset(who);
		}
	}

	private void OnNetGetData(GetDataEventArgs args)
	{
		Config config = _config;
		if (args.Msg == null)
		{
			return;
		}
		int whoAmI = args.Msg.whoAmI;
		if (whoAmI < 0 || whoAmI >= TShock.Players.Length)
		{
			return;
		}
		TSPlayer val = TShock.Players[whoAmI];
		if (val == null || string.IsNullOrEmpty(val.Name))
		{
			return;
		}
		if ((int)args.MsgID == 13)
		{
			if (config.Protection.ShowEnterTip || config.Protection.ShowLeaveTip) HandleZoneTip(config, val);
			return;
		}
		if (config.Features.EnableMultiChestProtect && ((int)args.MsgID == 33 || (int)args.MsgID == 31))
		{
			HandleChestProtection(config, args, val);
			if (((HandledEventArgs)args).Handled)
			{
				return;
			}
		}
		if (config.Features.EnableNoSummon && ((int)args.MsgID is 61 or 113) && ProtectionZone.ContainsPlayer(val, config))
		{
			((HandledEventArgs)args).Handled = true;
			Notice(val.GetCurrentServer(), val.Index, "手动召唤");
		}
	}

	private void HandleZoneTip(Config cfg, TSPlayer plr)
	{
		bool inZone = ProtectionZone.ContainsPlayer(plr, cfg);
		if (!_zoneTips.Evaluate(plr.Index, inZone, cfg, out var tipIn))
		{
			return;
		}
		if (tipIn)
		{
			if (cfg.Protection.ShowEnterTip)
			{
				plr.SendInfoMessage(cfg.Protection.EnterTipText);
			}
		}
		else if (cfg.Protection.ShowLeaveTip)
		{
			plr.SendInfoMessage(cfg.Protection.LeaveTipText);
		}
	}

	private static void HandleChestProtection(Config cfg, GetDataEventArgs args, TSPlayer plr)
	{
		// 31 的预检查可能已经写入 ActiveChest，但箱子被占用、请求取消或
		// 切图后，原版玩家并未打开它。负数代表关闭或个人仓库。
		var player = plr.TPlayer;
		if (player == null)
		{
			args.Handled = true;
			return;
		}
		int current = player.chest;
		plr.ActiveChest = current;
		int limit = cfg.MultiChestProtect.MaxOpenChests;
		if ((int)args.MsgID == 33)
		{
			var bytes = args.Msg.readBuffer;
			if (args.Length < 2 || args.Index < 0 || args.Index > bytes.Length - 2)
			{
				args.Handled = true;
				return;
			}
			short requested = BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(args.Index));
			// 关箱、个人仓库和当前箱子的同步仍交给原有权限及改名检查。
			if (requested is >= -5 and <= -1 || requested == current || limit > 1)
				return;
		}
		else if (limit > 1 || (limit == 1 && current < 0))
		{
			return;
		}

		// 拒绝第二个箱子时同步关掉原箱，避免服务端一直占用、客户端却已关闭。
		args.Handled = true;
		if (current >= 0)
		{
			player.chest = -1;
			plr.ActiveChest = -1;
			if (plr.Index >= 0)
				plr.GetCurrentServer()?.NetMessage.TrySendData(80, -1, plr.Index, null, plr.Index, -1);
		}
		plr.SendData((MessageID)33, "", -1);
	}

	private void OnItemDrop(object sender, ItemDropEventArgs e)
	{
		Config config = _config;
		if (!config.Features.EnableAntiItemFlood)
		{
			return;
		}
		TSPlayer player = e.Player;
		if (player != null && !string.IsNullOrEmpty(player.Name))
		{
			Vector2 position = e.Position;
			Player tPlayer = player.TPlayer;
			if (FloodCheck.ShouldFlag(config, e.ID, position, ((Entity)tPlayer).Center, ((Entity)tPlayer).velocity))
			{
				LogWarn($"玩家{player.Name}疑似使用物品洪水攻击,物品为{e.Type},坐标{position}");
				AddViolation(_floodViolations, config.AntiItemFlood.Rule, config.AntiItemFlood.KickTip, player.Index);
				((HandledEventArgs)e).Handled = true;
			}
		}
	}

	protected override void OnAcCommand(CommandArgs args)
	{
		TSPlayer player = args.Player;
		List<string> parameters = args.Parameters;
		if (parameters.Count == 0)
		{
			ShowHelp(player);
			return;
		}
		switch (parameters[0].ToLowerInvariant())
		{
		case "help":
			ShowHelp(player);
			break;
		case "reload":
			Reload();
			player.SendSuccessMessage("AntiCheatingTool 配置已重载。" + ProtectionZone.Describe(_config, player));
			break;
		case "status":
			ShowStatus(player);
			break;
		case "toggle":
			ToggleFeature(player, (parameters.Count > 1) ? parameters[1].ToLowerInvariant() : "");
			break;
		case "zone":
			ZoneCommand(player, parameters);
			break;
		default:
			ShowHelp(player);
			break;
		}
	}

	private static void ShowHelp(TSPlayer p)
	{
		p.SendInfoMessage("==== AntiCheatingTool（出生点保护区） ====");
		p.SendInfoMessage("/ac status —— 看三项开关 + 保护区参数");
		p.SendInfoMessage("/ac reload —— 重载中文配置");
		p.SendInfoMessage("/ac toggle nosummon|antiflood|multichest —— 开关对应功能");
		p.SendInfoMessage("/ac zone test —— 看自己是否在保护区内");
		p.SendInfoMessage("/ac zone radius <格> —— 热改地上和地下半径");
		p.SendInfoMessage("/ac zone depth <格> —— 热改地下深度");
		p.SendInfoMessage("/ac zone sky on|off —— 出生点上空是否全保护");
	}

	private void ShowStatus(TSPlayer p)
	{
		Config config = _config;
		p.SendInfoMessage("==== AntiCheatingTool 状态 ====");
		p.SendInfoMessage("手动召唤拦截: " + OnOff(config.Features.EnableNoSummon) + " | 防物品洪水: " + OnOff(config.Features.EnableAntiItemFlood) + " | 多箱保护: " + OnOff(config.Features.EnableMultiChestProtect));
		p.SendInfoMessage("保护区: " + ProtectionZone.Describe(config, p));
		p.SendInfoMessage("地形防爆: " + OnOff(config.BombHandling.Enabled) + " | 召唤物拦截表: " + _npcSet.Count + " 个");
		p.SendInfoMessage("普通保护误触不踢出 | 物品洪水 " + (config.AntiItemFlood.Rule.Enabled ? (config.AntiItemFlood.Rule.WindowSeconds + "秒内" + config.AntiItemFlood.Rule.Threshold + "次") : "关闭"));
	}

	private void ToggleFeature(TSPlayer p, string name)
	{
		Config config = _config;
		string text;
		switch (name)
		{
		case "nosummon":
			config.Features.EnableNoSummon = !config.Features.EnableNoSummon;
			text = "弹幕召唤拦截";
			break;
		case "antiflood":
			config.Features.EnableAntiItemFlood = !config.Features.EnableAntiItemFlood;
			text = "防物品洪水";
			break;
		case "multichest":
			config.Features.EnableMultiChestProtect = !config.Features.EnableMultiChestProtect;
			text = "多箱保护";
			break;
		default:
			p.SendErrorMessage("用法: /ac toggle nosummon|antiflood|multichest");
			return;
		}
		bool flag;
		if (name == "nosummon")
		{
			flag = config.Features.EnableNoSummon;
		}
		else
		{
			flag = ((name == "antiflood") ? config.Features.EnableAntiItemFlood : config.Features.EnableMultiChestProtect);
		}
		Changed(); config.Save();
		p.SendSuccessMessage(text + " 已" + (flag ? "开启" : "关闭") + "，并写回配置文件。");
	}

	private void ZoneCommand(TSPlayer p, List<string> parms)
	{
		Config config = _config;
		if (parms.Count < 2)
		{
			p.SendErrorMessage("用法: /ac zone test|radius <格>|depth <格>|sky on|off");
			return;
		}
		string text = parms[1].ToLowerInvariant();
		switch (text)
		{
		case "test":
		{
			bool flag = ProtectionZone.ContainsPlayer(p, config);
			_003C_003Ey__InlineArray4<object> buffer = default;
			buffer[0] = p.TileX;
			buffer[1] = p.TileY;
			buffer[2] = (flag ? "在保护区内" : "在保护区外");
			buffer[3] = ProtectionZone.Describe(config, p);
			p.SendInfoMessage(string.Format("你当前在 ({0},{1})，{2}。{3}", (ReadOnlySpan<object?>)buffer));
			break;
		}
		case "sky":
			if (parms.Count < 3)
			{
				p.SendErrorMessage("用法: /ac zone sky on|off");
				break;
			}
			config.Protection.SkyToSurface = parms[2].ToLowerInvariant() == "on";
			Changed(); config.Save();
			p.SendSuccessMessage("出生点上空全保护: " + OnOff(config.Protection.SkyToSurface));
			break;
		case "radius":
		case "depth":
		{
			if (parms.Count < 3)
			{
				p.SendErrorMessage("用法: /ac zone " + text + " <格>");
				break;
			}
			if (!int.TryParse(parms[2], out var result) || result < 0)
			{
				p.SendErrorMessage("请输入 0 或正整数（单位：格）");
				break;
			}
			if (text == "radius")
			{
				config.Protection.SpawnXRadius = result;
				config.Protection.UndergroundXRadius = result;
			}
			else
			{
				config.Protection.UndergroundDepth = result;
			}
			Changed(); config.Save();
			p.SendSuccessMessage("已更新: " + ProtectionZone.Describe(config, p));
			break;
		}
		default:
			p.SendErrorMessage("用法: /ac zone test|radius <格>|depth <格>|sky on|off");
			break;
		}
	}

	private void AddViolation(ViolationTracker tracker, ViolationRule rule, string kickTip, int index)
	{
		if (!rule.Enabled)
		{
			return;
		}
		int num = tracker.Add(index, rule.WindowSeconds);
		if (num < rule.Threshold)
		{
			return;
		}
		tracker.Reset(index);
		if (index < 0 || index >= TShock.Players.Length)
		{
			return;
		}
		TSPlayer val = TShock.Players[index];
		if (val == null || string.IsNullOrEmpty(val.Name))
		{
			return;
		}
		try
		{
			val.Kick(val.Name + kickTip + ",已踢出", true, false, (string)null, false);
			_003C_003Ey__InlineArray4<object> buffer = default;
			buffer[0] = val.Name;
			buffer[1] = kickTip;
			buffer[2] = rule.WindowSeconds;
			buffer[3] = num;
			LogWarn(string.Format("{0} {1}（{2}秒内 {3} 次），已踢出", (ReadOnlySpan<object?>)buffer));
		}
		catch (Exception ex)
		{
			LogWarn("踢人失败: " + ex.Message);
		}
	}

	private static string OnOff(bool b)
	{
		if (!b)
		{
			return "关";
		}
		return "开";
	}

	private static void LogInfo(string msg)
	{
		try
		{
			if (TShock.Log != null)
			{
				LoggerExt.Info<RoleLogger>(TShock.Log, "[AntiCheatingTool] " + msg, (string)null, (Exception)null, 0, "AntiCheatingToolPlugin.cs", "LogInfo", 529);
			}
		}
		catch
		{
		}
	}

	private static void LogWarn(string msg)
	{
		try
		{
			if (TShock.Log != null)
			{
				LoggerExt.Warning<RoleLogger>(TShock.Log, "[AntiCheatingTool] " + msg, (string)null, (Exception)null, 0, "AntiCheatingToolPlugin.cs", "LogWarn", 543);
			}
		}
		catch
		{
		}
	}
}
