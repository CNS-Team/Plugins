using LazyAPI.Attributes;
using LazyAPI.Commands;
using MonoMod.Utils;
using Rests;
using System.Reflection;
using TShockAPI;

namespace LazyAPI.Utility;

public static class RestHelper
{
    private static RestCommandD ParseCommand(MethodInfo method)
    {
        var @params = method.GetParameters();
        var n = @params.Length;
        var parsers = new CommandParser.Parser[n - 1];
        var names = new string[n - 1];
        var errors = new RestObject[n - 1];
        for (var i = 1; i < n; ++i)
        {
            var parser = CommandParser.GetParser(@params[i].ParameterType);
            parsers[i - 1] = parser;
            names[i - 1] = @params[i].Name!;
            errors[i - 1] = new RestObject("400") { Error = $"Bad input for parameter: {CommandParser.GetFriendlyName(@params[i].ParameterType)} {names[i - 1]}" };
        }

        var @delegate = method.GetFastInvoker();

        return arg =>
        {
            var args = new object?[n];
            args[0] = arg;
            for (var i = 1; i < n; ++i)
            {
                if (!parsers[i - 1](arg.Parameters[names[i - 1]], out args[i]))
                {
                    return errors[i - 1];
                }
            }

            return @delegate(null, args) ?? new RestObject("500") { Error = "Empty REST response." };
        };
    }

    internal static void Register(Type type, string name, LazyPlugin plugin)
    {
        foreach (var method in type.GetMethods(BindingFlags.Static | BindingFlags.Public))
        {
            if (method.IsSpecialName) continue;
            if (method.GetParameters().FirstOrDefault()?.ParameterType != typeof(RestRequestArgs))
                throw new InvalidOperationException($"{type.Name}.{method.Name} must take RestRequestArgs first.");
            var parser = ParseCommand(method);
            var sp = method.GetCustomAttribute<RestPathAttribute>() is RestPathAttribute path ? path.alias : method.Name;
            var api = TShock.RestApi;
            // This UTSL build exposes Register, but no public unregister operation.
            var registry = typeof(Rest).GetField("commands", BindingFlags.NonPublic | BindingFlags.Instance)
                ?.GetValue(api) as List<RestCommand> ?? throw new MissingFieldException("Rest.commands");
            var route = new SecureRestCommand($"/{name}/{sp}", parser,
                [
                    .. method.GetCustomAttributes<Permission>().Select(p => p.Name),
                    .. method.GetCustomAttributes<PermissionsAttribute>().Select(p => p.perm),
                ]);
            lock (registry)
            {
                if (registry.Any(r => string.Equals(r.UriTemplate, route.UriTemplate, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException($"REST route {route.UriTemplate} already exists.");
                api.Register(route);
            }
            plugin.OnUnload(() => { lock (registry) registry.Remove(route); });
            Console.WriteLine(GetString($"[{plugin.Name}] rest endpoint registered: /{name}/{sp}"));
        }
    }
}