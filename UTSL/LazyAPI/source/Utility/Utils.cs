using System.Linq.Expressions;
using System.Reflection;
using Terraria;
using TShockAPI;
using UnifierTSL.Servers;

namespace LazyAPI.Utility;

public static class Utils
{
    public static Func<T> Eval<T>(string expression) => Compile<T>(expression, null);

    public static Func<T> Eval<T>(ServerContext world, string expression) => Compile<T>(expression, world);

    private static Func<T> Compile<T>(string expression, ServerContext? world)
    {
        int split = expression.LastIndexOf('.');
        if (split <= 0) throw new ArgumentException("Expected a fully qualified Terraria member.", nameof(expression));
        var type = typeof(Main).Assembly.GetType(expression[..split], throwOnError: true)!;
        string name = expression[(split + 1)..];
        if (type.GetField(name, BindingFlags.Public | BindingFlags.Static) is { } field)
            return () => (T)field.GetValue(null)!;

        var server = Expression.Parameter(typeof(ServerContext));
        var member = Expression.PropertyOrField(Expression.Field(server, type.Name), name);
        var read = Expression.Lambda<Func<ServerContext, T>>(member, server).Compile();
        return () => read(world ?? GameProgress.ResolveWorld(null)
            ?? throw new InvalidOperationException("Pass an explicit ServerContext when no single world is available."));
    }

    public static Func<bool> Eval(IEnumerable<string> include, IEnumerable<string> exclude)
    {
        var required = include.Select(Eval<bool>).ToArray();
        var forbidden = exclude.Select(Eval<bool>).ToArray();
        return () => required.All(e => e()) && forbidden.All(e => !e());
    }

    internal static Tuple<int, int>? FindItemRef(object item)
    {
        foreach (var player in TShock.Players)
        {
            if (player?.Active != true || player.TPlayer.inventory is not { } inventory) continue;
            for (int slot = 0; slot < inventory.Length; ++slot)
                if (ReferenceEquals(inventory[slot], item)) return Tuple.Create(player.Index, slot);
        }
        return null;
    }
}
