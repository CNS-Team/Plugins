namespace VeinMiner;

internal static class LocalizationCompat
{
    public static string GetString(string text) => text;
    public static string GetString(string format, params object[] args) => string.Format(format, args);
}
