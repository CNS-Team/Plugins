global using static Localizer.I18n;
using GetText;
using System.Globalization;
using System.Reflection;
using TShockAPI;

namespace Localizer;

internal static class I18n
{
    internal static CultureInfo Culture { get; } = ResolveCulture();
    private static readonly Catalog Catalog = GetCatalog();

    private static CultureInfo ResolveCulture()
    {
        var name = Terraria.Program.LaunchParameters?.GetValueOrDefault("-culture")
            ?? (typeof(TShock).Assembly.GetType("TShockAPI.I18n")?.GetProperty(
                "TranslationCultureInfo", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static)
                ?.GetValue(null) as CultureInfo)?.Name
            ?? CultureInfo.CurrentUICulture.Name;
        return CultureInfo.GetCultureInfo(name.ToLowerInvariant() switch
        {
            "zh" or "zh-hans" => "zh-CN",
            "" or "en" => "en-US",
            "es" => "es-ES",
            "ru" => "ru-RU",
            _ => name
        });
    }

    private static Catalog GetCatalog()
    {
        var assembly = Assembly.GetExecutingAssembly();
        using var compiled = assembly.GetManifestResourceStream($"i18n.{Culture.Name}.mo");
        if (compiled != null) return new Catalog(compiled, Culture);

        // The bundled upstream catalogs contain only single-line singular translations.
        // Use a compiled .mo for multiline, context or plural entries.
        var catalog = new Catalog(Culture);
        using var source = assembly.GetManifestResourceStream($"i18n.{Culture.Name}.po");
        if (source == null) return catalog;
        using var reader = new StreamReader(source);
        while (reader.ReadLine() is { } line)
        {
            if (!line.StartsWith("msgid \"", StringComparison.Ordinal) || line.Length <= 8) continue;
            var next = reader.ReadLine();
            if (next?.StartsWith("msgstr \"", StringComparison.Ordinal) != true || next.Length <= 9) continue;
            string key = Newtonsoft.Json.JsonConvert.DeserializeObject<string>(line[6..])!;
            catalog.Translations[key] = [Newtonsoft.Json.JsonConvert.DeserializeObject<string>(next[7..])!];
        }
        return catalog;
    }

    public static string GetString(FormattableStringAdapter text) => Catalog.GetString(text);
    public static string GetString(FormattableStringAdapter text, params object[] args) => Catalog.GetString(text, args);
    public static string GetString(FormattableString text) => Catalog.GetString(text);
}
