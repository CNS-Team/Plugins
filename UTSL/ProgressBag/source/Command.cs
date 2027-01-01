using TShockAPI;
using TShockAPI.Commanding;
using UnifierTSL;
using UnifierTSL.Commanding;
using UnifierTSL.Commanding.Endpoints;

namespace ProgressBag;

public static class ExecCommand
{
    // Legacy bool callers get the immediate result or acceptance for deferred host commands.
    internal static bool Accept(ValueTask<bool> operation)
    {
        if (operation.IsCompletedSuccessfully) return operation.Result;
        bool pending = !operation.IsCompleted;
        _ = Observe(operation);
        return pending;

        static async ValueTask Observe(ValueTask<bool> pending)
        {
            try
            {
                if (await pending.ConfigureAwait(false)) return;
                UnifierApi.Logger.Warning("[ProgressBag] 已受理的命令未完成。");
            }
            catch (Exception ex) { UnifierApi.Logger.Error("[ProgressBag] " + ex.Message); }
        }
    }

    public static bool HandleCommand(this TSPlayer player, string text)
    {
        if (player.GetCurrentServer() is not { } world || !world.Dispatcher.CheckAccess()) return false;
        var account = player.Account;
        bool Current() => ReferenceEquals(TShock.Players[player.Index], player) && player.ConnectionAlive
            && ReferenceEquals(player.Account, account) && ReferenceEquals(player.GetCurrentServer(), world);
        return Current() && TrySilent(text, out var command) && Accept(player.DispatchSilentAsync(command, Current));
    }

    // V2 reads TSExecutionContext.Silent. Legacy commands read the actual first character.
    internal static bool TrySilent(string? configured, out string text)
    {
        text = string.Empty;
        if (string.IsNullOrWhiteSpace(configured) || configured.Any(char.IsControl)) return false;
        var silent = Commands.SilentSpecifier;
        var normal = Commands.Specifier;
        if (silent.Length != 1 || silent == normal) return false;
        var body = configured.Trim();
        int PrefixLength(string value) =>
            value.StartsWith(normal, StringComparison.Ordinal) ? normal.Length :
            value.StartsWith(silent, StringComparison.Ordinal) || value[0] is '/' or '.' or '·' ? 1 : 0;
        body = body[PrefixLength(body)..];
        if (body.Length == 0 || char.IsWhiteSpace(body[0]) || PrefixLength(body) != 0) return false;
        text = silent + body;
        return true;
    }

    internal static async ValueTask<bool> DispatchSilentAsync(this TSPlayer player, string text, Func<bool> current)
    {
        if (!player.RealPlayer || player.GetCurrentServer() is not { } world || !current()) return false;

        var executor = new CommandExecutor(world, checked((byte)player.Index));
        var request = new CommandDispatchRequest
        {
            EndpointId = new CommandEndpointId("tshock-player"),
            ExecutionContext = new TSExecutionContext(executor, true, new CommandInvocationTarget("player")),
            RawInput = text,
            CommandPrefixes = [Commands.Specifier, Commands.SilentSpecifier]
        };
        var result = await CommandDispatchCoordinator.DispatchAsync(request).ConfigureAwait(false);
        await world.Dispatcher.SwitchAsync();
        if (!current()) return false;
        if (result.Matched) return result.Handled && result.Outcome?.Succeeded != false;
        return Commands.RequiresLegacyDispatch(executor, result.ExecutionRequest?.InvokedRoot)
            && Commands.HandleCommand(executor, text);
    }
}
