using System.IO;
using System.Text.Json;

namespace RemoteGo;

/// A status line that follows the interface language. "%@" marks each argument.
internal sealed record Message(string Key, params string[] Arguments)
{
    public static implicit operator Message(string key) => new(key);
    public override string ToString() => Strings.Text(Key, Arguments);
}

internal static class Strings
{
    private static Dictionary<string, string> table = new();
    internal static bool English { get; set; }

    internal static void Load(Stream json) => table = JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? new();

    internal static string Text(string key, params string[] arguments)
    {
        var format = Translate(key);
        if (arguments.Length == 0) return format;
        var parts = format.Split("%@");
        if (parts.Length != arguments.Length + 1) return format;
        return string.Concat(parts.Select((part, i) => part + (i < arguments.Length ? Translate(arguments[i]) : "")));
    }

    private static string Translate(string key) => English ? table.GetValueOrDefault(key, key) : key;
}
