using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;

namespace RemoteGo;

/// Colors measured from the macOS app, in light and dark.
internal static class Look
{
    internal static bool Dark { get; private set; }
    private static readonly (string Key, string Light, string Dark)[] Colors =
    [
        ("Accent", "#427AEB", "#5B8DF0"), ("AccentFill", "#3D427AEB", "#4D5B8DF0"), ("AccentTint", "#14427AEB", "#295B8DF0"),
        ("Canvas", "#ECECEC", "#282829"), ("Title", "#E4E6E5", "#323233"), ("Sidebar", "#E3E5EB", "#2A2D34"),
        ("Stage", "#F6F7FA", "#3A3D44"), ("Card", "#E1E1E1", "#353536"), ("Pill", "#DFDFDF", "#3C3C3D"),
        ("Ink", "#262626", "#E4E4E4"), ("Secondary", "#757575", "#A2A2A4"), ("Tertiary", "#A9A9A9", "#6E6E70"),
        ("Line", "#D3D3D3", "#434345"), ("Control", "#FFFFFF", "#57575A"), ("ControlHover", "#FAFAFA", "#606063"),
        ("ControlDown", "#EDEDED", "#4C4C4F"), ("ControlEdge", "#D2D2D2", "#646467"), ("Field", "#FFFFFF", "#1F1F20"),
        ("SwitchOff", "#CDCDCD", "#58585B"), ("Hover", "#12000000", "#1AFFFFFF"),
        ("Hud", "#F5F2F2F4", "#F52E2E31"), ("HudEdge", "#22000000", "#30FFFFFF"), ("Menu", "#FAFAFA", "#333336"),
        ("Green", "#34C759", "#30D158"), ("Orange", "#F7923B", "#FF9F0A")
    ];

    internal static void Apply(bool? dark = null)
    {
        Dark = dark ?? Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
            "AppsUseLightTheme", 1) is 0;
        foreach (var (key, light, night) in Colors)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(Dark ? night : light));
            brush.Freeze();
            Application.Current.Resources[key] = brush;
        }
        foreach (Window window in Application.Current.Windows) if (window is not Overlay) Caption(window);
    }

    /// Blends the system title bar into the window.
    internal static void Caption(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == 0) return;
        var dark = Dark ? 1 : 0;
        DwmSetWindowAttribute(handle, 20, ref dark, 4);
        var color = ((SolidColorBrush)Application.Current.Resources["Title"]).Color;
        var value = color.R | color.G << 8 | color.B << 16;
        DwmSetWindowAttribute(handle, 35, ref value, 4);
    }

    internal static T Paint<T>(this T element, DependencyProperty property, string key) where T : FrameworkElement
    {
        element.SetResourceReference(property, key);
        return element;
    }

    internal static TextBlock Label(string text, double size = 13, string color = "Ink", FontWeight? weight = null, bool wrap = false)
        => new TextBlock
        {
            Text = text, FontSize = size, FontWeight = weight ?? FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis
        }.Paint(TextBlock.ForegroundProperty, color);

    internal static Rectangle Line(Thickness margin = default) =>
        new Rectangle { Height = 1, Margin = margin, SnapsToDevicePixels = true }.Paint(Shape.FillProperty, "Line");

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
}

internal static class Icons
{
    internal const string Microphone = "\uE720", Globe = "\uE774", Gear = "\uE713", More = "\uE712", Info = "\uE946",
        Done = "\uE73E", Add = "\uE710", Cancel = "\uE711", Download = "\uE896", Activity = "\uE9D9";

    internal static TextBlock Glyph(string glyph, double size, string? color = null)
    {
        var icon = new TextBlock { Text = glyph, FontSize = size, VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center }.Paint(TextBlock.FontFamilyProperty, "IconFont");
        return color == null ? icon : icon.Paint(TextBlock.ForegroundProperty, color);
    }

    /// An icon in a thin circle, such as the preset menu.
    internal static Grid Circled(string glyph, double size, string color) => new()
    {
        Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center,
        Children = { new Ellipse { StrokeThickness = 1.2 }.Paint(Shape.StrokeProperty, color), Glyph(glyph, size * 0.56, color) }
    };

    internal static Path Cursor(double size) => Draw("M0,0 L0,14.5 L3.4,11.4 L5.7,16.6 L8,15.6 L5.7,10.5 L10.4,10.5 Z", size + 2, true, "Ink", new(0, 0, 8, 0));

    /// Radio waves around a dot, for learning a button.
    internal static Path Waves(double size) => Draw("M9,7 A1,1 0 1 1 9,7.01 M6.2,4.2 A4,4 0 0 0 6.2,9.8 M11.8,4.2 A4,4 0 0 1 11.8,9.8 "
        + "M3.9,2 A7.2,7.2 0 0 0 3.9,12 M14.1,2 A7.2,7.2 0 0 1 14.1,12 M1.6,0 A10.4,10.4 0 0 0 1.6,14 M16.4,0 A10.4,10.4 0 0 1 16.4,14",
        size, false, "Secondary", default);

    internal static Path Remote(double size) => Draw("M3,0 H6 A3,3 0 0 1 9,3 V15 A3,3 0 0 1 6,18 H3 A3,3 0 0 1 0,15 V3 A3,3 0 0 1 3,0 Z "
        + "M4.5,3 A2,2 0 1 1 4.49,3 M3,10.5 H3.1 M6,10.5 H6.1 M3,13.5 H3.1 M6,13.5 H6.1", size, false, "Accent", default);

    private static Path Draw(string data, double height, bool filled, string color, Thickness margin)
    {
        var path = new Path { Data = Geometry.Parse(data), Height = height, Stretch = Stretch.Uniform, Margin = margin,
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, StrokeThickness = 1.4,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        return path.Paint(filled ? Shape.FillProperty : Shape.StrokeProperty, color);
    }
}
