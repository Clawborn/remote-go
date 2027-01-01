namespace RemoteGo;

/// Pointer and timing rules shared with the macOS app.
internal static class Gestures
{
    internal const long HomeHold = 550, LongHold = 1000, ClickHold = 550, VoiceTap = 280, VoiceDoubleTap = 420,
        PointerDelay = 160, ScrollDelay = 280, ScrollInterval = 110;
    internal const double FirstStep = 7;

    /// Pointer speed in DIPs per second after the arrow has been held for this long.
    internal static double PointerSpeed(long heldFor)
    {
        var progress = Math.Clamp((heldFor - PointerDelay) / 740.0, 0, 1);
        return 125 + 975 * progress * progress;
    }

    internal static (int X, int Y) Direction(ButtonId button) =>
        button == ButtonId.Up ? (0, -1) : button == ButtonId.Down ? (0, 1)
        : button == ButtonId.Left ? (-1, 0) : button == ButtonId.Right ? (1, 0) : (0, 0);

    internal static bool IsArrow(ButtonId button) => Direction(button) != (0, 0);

    /// Keeps the pointer on a screen when the target falls outside all of them.
    internal static (double X, double Y) Clamp((double X, double Y) from, (double X, double Y) to,
        IReadOnlyList<(double Left, double Top, double Right, double Bottom)> screens)
    {
        bool Contains((double Left, double Top, double Right, double Bottom) s, (double X, double Y) p) =>
            p.X >= s.Left && p.X < s.Right && p.Y >= s.Top && p.Y < s.Bottom;
        if (screens.Any(screen => Contains(screen, to))) return to;
        foreach (var screen in screens.Where(screen => Contains(screen, from)))
            return (Math.Clamp(to.X, screen.Left, screen.Right - 1), Math.Clamp(to.Y, screen.Top, screen.Bottom - 1));
        return from;
    }

    /// Moves the app switcher selection. Returns the same index at an edge row.
    internal static int MoveSelection(ButtonId button, int index, int count, int columns)
    {
        if (button == ButtonId.Left) return (index - 1 + count) % count;
        if (button == ButtonId.Right) return (index + 1) % count;
        if (button == ButtonId.Up) return index >= columns ? index - columns : index;
        if (button == ButtonId.Down && index / columns < (count - 1) / columns) return Math.Min(index + columns, count - 1);
        return index;
    }
}
