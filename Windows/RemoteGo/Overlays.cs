using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace RemoteGo;

/// A floating panel that never takes focus or mouse input.
internal class Overlay : Window
{
    internal Overlay()
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowActivated = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        SetResourceReference(FontFamilyProperty, "TextFont");
        SetResourceReference(ForegroundProperty, "Ink");
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            // WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE
            SetWindowLongPtr(handle, -20, GetWindowLongPtr(handle, -20) | 0x20 | 0x80 | 0x08000000);
        };
    }

    /// Shows the panel on the screen that has the pointer. The offset is the top edge in DIPs, or null for the center.
    protected void ShowOn(double width, double height, double? top)
    {
        var pointer = Forms.Cursor.Position;
        var area = Forms.Screen.FromPoint(pointer).WorkingArea;
        var scale = ScaleAt(pointer);
        Width = width;
        Height = height;
        Show();
        var (w, h) = ((int)Math.Round(width * scale), (int)Math.Round(height * scale));
        var y = top is { } offset ? area.Top + (int)(offset * scale) : area.Top + (area.Height - h) / 2;
        SetWindowPos(new WindowInteropHelper(this).Handle, -1, area.Left + (area.Width - w) / 2, y, w, h, 0x10);
    }

    internal static double ScaleAt(System.Drawing.Point point) =>
        GetDpiForMonitor(MonitorFromPoint(point, 2), 0, out var dpi, out _) == 0 ? dpi / 96.0 : 1;

    protected static Border Panel(UIElement content, double radius)
    {
        var border = new Border { Child = content, CornerRadius = new(radius), BorderThickness = new(1), SnapsToDevicePixels = true };
        border.SetResourceReference(Border.BackgroundProperty, "Hud");
        border.SetResourceReference(Border.BorderBrushProperty, "HudEdge");
        return border;
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern nint GetWindowLongPtr(nint window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern nint SetWindowLongPtr(nint window, int index, nint value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] private static extern nint MonitorFromPoint(System.Drawing.Point point, uint flags);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(nint monitor, int kind, out uint x, out uint y);
}

/// Short messages at the top of the screen, such as the active preset or Codex usage.
internal sealed class Banner : Overlay
{
    private readonly StackPanel lines = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly DispatcherTimer timer = new();

    internal Banner()
    {
        Content = Panel(lines, 12);
        timer.Tick += (_, _) => { timer.Stop(); Hide(); };
    }

    internal void Show(string[] text, double seconds)
    {
        lines.Children.Clear();
        for (var i = 0; i < text.Length; i++)
            lines.Children.Add(new TextBlock
            {
                Text = text[i], FontSize = i == 0 ? 15 : 13, FontWeight = i == 0 ? FontWeights.SemiBold : FontWeights.Normal,
                Height = 21, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new(14, 0, 14, 0)
            });
        lines.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
        ShowOn(Math.Clamp(lines.DesiredSize.Width + 16, 180, 900), 42 + (text.Length - 1) * 21, 24);
        timer.Stop();
        timer.Interval = TimeSpan.FromSeconds(seconds);
        timer.Start();
    }
}

/// The capsule shown in pointer mode. It breaks into specks when the mode ends.
internal sealed class PointerIndicator : Overlay
{
    private readonly TextBlock label = new() { FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border capsule;
    private readonly Specks specks = new();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1.5) };

    internal PointerIndicator()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        row.Children.Add(Icons.Cursor(13));
        row.Children.Add(label);
        capsule = Panel(row, 19);
        capsule.Height = 38;
        capsule.MinWidth = 226;
        capsule.Padding = new(18, 0, 18, 0);
        capsule.HorizontalAlignment = HorizontalAlignment.Center;
        Content = new Grid { Children = { capsule, specks } };
        timer.Tick += (_, _) => { timer.Stop(); Hide(); };
    }

    internal void Begin(string text)
    {
        timer.Stop();
        specks.BeginAnimation(Specks.ProgressProperty, null);
        capsule.BeginAnimation(OpacityProperty, null);
        label.Text = text;
        ShowOn(320, 64, 1);
    }

    internal void End(string text)
    {
        Begin(text);
        timer.Start();
        if (!SystemParameters.ClientAreaAnimation) return;
        var start = TimeSpan.FromSeconds(0.6);
        var length = new Duration(TimeSpan.FromSeconds(0.75));
        capsule.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, length)
            { BeginTime = start, EasingFunction = new QuarticEase { EasingMode = EasingMode.EaseOut } });
        specks.BeginAnimation(Specks.ProgressProperty, new DoubleAnimation(0, 1, length) { BeginTime = start });
    }

    private sealed class Specks : FrameworkElement
    {
        internal static readonly DependencyProperty ProgressProperty = DependencyProperty.Register("Progress", typeof(double),
            typeof(Specks), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

        protected override void OnRender(DrawingContext context)
        {
            var progress = (double)GetValue(ProgressProperty);
            if (progress is <= 0 or >= 1) return;
            var distance = 1 - Math.Pow(1 - progress, 2);
            for (var i = 0; i < 48; i++)
            {
                var side = i < 24 ? -1.0 : 1.0;
                var seed = i * 17 % 29 / 28.0;
                var x = ActualWidth / 2 + (i % 24 / 23.0 - 0.5) * (186 + distance * (22 + seed * 36));
                var y = ActualHeight / 2 + side * (4 + seed * 8 + distance * (9 + seed * 8));
                var radius = (0.75 + seed * 1.45) * (1 - progress * 0.6);
                context.PushOpacity(Math.Min(progress * 9, 1) * Math.Pow(1 - progress, 1.3));
                context.DrawEllipse((Brush)FindResource(i % 3 == 0 ? "Accent" : "Ink"), null, new(x, y), radius, radius);
                context.Pop();
            }
        }
    }
}

/// The grid of running apps, driven by the remote's arrows.
internal sealed class AppSwitcher : Overlay
{
    internal sealed record Item(nint Window, string Name, ImageSource? Icon);
    private readonly WrapPanel grid = new();
    private readonly ScrollViewer scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden };
    private readonly TextBlock title = new() { FontSize = 13, FontWeight = FontWeights.Bold, Margin = new(0, 0, 0, 10) };
    private readonly TextBlock hint = new() { FontSize = 11, Margin = new(0, 10, 0, 0) };
    private readonly Dictionary<string, (string Name, ImageSource? Icon)> known = new();
    private List<Item> items = [];
    private int columns = 5;
    private ButtonId trigger;
    internal int Selection { get; private set; }
    internal IReadOnlyList<Item> Items => items;

    internal AppSwitcher()
    {
        hint.SetResourceReference(TextBlock.ForegroundProperty, "Secondary");
        scroll.Content = grid;
        var layout = new DockPanel { Margin = new(18) };
        DockPanel.SetDock(title, Dock.Top);
        DockPanel.SetDock(hint, Dock.Bottom);
        layout.Children.Add(title);
        layout.Children.Add(hint);
        layout.Children.Add(scroll);
        Content = Panel(layout, 20);
    }

    internal void Show(ButtonId button)
    {
        items = RunningApps();
        if (items.Count == 0) return;
        trigger = button;
        Selection = 0;
        title.Text = Strings.Text("切换应用");
        hint.Text = Strings.Text("方向键选择  ·  确定打开  ·  返回关闭");
        var pointer = Forms.Cursor.Position;
        var width = Forms.Screen.FromPoint(pointer).WorkingArea.Width / ScaleAt(pointer);
        columns = Math.Clamp((int)((width - 64) / 112), 1, 5);
        var rows = (items.Count + columns - 1) / columns;
        grid.Width = columns * 112;
        scroll.Height = Math.Min(rows, 3) * 102;
        Draw();
        ShowOn(Math.Max(Math.Min(columns, items.Count) * 112 + 38, 262), Math.Min(rows, 3) * 102 + 92, null);
        scroll.ScrollToTop();
    }

    internal void Dismiss()
    {
        if (IsVisible) Hide();
        items = [];
    }

    internal bool Consume(ButtonId button)
    {
        if (!IsVisible) return false;
        if (button == trigger || button == ButtonId.Back) Dismiss();
        else if (button == ButtonId.Ok)
        {
            var window = items[Selection].Window;
            Dismiss();
            AgentApps.Bring(window);
        }
        else
        {
            Selection = Gestures.MoveSelection(button, Selection, items.Count, columns);
            Draw();
            ((FrameworkElement)grid.Children[Selection]).BringIntoView();
        }
        return true;
    }

    private void Draw()
    {
        grid.Children.Clear();
        for (var i = 0; i < items.Count; i++)
        {
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var image = new Image { Source = items[i].Icon, Width = 46, Height = 46 };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            stack.Children.Add(image);
            stack.Children.Add(new TextBlock { Text = items[i].Name, FontSize = 11, Margin = new(4, 6, 4, 0),
                TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            var cell = new Border { Width = 106, Height = 96, Margin = new(0, 0, 6, 6), CornerRadius = new(10), BorderThickness = new(2), Child = stack };
            if (i == Selection)
            {
                cell.SetResourceReference(Border.BackgroundProperty, "AccentFill");
                cell.SetResourceReference(Border.BorderBrushProperty, "Accent");
            }
            grid.Children.Add(cell);
        }
    }

    /// One entry per app, with the app in front first and the rest by name.
    private List<Item> RunningApps()
    {
        var front = GetForegroundWindow();
        var found = new List<(nint Window, string Key)>();
        EnumWindows((window, _) =>
        {
            if (!IsSwitchable(window)) return true;
            GetWindowThreadProcessId(window, out var pid);
            if (pid == Environment.ProcessId && window != front) return true;
            if (AppKey(window, pid) is not { } key) return true;
            var index = found.FindIndex(item => item.Key == key);
            if (index < 0) found.Add((window, key));
            else if (window == front) found[index] = (window, key);
            return true;
        }, 0);
        return [.. found.Select(item => new Item(item.Window, Describe(item.Key, item.Window).Name, Describe(item.Key, item.Window).Icon))
            .OrderByDescending(item => item.Window == front).ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    private static bool IsSwitchable(nint window)
    {
        if (!IsWindowVisible(window) || GetWindowTextLength(window) == 0) return false;
        var style = GetWindowLong(window, -20);
        if ((style & 0x80) != 0 || ((style & 0x40000) == 0 && GetWindow(window, 4) != 0)) return false;
        // Suspended Store apps keep an invisible, cloaked window.
        return DwmGetWindowAttribute(window, 14, out var cloaked, 4) != 0 || cloaked == 0;
    }

    /// The Store app ID when there is one, or the path of the program.
    private static string? AppKey(nint window, uint pid)
    {
        var path = ProcessPath(pid);
        if (path?.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase) == true)
        {
            uint inner = 0;
            EnumChildWindows(window, (child, _) =>
            {
                GetWindowThreadProcessId(child, out var owner);
                if (owner == pid) return true;
                inner = owner;
                return false;
            }, 0);
            if (inner == 0) return null;
            pid = inner;
            path = ProcessPath(pid);
        }
        using var process = new Handle(OpenProcess(0x1000, false, pid));
        uint length = 512;
        var id = new StringBuilder(512);
        return process.Value != 0 && GetApplicationUserModelId(process.Value, ref length, id) == 0
            ? @"shell:AppsFolder\" + id : path;
    }

    private static string? ProcessPath(uint pid)
    {
        using var process = new Handle(OpenProcess(0x1000, false, pid));
        uint length = 1024;
        var path = new StringBuilder(1024);
        return process.Value != 0 && QueryFullProcessImageName(process.Value, 0, path, ref length) ? path.ToString() : null;
    }

    private (string Name, ImageSource? Icon) Describe(string key, nint window)
    {
        if (known.TryGetValue(key, out var value)) return value;
        string? name = null;
        ImageSource? icon = null;
        var type = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(key, 0, ref type, out var item) == 0 && item is IShellItemImageFactory factory)
        {
            if (factory.GetImage(new() { X = 96, Y = 96 }, 4, out var bitmap) == 0)
            {
                icon = Transparent(bitmap);
                DeleteObject(bitmap);
            }
            if (key.StartsWith("shell:") && item is IShellItem shell && shell.GetDisplayName(0, out var text) == 0) name = text;
            Marshal.ReleaseComObject(item);
        }
        if (name == null)
        {
            try { name = FileVersionInfo.GetVersionInfo(key).FileDescription; } catch (System.IO.IOException) { }
            if (string.IsNullOrWhiteSpace(name)) name = System.IO.Path.GetFileNameWithoutExtension(key);
        }
        return known[key] = (name, icon);
    }

    /// Copies a 32-bit icon with its alpha channel, which the WPF helper drops.
    private static BitmapSource? Transparent(nint bitmap)
    {
        if (GetObject(bitmap, Marshal.SizeOf<BitmapInfo>(), out var info) == 0) return null;
        if (info.Bits == 0 || info.BitsPixel != 32)
        {
            var plain = Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            plain.Freeze();
            return plain;
        }
        var source = BitmapSource.Create(info.Width, info.Height, 96, 96, PixelFormats.Pbgra32, null, info.Bits,
            info.WidthBytes * info.Height, info.WidthBytes);
        // The shell returns the rows bottom-up.
        var upright = new WriteableBitmap(new TransformedBitmap(source, new ScaleTransform(1, -1)));
        upright.Freeze();
        return upright;
    }

    private readonly struct Handle(nint value) : IDisposable
    {
        internal nint Value => value;
        public void Dispose() { if (value != 0) CloseHandle(value); }
    }

    [StructLayout(LayoutKind.Sequential)] private struct IntSize { internal int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo { internal int Type, Width, Height, WidthBytes; internal ushort Planes, BitsPixel; internal nint Bits; }
    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory { [PreserveSig] int GetImage(IntSize size, int flags, out nint bitmap); }
    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        [PreserveSig] int BindToHandler(nint context, ref Guid handler, ref Guid type, out nint result);
        [PreserveSig] int GetParent(out nint parent);
        [PreserveSig] int GetDisplayName(uint kind, [MarshalAs(UnmanagedType.LPWStr)] out string name);
    }

    private delegate bool WindowCallback(nint window, nint context);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, nint context);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(nint parent, WindowCallback callback, nint context);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll", EntryPoint = "GetWindowTextLengthW")] private static extern int GetWindowTextLength(nint window);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(nint window, int index);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint window, uint command);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint pid);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);
    [DllImport("kernel32.dll")] private static extern nint OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
    [DllImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(nint process, uint flags, StringBuilder path, ref uint length);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetApplicationUserModelId(nint process, ref uint length, StringBuilder id);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(string path, nint context, ref Guid type,
        [MarshalAs(UnmanagedType.IUnknown)] out object? item);
    [DllImport("gdi32.dll", EntryPoint = "GetObjectW")] private static extern int GetObject(nint item, int size, out BitmapInfo info);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint item);
}
