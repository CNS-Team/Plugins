using Newtonsoft.Json;
using System.Globalization;
using TShockAPI;
using TShockAPI.Hooks;

namespace LazyAPI.ConfigFiles;

public abstract class JsonConfigBase<T> where T : JsonConfigBase<T>, new()
{
    protected static object Gate { get; } = new();
    private static T? instance;
    private static bool registered;
    private static readonly CultureInfo Culture = Localizer.I18n.Culture;
    private static readonly JsonSerializerSettings Settings = new()
    {
        ContractResolver = new CultureContractResolver(Culture),
        Formatting = Formatting.Indented
    };

    protected virtual string Filename => typeof(T).Namespace ?? typeof(T).Name;
    private string FullFilename => Path.Combine(TShock.SavePath, $"{Filename}.{Culture.Name}.json");
    protected virtual void SetDefault() { }

    private static T GetConfig()
    {
        var config = new T();
        var file = config.FullFilename;
        if (File.Exists(file))
            return JsonConvert.DeserializeObject<T>(File.ReadAllText(file), Settings)
                ?? throw new JsonSerializationException($"Empty configuration: {file}");

        config.SetDefault();
        config.SaveTo();
        return config;
    }

    public virtual void SaveTo(string? path = null)
    {
        lock (Gate)
        {
            var file = Path.GetFullPath(path ?? FullFilename);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, JsonConvert.SerializeObject(this, Settings));
                File.Move(temp, file, true);
            }
            finally { File.Delete(temp); }
        }
    }

    protected virtual void Reload(ReloadEventArgs args) =>
        args.Player.SendSuccessMessage(GetString($"[{Filename}.{Culture.Name}.json] config reloaded successfully!!!"));

    public static void Save() { lock (Gate) Instance.SaveTo(); }

    private static void OnReload(ReloadEventArgs args)
    {
        lock (Gate)
        {
            if (!registered) return;
            var previous = instance;
            try
            {
                instance = GetConfig();
                instance.Reload(args);
            }
            catch (Exception error)
            {
                instance = previous;
                args.Player.SendErrorMessage($"[{typeof(T).Name}] Reload failed ({error.GetType().Name}).");
            }
        }
    }

    public static string Load()
    {
        lock (Gate)
        {
            var name = Instance.Filename;
            if (!registered) GeneralHooks.ReloadEvent += OnReload;
            registered = true;
            return name;
        }
    }

    public static void Unload()
    {
        lock (Gate)
        {
            if (registered) GeneralHooks.ReloadEvent -= OnReload;
            registered = false;
            instance = null;
        }
    }

    public static T Instance
    {
        get { lock (Gate) return instance ??= GetConfig(); }
    }
}
