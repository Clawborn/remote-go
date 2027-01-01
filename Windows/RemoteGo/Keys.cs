namespace RemoteGo;

internal static class Keys
{
    private static readonly Dictionary<ushort, string> Names = new()
    {
        [0x08] = "Backspace", [0x09] = "Tab", [0x0d] = "Enter", [0x13] = "Pause", [0x14] = "Caps Lock", [0x1b] = "Esc", [0x20] = "空格",
        [0x21] = "Page Up", [0x22] = "Page Down", [0x23] = "End", [0x24] = "Home", [0x25] = "←", [0x26] = "↑", [0x27] = "→",
        [0x28] = "↓", [0x2c] = "Print Screen", [0x2d] = "Insert", [0x2e] = "Delete", [0x5b] = "Win", [0x5c] = "Right Win", [0x5d] = "Menu",
        [0xa0] = "Shift", [0xa1] = "Right Shift", [0xa2] = "Ctrl", [0xa3] = "Right Ctrl", [0xa4] = "Alt", [0xa5] = "Right Alt",
        [0xba] = ";", [0xbb] = "=", [0xbc] = ",", [0xbd] = "-", [0xbe] = ".", [0xbf] = "/", [0xc0] = "`", [0xdb] = "[", [0xdc] = "\\",
        [0xdd] = "]", [0xde] = "'"
    };

    internal static KeyMods Modifier(ushort key) => key switch
    {
        0x10 or 0xa0 or 0xa1 => KeyMods.Shift, 0x11 or 0xa2 or 0xa3 => KeyMods.Control,
        0x12 or 0xa4 or 0xa5 => KeyMods.Alt, 0x5b or 0x5c => KeyMods.Windows, _ => KeyMods.None
    };

    internal static string Format(Shortcut chord)
    {
        var parts = new List<string>();
        var mods = chord.Mods & ~Modifier(chord.Key);
        if (mods.HasFlag(KeyMods.Control)) parts.Add("Ctrl");
        if (mods.HasFlag(KeyMods.Windows)) parts.Add("Win");
        if (mods.HasFlag(KeyMods.Alt)) parts.Add("Alt");
        if (mods.HasFlag(KeyMods.Shift)) parts.Add("Shift");
        var key = chord.Key;
        parts.Add(Names.TryGetValue(key, out var name) ? Strings.Text(name)
            : key is >= 'A' and <= 'Z' or >= '0' and <= '9' ? ((char)key).ToString()
            : key is >= 0x70 and <= 0x87 ? $"F{key - 0x6f}" : key is >= 0x60 and <= 0x69 ? $"Num {key - 0x60}"
            : Strings.Text("键码 %@", $"{key}"));
        return string.Join(" + ", parts);
    }
}

/// Turns key presses into one shortcut. A modifier on its own also counts, for dictation apps that use Right Alt or Ctrl + Win.
internal sealed class ChordBuilder
{
    private readonly HashSet<ushort> down = [];
    private Shortcut? modifiers;

    /// Returns true when the chord is complete. A null chord means the person cancelled.
    internal bool Add(ushort key, bool isDown, out Shortcut? chord)
    {
        chord = null;
        var modifier = Keys.Modifier(key);
        if (isDown)
        {
            var held = down.Aggregate(KeyMods.None, (all, item) => all | Keys.Modifier(item));
            if (modifier == KeyMods.None)
            {
                if (key == 0x1b && held == KeyMods.None) return true;
                chord = new(key, held);
                return true;
            }
            if (down.Add(key)) modifiers = new(key, held & ~modifier);
            return false;
        }
        if (!down.Remove(key) || down.Count > 0 || modifiers == null) return false;
        chord = modifiers;
        return true;
    }
}
