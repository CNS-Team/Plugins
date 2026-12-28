using Rests;
using TShockAPI;
using TShockAPI.Hooks;

namespace LazyAPI;

public sealed record WorldHandlers(RestCommandD List, RestCommandD Command);

public abstract class WorldEndpointPlugin : DispatchPlugin<WorldHandlers>
{
    private static Rest? registered;
    private static int installed;

    private protected sealed override void Install()
    {
        var api = TShock.RestApi ?? throw new InvalidOperationException("REST 服务未初始化。");
        if (!ReferenceEquals(registered, api)) { registered = api; installed = 0; }
        if (installed == 0)
        {
            api.Register(new SecureRestCommand("/world/list", List, RestPermissions.restapi));
            installed++;
        }
        if (installed == 1)
        {
            api.Register(new SecureRestCommand("/world/command", Command, RestPermissions.restapi));
            installed++;
        }
    }

    private static object List(RestRequestArgs args) => Dispatch(args, true);
    private static object Command(RestRequestArgs args) => Dispatch(args, false);
    private static object Dispatch(RestRequestArgs args, bool list)
        => Slot.Invoke<object?>(h => list ? h.List(args) : h.Command(args), null)
           ?? new RestObject("503") { Error = "世界指令暂不可用" };

    // TShock owns the routes for the life of its REST instance. While unloaded
    // they only return 503 and hold no reference to a retired assembly.
    private protected sealed override void Uninstall() { }
}

public sealed record DeliveryHandlers(Action<PlayerPostLoginEventArgs> Login, Action<CommandArgs> Admin);

public abstract class LoginDeliveryPlugin : DispatchPlugin<DeliveryHandlers>
{
    private static readonly object delivery = new();
    private static readonly Command command = new("cgive.admin", Execute, "cgive")
        { AllowServer = false, HelpText = "离线 give / 登录补发。" };

    private static void UpdateCommand(bool add)
    {
        while (true)
        {
            var old = Volatile.Read(ref TShockAPI.Commands.ChatCommands);
            if (add && TShockAPI.Commands.GetRegisteredCommands().Any(c => c.HasAlias("cgive")))
                throw new InvalidOperationException("指令 /cgive 已注册。");
            var next = new List<Command>(old);
            if (add) next.Add(command);
            else if (!next.Remove(command)) return;
            if (ReferenceEquals(Interlocked.CompareExchange(ref TShockAPI.Commands.ChatCommands, next, old), old))
                return;
        }
    }

    private protected sealed override void Install()
    {
        UpdateCommand(true);
        PlayerHooks.PlayerPostLogin += Login;
    }

    private protected sealed override void Uninstall()
    {
        PlayerHooks.PlayerPostLogin -= Login;
        UpdateCommand(false);
    }

    private static void Login(PlayerPostLoginEventArgs args)
    {
        lock (delivery)
            Slot.Invoke(h => { h.Login(args); return true; }, false);
    }

    private static void Execute(CommandArgs args)
    {
        lock (delivery)
            if (!Slot.Invoke(h => { h.Admin(args); return true; }, false))
                args.Player?.SendErrorMessage("离线发放暂不可用。");
    }
}
