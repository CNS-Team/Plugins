using System.Collections.Immutable;
using System.Reflection;
using LazyAPI.Attributes;
using LazyAPI.Commands;
using LazyAPI.Utility;
using Terraria;
using TShockAPI;
using UnifierTSL.Plugins;

namespace LazyAPI;

public abstract class LazyPlugin : BasePlugin
{
    private readonly Stack<Action> cleanup = new();
    private bool active;
    public virtual string Name => GetType().Namespace ?? GetType().Name;
    public virtual string Author => "";
    public virtual string Description => "";
    public virtual Version Version => GetType().Assembly.GetName().Version!;
    public int Order { get; protected set; } = 5;
    public override int InitializationOrder => Math.Max(5, Order);

    protected LazyPlugin() { }
    protected LazyPlugin(Main game) { }
    public virtual void Initialize() { }
    protected virtual void Dispose(bool disposing) { }

    public override Task InitializeAsync(IPluginConfigRegistrar registrar,
        ImmutableArray<PluginInitInfo> previous, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (active) throw new InvalidOperationException($"{Name} is already initialized.");
        active = true;
        try
        {
            var types = GetType().Assembly.GetTypes();
            foreach (var type in types.Where(t => t.IsDefined(typeof(ConfigAttribute), false)))
            {
                var flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.FlattenHierarchy;
                var load = type.GetMethod("Load", flags, Type.EmptyTypes)
                    ?? throw new MissingMethodException(type.FullName, "Load");
                var unload = type.GetMethod("Unload", flags, Type.EmptyTypes)
                    ?? throw new MissingMethodException(type.FullName, "Unload");
                load.Invoke(null, null);
                OnUnload(() => unload.Invoke(null, null));
            }
            foreach (var type in types)
            {
                if (type.IsDefined(typeof(CommandAttribute), false))
                    RegisterCommand(CommandHelper.Build(type));
                if (type.GetCustomAttribute<RestAttribute>() is { } rest)
                    foreach (var alias in rest.alias)
                        RestHelper.Register(type, alias, this);
            }
            Initialize();
            return Task.CompletedTask;
        }
        catch
        {
            Stop();
            throw;
        }
    }

    protected internal void OnUnload(Action action) => cleanup.Push(action);

    protected void RegisterCommand(TShockAPI.Command command)
    {
        var registry = TShockAPI.Commands.ChatCommands;
        lock (registry)
        {
            foreach (var name in command.Names)
                if (TShockAPI.Commands.GetRegisteredCommands().Any(other => other.Names.Contains(name, StringComparer.OrdinalIgnoreCase)))
                    throw new InvalidOperationException($"Command /{name} is already registered.");
            registry.Add(command);
        }
        OnUnload(() => { lock (registry) registry.Remove(command); });
    }

    private void Stop()
    {
        if (!active) return;
        active = false;
        List<Exception> errors = new();
        try { Dispose(true); }
        catch (Exception error) { errors.Add(error); }
        while (cleanup.TryPop(out var release))
        {
            try { release(); }
            catch (Exception error) { errors.Add(error); }
        }
        if (errors.Count > 0) throw new AggregateException(errors);
    }

    public override Task ShutdownAsync(CancellationToken cancellationToken = default)
    {
        Stop();
        return Task.CompletedTask;
    }

    public override ValueTask DisposeAsync(bool isDisposing)
    {
        if (isDisposing) Stop();
        return ValueTask.CompletedTask;
    }
}
