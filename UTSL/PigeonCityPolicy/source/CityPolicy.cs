using System.Collections.Immutable;
using Terraria;
using TShockAPI;
using UnifiedServerProcess;
using UnifierTSL;
using UnifierTSL.Plugins;
using UnifierTSL.Servers;


namespace PigeonCityPolicy;

[PluginMetadata("PigeonCityPolicy", "1.0.1", "Pigeon", "Fixed map and world rules for the UTSL city")]
public sealed partial class CityPolicy : LazyAPI.CityHooks, IHotReloadPlugin
{
    public sealed class Settings
    {
        public string World { get; init; } = "";
        public string[]? Worlds { get; init; }
        public bool RestrictInteractions { get; init; } = true;
    }

    private string path = "";
    private readonly HashSet<string> worlds = new(StringComparer.Ordinal);
    private string world = "";
    private bool restrictInteractions;

    protected override void Configure(IPluginConfigRegistrar registrar) => path = Path.Combine(registrar.Directory, "policy.json");
    protected override string EffectiveSettings => System.Text.Json.JsonSerializer.Serialize(
        new { world, worlds = worlds.Order(StringComparer.Ordinal), restrictInteractions });
    protected override void LoadCandidate()
    {
        var settings = System.Text.Json.JsonSerializer.Deserialize<Settings>(ChineseJson.Read("policy", File.ReadAllText(path)));
        if (string.IsNullOrWhiteSpace(settings?.World)) throw new InvalidDataException("主城世界为空，保留运行版。");
        Apply(settings);
    }

    protected override async Task InitializeColdAsync(IPluginConfigRegistrar registrar, CancellationToken cancellationToken)
    {
        var handle = registrar.CreateConfigRegistration<Settings>("policy.json", ConfigFormat.SystemTextJson)
            .WithDefault(() => new Settings())
            .TriggerReloadOnExternalChange(false)
            .Complete();
        var settings = await handle.RequestAsync(cancellationToken: cancellationToken);
        Apply(settings ?? throw new InvalidDataException("主城设置为空"));
    }

    private void Apply(Settings settings)
    {
        world = settings.World;
        if (string.IsNullOrWhiteSpace(world))
        {
            UnifierApi.Logger.Warning("[PigeonCityPolicy] No World configured. Policy inactive.");
            return;
        }
        worlds.Add(world);
        foreach (var name in settings.Worlds ?? [])
        {
            if (string.Equals(name, world, StringComparison.Ordinal))
                continue;
            if (world == "流光城" && name is "流光城·西" or "流光城·东")
                worlds.Add(name);
            else
                UnifierApi.Logger.Warning($"[PigeonCityPolicy] Ignoring unsupported additional world '{name}'.");
        }

        restrictInteractions = settings.RestrictInteractions;
    }

    private bool IsCity(RootContext? root) => root is ServerContext server && worlds.Contains(server.Name);

}
