using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Rests;
using TShockAPI;
using UnifierTSL;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;
using UnifierTSL.PluginService;
using UnifierTSL.Plugins;
using UnifierTSL.Servers;

namespace WorldSwitchRouter;

[PluginMetadata("WorldSwitchRouter", "0.4.4", "15-UTSL", "默认落地世界 + 代理链路下的断开重连式世界切换（方案B-2 · 14 契约）")]
public sealed partial class WorldSwitchRouterPlugin : LazyAPI.RouterDispatch, IHotReloadPlugin
{
	internal sealed record Pending(string WorldName, DateTime ExpireUtc);

	internal sealed class Settings
	{
		[JsonPropertyName("启用")]
		public bool Enabled { get; set; } = true;

		[JsonPropertyName("默认世界")]
		public string DefaultWorld { get; set; } = "流光城";

		[JsonPropertyName("切换模式")]
		public string SwitchMode { get; set; } = "signal-only";

		[JsonPropertyName("代理链路改用断开重连")]
		public bool? RedirectOnProxyLink { get; set; }

		[JsonPropertyName("仅对回环IP生效")]
		public bool LoopbackOnly { get; set; } = true;

		[JsonPropertyName("发世界切换帧")]
		public bool SendWorldSwitchFrame { get; set; } = true;

		[JsonPropertyName("断开前等待毫秒")]
		public int WaitBeforeDisconnectMs { get; set; } = 400;

		[JsonPropertyName("切换提示")]
		public string SwitchMessage { get; set; } = "正在切换到「{世界}」，请稍候…";

		[JsonPropertyName("待定目标有效期秒")]
		public int PendingTtlSeconds { get; set; } = 120;

		[JsonPropertyName("打点")]
		public bool TraceTimeline { get; set; }
	}

	private const string FileName = "settings.json";

	private static string configPath = "";

	private static int sending;
	private static long nextSweep;
	private static volatile Settings settings = new Settings();

	private static readonly ConcurrentDictionary<string, Pending> pending = new ConcurrentDictionary<string, Pending>(StringComparer.OrdinalIgnoreCase);

	// Resolve the current dimension plugin only when a frame is needed.
	private static object? dimensionPlugin =>
		(UnifierApi.PluginHosts.GetPluginHost("dotnet") as UnifierTSL.PluginHost.Hosts.Dotnet.DotnetPluginHost)?
			.Plugins.FirstOrDefault(p => p.PluginAssembly.GetName().Name == "Dimensions.UnifierTSL")?.Plugin;

	public override int InitializationOrder => 4;
	protected override void Configure(IPluginConfigRegistrar registrar) =>
		configPath = Path.Combine(registrar.Directory, FileName);
	protected override void InitializeStorage() => LoadSettings(createIfMissing: true);
	protected override void ValidateExisting()
	{
		settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(configPath))
			?? throw new InvalidDataException("世界路由配置为空");
	}
	protected override bool CanRetire() =>
		Volatile.Read(ref sending) == 0 && drops.IsEmpty && pending.IsEmpty;

	protected override LazyAPI.RouterHandlers CreateHandlers() =>
		new(OnTick, OnSwitchJoinServer, OnPreServerTransfer, OnPostServerTransfer, SelfTest);

	private static long nextCheck;
	private static long lastWrite;
	private static long lastLength = -1;
	private static int reading;

	private static void LoadSettings(bool createIfMissing)
	{
		long now = Environment.TickCount64;
		if (!createIfMissing && now < Volatile.Read(ref nextCheck))
			return;
		// Different worlds may request a switch together. Keep the last complete snapshot
		// available while the first caller checks the file; never wait for another world.
		if (Interlocked.CompareExchange(ref reading, 1, 0) != 0)
			return;
		try
		{
			if (!createIfMissing && now < Volatile.Read(ref nextCheck))
				return;
			Volatile.Write(ref nextCheck, now + 1000);
			if (string.IsNullOrEmpty(configPath))
				return;
			var file = new FileInfo(configPath);
			if (!file.Exists)
			{
				lastLength = -1;
				if (createIfMissing)
				{
					file.Directory?.Create();
					File.WriteAllText(configPath, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
				}
				return;
			}
			long stamp = file.LastWriteTimeUtc.Ticks;
			long length = file.Length;
			if (!createIfMissing && lastWrite == stamp && lastLength == length)
				return;
			var candidate = JsonSerializer.Deserialize<Settings>(File.ReadAllText(configPath))
				?? throw new InvalidDataException("世界路由配置为空");
			file.Refresh();
			if (!file.Exists || stamp != file.LastWriteTimeUtc.Ticks || length != file.Length)
				return;
			settings = candidate;
			lastWrite = stamp;
			lastLength = length;
		}
		catch (Exception ex)
		{
			try { TShock.Log.Warning("[WorldSwitchRouter] 配置解析失败，沿用上一次的值: " + ex.Message, null, null, 0, "WorldSwitchRouterPlugin.cs", "LoadSettings", 123); }
			catch { }
		}
		finally
		{
			Volatile.Write(ref reading, 0);
		}
	}

	private static void OnSwitchJoinServer(ref ValueEventNoCancelArgs<SwitchJoinServerEvent> arg)
	{
		LoadSettings(createIfMissing: false);
		if (!settings.Enabled)
		{
			return;
		}
		ImmutableArray<ServerContext> servers = arg.Content.Servers;
		if (servers.Length == 0)
		{
			return;
		}
		string text = "";
		try
		{
			text = arg.Content.Client?.ClientUUID ?? "";
		}
		catch
		{
		}
		ServerContext? serverContext = null;
		if (!string.IsNullOrWhiteSpace(text) && pending.TryRemove(text, out Pending? value) && value != null)
		{
			if (IsDropMode() && value.ExpireUtc > DateTime.UtcNow)
			{
				serverContext = Find(servers, value.WorldName);
				if (serverContext != null)
				{
					TShock.Log.Info($"[WorldSwitchRouter] 玩家 {text.Substring(0, Math.Min(8, text.Length))}… 重连：按待定目标路由到「{serverContext.Name}」", null, null, 0, "WorldSwitchRouterPlugin.cs", "OnSwitchJoinServer", 158);
				}
			}
			else if (IsDropMode())
			{
				TShock.Log.Info("[WorldSwitchRouter] 待定目标已过期，改用默认世界", null, null, 0, "WorldSwitchRouterPlugin.cs", "OnSwitchJoinServer", 162);
			}
		}
		if (serverContext == null)
		{
			serverContext = Find(servers, settings.DefaultWorld);
		}
		if (serverContext != null)
		{
			arg.Content.JoinServer = serverContext;
		}
	}

	private static bool IsDropMode()
	{
		bool flag;
		switch ((settings.SwitchMode ?? "signal-only").Trim().ToLowerInvariant())
		{
		case "drop":
		case "drop-and-reconnect":
		case "b2":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		bool result = flag;
		if (settings.RedirectOnProxyLink == false)
		{
			result = false;
		}
		return result;
	}

	private static ServerContext? Find(ImmutableArray<ServerContext> servers, string token)
	{
		if (string.IsNullOrWhiteSpace(token))
		{
			return null;
		}
		for (int i = 0; i < servers.Length; i++)
		{
			if (string.Equals(servers[i].Name, token, StringComparison.OrdinalIgnoreCase))
			{
				return servers[i];
			}
		}
		if (int.TryParse(token, out var result) && result >= 1 && result <= servers.Length)
		{
			return servers[result - 1];
		}
		return null;
	}

	private static void OnPreServerTransfer(ref ReadonlyEventArgs<PreServerTransferEvent> args)
	{
		LoadSettings(createIfMissing: false);
		if (!settings.Enabled)
		{
			return;
		}
		int who = args.Content.Who;
		ServerContext server = args.Content.Server;
		ServerContext target = args.Content.Target;
		if (target == null)
		{
			return;
		}
		TSPlayer? tSPlayer = null;
		try
		{
			tSPlayer = TShock.Players[who];
		}
		catch
		{
		}
		if (tSPlayer == null || !tSPlayer.RealPlayer)
		{
			return;
		}
		if (!IsDropMode())
		{
			if (!settings.SendWorldSwitchFrame)
			{
				return;
			}
			string pName = tSPlayer.Name ?? "";
			string fName = server?.Name ?? "";
			string tName = target.Name;
			TShock.Log.Info($"[WorldSwitchRouter] 切换信号（signal-only，不干预）：{pName} 「{fName}」→「{tName}」", null, null, 0, "WorldSwitchRouterPlugin.cs", "OnPreServerTransfer", 215);
			if (settings.TraceTimeline)
			{
				TShock.Log.Info($"[WorldSwitchRouter] [打点] PreServerTransfer t={DateTime.Now:HH:mm:ss.fff} who={who} {fName}->{tName} ip={tSPlayer.IP}", null, null, 0, "WorldSwitchRouterPlugin.cs", "OnPreServerTransfer", 216);
			}
			_ = SignalAsync(pName, fName, tName);
		}
		else
		{
			if (settings.LoopbackOnly && !IsLoopback(tSPlayer.IP))
			{
				return;
			}
			string text = tSPlayer.UUID;
			if (string.IsNullOrWhiteSpace(text))
			{
				text = tSPlayer.Name;
			}
			if (string.IsNullOrWhiteSpace(text))
			{
				return;
			}
			if (server == null) return;
			args.Handled = true;
			args.StopPropagation = true;
			var route = new Pending(target.Name, DateTime.UtcNow.AddSeconds(Math.Max(5, settings.PendingTtlSeconds)));
			var request = new Drop(tSPlayer, tSPlayer.Client.Socket, server, text, route,
				settings.SwitchMessage.Replace("{世界}", target.Name), Math.Max(300, settings.WaitBeforeDisconnectMs),
				settings.SendWorldSwitchFrame ? SendWorldSwitchFrameAsync(tSPlayer.Name ?? "", server.Name, target.Name) : Task.FromResult(true));
			pending[text] = route;
			drops[tSPlayer.Index] = request;
		}
	}

	// Only the service-to-service frame is asynchronous. Player access stays on the source world.
	private static async Task SignalAsync(string pName, string fName, string tName)
	{
		Stopwatch sw = Stopwatch.StartNew();
		bool flag = await SendWorldSwitchFrameAsync(pName, fName, tName).ConfigureAwait(continueOnCapturedContext: false);
		sw.Stop();
		if (settings.TraceTimeline)
		{
			TShock.Log.Info($"[WorldSwitchRouter] [打点] 信号帧发出 t={DateTime.Now:HH:mm:ss.fff} ok={flag} 用时={sw.ElapsedMilliseconds}ms {fName}->{tName}", null, null, 0, "WorldSwitchRouterPlugin.cs", "OnPreServerTransfer", 221);
		}
		if (!flag)
		{
			try
			{
				TShock.Log.Warning($"[WorldSwitchRouter] 信号帧发送失败（不影响原生转移）：{pName} 「{fName}」→「{tName}」", null, null, 0, "WorldSwitchRouterPlugin.cs", "OnPreServerTransfer", 223);
			}
			catch
			{
			}
		}
	}

	private sealed record Drop(TSPlayer Player, object Socket, ServerContext Source, string Key,
		Pending Route, string Message, int DelayMs, Task<bool> Frame)
	{
		public long Due;
	}
	private static readonly ConcurrentDictionary<int, Drop> drops = new();

	private static void Cancel(KeyValuePair<int, Drop> entry)
	{
		if (drops.TryRemove(entry)) pending.TryRemove(new KeyValuePair<string, Pending>(entry.Value.Key, entry.Value.Route));
	}

	private void OnTick(ref ReadonlyNoCancelEventArgs<ServerEvent> args)
	{
		AttachSections();
		if (!pending.IsEmpty)
		{
			long sweep = Volatile.Read(ref nextSweep);
			long stamp = Environment.TickCount64;
			if (stamp >= sweep && Interlocked.CompareExchange(ref nextSweep, stamp + 1000, sweep) == sweep)
			{
				var utc = DateTime.UtcNow;
				foreach (var item in pending)
					if (item.Value.ExpireUtc <= utc) pending.TryRemove(item);
			}
		}
		if (drops.IsEmpty) return;
		foreach (var entry in drops)
		{
			var job = entry.Value;
			if (!ReferenceEquals(job.Source, args.Content.Server)) continue;
			var player = job.Player;
			if (!settings.Enabled || !IsDropMode() || !ReferenceEquals(TShock.Players[entry.Key], player) || !player.ConnectionAlive ||
				!ReferenceEquals(player.Client.Socket, job.Socket) || !ReferenceEquals(player.GetCurrentServer(), job.Source) ||
				!ReferenceEquals(pending.GetValueOrDefault(job.Key), job.Route) || DateTime.UtcNow >= job.Route.ExpireUtc)
			{
				Cancel(entry);
				continue;
			}
			if (!job.Frame.IsCompleted) continue;
			if (!job.Frame.IsCompletedSuccessfully || !job.Frame.Result)
			{
				Cancel(entry);
				player.SendErrorMessage("世界切换暂时不可用（维度链路未就绪），请稍后再试。");
				continue;
			}
			long now = Environment.TickCount64;
			if (job.Due == 0)
			{
				job.Due = now + job.DelayMs;
				player.SendInfoMessage(job.Message);
			}
			else if (now >= job.Due && drops.TryRemove(entry))
				HardDrop(player, player.Name, job.Route.WorldName);
		}
	}

	private static void OnPostServerTransfer(ref ReadonlyNoCancelEventArgs<PostServerTransferEvent> args)
	{
		if (!settings.TraceTimeline)
		{
			return;
		}
		try
		{
			string value = "";
			try
			{
				value = TShock.Players[args.Content.Who]?.Name ?? "";
			}
			catch
			{
			}
			TShock.Log.Info($"[WorldSwitchRouter] [打点] PostServerTransfer(完成) t={DateTime.Now:HH:mm:ss.fff} who={args.Content.Who} {args.Content.From?.Name}->{args.Content.Server?.Name} player={value}", null, null, 0, "WorldSwitchRouterPlugin.cs", "OnPostServerTransfer", 281);
		}
		catch
		{
		}
	}

	private static async Task<bool> SendWorldSwitchFrameAsync(string player, string from, string to)
	{
		Interlocked.Increment(ref sending);
		try { return await SendFrame(player, from, to).ConfigureAwait(false); }
		finally { Interlocked.Decrement(ref sending); }
	}

	private static async Task<bool> SendFrame(string player, string from, string to)
	{
		try
		{
			object? obj = dimensionPlugin;
			if (obj == null)
			{
				return false;
			}
			object? obj2 = obj.GetType().GetField("chatClient", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(obj);
			if (obj2 == null)
			{
				return false;
			}
			MethodInfo? method = obj2.GetType().GetMethod("SendWorldSwitchAsync", BindingFlags.Instance | BindingFlags.Public, null, new Type[3]
			{
				typeof(string),
				typeof(string),
				typeof(string)
			}, null);
			if (method == null)
			{
				TShock.Log.Warning("[WorldSwitchRouter] 维度子插件里找不到 SendWorldSwitchAsync（Dimensions.UnifierTSL 版本过旧？）", null, null, 0, "WorldSwitchRouterPlugin.cs", "SendWorldSwitchFrameAsync", 308);
				return false;
			}
			object? obj3 = method.Invoke(obj2, new object[3] { player, from, to });
			if (obj3 is Task<bool> task)
			{
				return await task.ConfigureAwait(continueOnCapturedContext: false);
			}
			if (obj3 is Task task2)
			{
				await task2.ConfigureAwait(continueOnCapturedContext: false);
				return true;
			}
			return false;
		}
		catch (Exception ex)
		{
			try
			{
				TShock.Log.Warning("[WorldSwitchRouter] 发送世界切换帧异常: " + ex.Message, null, null, 0, "WorldSwitchRouterPlugin.cs", "SendWorldSwitchFrameAsync", 318);
			}
			catch
			{
			}
			return false;
		}
	}

	private static void HardDrop(TSPlayer player, string playerName, string worldName)
	{
		bool flag = false;
		try
		{
			player.Client.Socket.Close(player.GetCurrentServer());
			flag = true;
		}
		catch (Exception ex)
		{
			try
			{
				TShock.Log.Warning("[WorldSwitchRouter] 关闭玩家 TCP 失败: " + ex.Message, null, null, 0, "WorldSwitchRouterPlugin.cs", "HardDrop", 332);
			}
			catch
			{
			}
		}
		try
		{
			TShock.Log.Info(flag ? $"[WorldSwitchRouter] 已断开 {playerName} 与代理的 TCP（目标世界=「{worldName}」），等待代理送回后按其重连路由" : $"[WorldSwitchRouter] 未能断开 {playerName} 的 TCP（目标世界=「{worldName}」）", null, null, 0, "WorldSwitchRouterPlugin.cs", "HardDrop", 336);
		}
		catch
		{
		}
	}

	private static object SelfTest(RestRequestArgs args)
	{
		if (UnifiedServerCoordinator.Servers.Any(s => s.Dispatcher.CheckAccess()))
			return new Dictionary<string, object> { ["status"] = "503", ["error"] = "路由自测不可用" };
		string param = GetParam(args, "player");
		string param2 = GetParam(args, "from");
		string param3 = GetParam(args, "to");
		if (string.IsNullOrWhiteSpace(param) || string.IsNullOrWhiteSpace(param3))
		{
			return new Dictionary<string, object>
			{
				["status"] = "400",
				["error"] = "需要 player 与 to 参数（from 可空）"
			};
		}
		// Synchronous REST endpoint, never called from a world tick.
		bool result;
		try { result = SendWorldSwitchFrameAsync(param, param2, param3).WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult(); }
		catch (TimeoutException) { result = false; }
		TShock.Log.Info($"[WorldSwitchRouter] 自测发帧：player={param} from={param2} to={param3} → sent={result}（bridgeLocated={dimensionPlugin != null}）", null, null, 0, "WorldSwitchRouterPlugin.cs", "SelfTest", 354);
		return new Dictionary<string, object>
		{
			["status"] = "200",
			["sent"] = result,
			["player"] = param,
			["from"] = param2,
			["to"] = param3,
			["bridgeLocated"] = dimensionPlugin != null
		};
	}

	private static string GetParam(RestRequestArgs args, string key)
	{
		try
		{
			return args.Parameters[key] ?? string.Empty;
		}
		catch
		{
			return string.Empty;
		}
	}

	private static bool IsLoopback(string? ip)
	{
		if (string.IsNullOrWhiteSpace(ip))
		{
			return false;
		}
		if (IPAddress.TryParse(ip.Trim(), out IPAddress? address))
		{
			return IPAddress.IsLoopback(address);
		}
		return false;
	}
}
