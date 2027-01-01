using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace RemoteGo;

/// Runs the app with simulated remote buttons on a real desktop, and saves pictures of each screen.
/// It needs no remote. Bluetooth, Raw Input and sound are outside its reach.
internal static class SelfTest
{
    private static readonly List<string> results = [];
    private static string folder = "";
    private static bool failed;

    internal static int Run(string output)
    {
        folder = Directory.CreateDirectory(output).FullName;
        var app = Program.CreateApp();
        app.DispatcherUnhandledException += (_, e) => { Check("no unhandled error: " + e.Exception, false); e.Handled = true; app.Shutdown(); };
        app.Dispatcher.BeginInvoke(async () =>
        {
            try { await Test(); }
            catch (Exception error) { Check("finished: " + error, false); }
            app.Shutdown();
        });
        app.Run();
        File.WriteAllLines(Path.Combine(folder, "results.txt"), results);
        return failed ? 1 : 0;
    }

    private static void Check(string name, bool passed)
    {
        failed |= !passed;
        results.Add((passed ? "PASS " : "FAIL ") + name);
    }

    private static async Task Press(Controller controller, ButtonId key, int milliseconds = 40)
    {
        controller.Input(key, true);
        await Task.Delay(milliseconds);
        controller.Input(key, false);
        await Task.Delay(120);
    }

    private static async Task Test()
    {
        var config = Path.Combine(folder, "settings.json");
        var settings = new Settings { CheckUpdates = false, TrayHintShown = true };
        Look.Apply(false);
        var window = new MainWindow(settings, config);
        var controller = window.Controller;
        window.Show();
        controller.Start();
        await Task.Delay(800);

        window.Select(ButtonId.Voice);
        await Picture(window, "1-voice");
        settings.HoldToTalk = true;
        settings.DoubleTapShortcut = new('H', KeyMods.Windows);
        window.Build();
        await Picture(window, "2-voice-hold");
        controller.SetConnections(1);
        controller.SetEnabled(true);
        window.Select(ButtonId.Ok);
        await Picture(window, "3-ok");
        window.Select(ButtonId.Home);
        await Picture(window, "4-home");
        settings.English = Strings.English = true;
        window.Select(ButtonId.Source);
        window.Build();
        await Picture(window, "5-english");
        Look.Apply(true);
        await Picture(window, "6-dark");
        settings.English = Strings.English = false;
        Look.Apply(false);
        window.Build();
        await Screen("7-desktop");

        // Menus and dialogs
        window.Select(ButtonId.Ok);
        await Task.Delay(200);
        var choose = Find<Button>(window).First(button => System.Windows.Automation.AutomationProperties.GetName(button).StartsWith("按下时"));
        choose.RaiseEvent(new(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        await Task.Delay(400);
        ((MenuItem)choose.ContextMenu!.Items[2]!).IsSubmenuOpen = true;
        await Screen("11-menu");
        choose.ContextMenu.IsOpen = false;
        var dialog = new Dialog(window, "复制预设", "复制当前的整套按键配置。", "保存", "取消", "Agent Coding 副本");
        dialog.Show();
        await Screen("12-dialog");
        dialog.Close();

        // Keys and pointer, against a plain window in front
        var box = new TextBox { AcceptsReturn = true, FontSize = 16 };
        int left = 0, right = 0, doubles = 0, wheel = 0;
        var target = new Window { Title = "Remote Go test", Width = 500, Height = 400, Left = 60, Top = 60, Content = box, Topmost = true };
        target.PreviewMouseLeftButtonDown += (_, e) => { left++; if (e.ClickCount == 2) doubles++; };
        target.PreviewMouseRightButtonDown += (_, e) => { right++; e.Handled = true; };
        target.PreviewMouseRightButtonUp += (_, e) => e.Handled = true;
        target.PreviewMouseWheel += (_, e) => wheel += e.Delta;
        target.Show();
        Output.ClaimForeground();
        target.Activate();
        box.Focus();
        await Task.Delay(400);
        Check("test window is in front", GetForegroundWindow() == new WindowInteropHelper(target).Handle);

        box.Text = "ab";
        box.CaretIndex = 2;
        await Press(controller, ButtonId.Ok);
        Check("OK sends Enter", box.Text.Contains('\n'));
        box.Text = "abcdefgh";
        box.CaretIndex = 8;
        await Press(controller, ButtonId.Left);
        Check($"Left moves the caret once ({box.CaretIndex})", box.CaretIndex == 7);
        await Press(controller, ButtonId.Left, 1300);
        Check($"holding Left repeats ({box.CaretIndex})", box.CaretIndex < 5);

        controller.SetPointer(true);
        await Task.Delay(200);
        await Screen("8-pointer");
        Check("pointer mode is on", controller.Pointer);
        var center = target.PointToScreen(new(200, 200));
        Forms.Cursor.Position = new((int)center.X, (int)center.Y);
        var start = Forms.Cursor.Position;
        await Press(controller, ButtonId.Right);
        var step = Forms.Cursor.Position.X - start.X;
        Check($"a tap moves the pointer a little ({step})", step is >= 5 and <= 20);
        await Press(controller, ButtonId.Right, 500);
        var moved = Forms.Cursor.Position.X - start.X - step;
        Check($"holding moves it further ({moved})", moved > step * 3);
        Forms.Cursor.Position = new((int)center.X, (int)center.Y);
        await Task.Delay(700);
        left = doubles = 0;
        await Press(controller, ButtonId.Ok);
        Check($"OK clicks ({left})", left == 1 && right == 0);
        await Press(controller, ButtonId.Ok);
        Check($"a second OK makes a double click ({doubles})", doubles == 1);
        await Press(controller, ButtonId.Ok, 800);
        Check($"holding OK right-clicks once ({right})", right == 1 && left == 2);
        await Press(controller, ButtonId.Minus);
        Check($"volume down scrolls down ({wheel})", wheel < 0);
        box.Text = "abcdefgh";
        box.CaretIndex = 8;
        box.Focus();
        await Press(controller, ButtonId.Back);
        Check($"Back deletes one character ({box.Text})", box.Text == "abcdefg" && controller.Pointer);
        await Press(controller, ButtonId.Source, 1150);
        Check("holding Input leaves pointer mode", !controller.Pointer);
        await Task.Delay(1700);

        // App switcher
        window.Activate();
        await Press(controller, ButtonId.Source);
        await Task.Delay(300);
        Check($"Input opens the app switcher ({string.Join(", ", controller.Switcher.Items.Select(item => item.Name))})", controller.Switcher.IsVisible);
        await Press(controller, ButtonId.Right);
        await Screen("9-switcher");
        if (controller.Switcher.Items.Count > 1)
        {
            var chosen = controller.Switcher.Items[controller.Switcher.Selection].Window;
            await Press(controller, ButtonId.Ok);
            await Task.Delay(300);
            Check("OK brings the chosen app to the front", GetForegroundWindow() == chosen);
        }
        Check("the switcher closes", !controller.Switcher.IsVisible);

        await Press(controller, ButtonId.Home, 700);
        Check("holding Home switches preset", settings.ActiveId == Settings.VideoId);
        await Screen("10-banner");
        await Press(controller, ButtonId.Power);
        Check("Power pauses", !settings.Enabled);
        await Press(controller, ButtonId.Power);
        Check("Power resumes", settings.Enabled);

        // Recording and the media key filter
        Shortcut? recorded = null;
        using (new KeyRecorder(value => recorded = value))
        {
            Keyboard(0x5b, false); Keyboard('H', false); Keyboard('H', true); Keyboard(0x5b, true);
            await Task.Delay(300);
        }
        Check($"records Win + H ({recorded})", recorded == new Shortcut('H', KeyMods.Windows));
        recorded = null;
        using (new KeyRecorder(value => recorded = value))
        {
            Keyboard(0xa5, false); Keyboard(0xa5, true);
            await Task.Delay(300);
        }
        Check($"records Right Alt alone ({recorded})", recorded == new Shortcut(0xa5));

        controller.SetEnabled(false);
        window.ReallyClosing = true;
        target.Close();
        window.Close();
        window.Stop();
        Check("settings survive a reload", Settings.Load(config) is { Enabled: false, ActiveId: Settings.VideoId });
    }

    private static IEnumerable<T> Find<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var inner in Find<T>(child)) yield return inner;
        }
    }

    /// Plays a tone as if it came from the remote, and listens on the recording side of the loopback device.
    internal static int RunAudio()
    {
        var loopback = VoiceOutput.Loopback(VoiceOutput.Devices());
        Console.WriteLine($"loopback: {loopback?.Name ?? "none"}");
        if (loopback == null) return 2;
        Console.WriteLine($"microphone: {VoiceOutput.MicrophoneName(loopback.Id)}");
        using var devices = new NAudio.CoreAudioApi.MMDeviceEnumerator();
        foreach (var device in devices.EnumerateAudioEndPoints(NAudio.CoreAudioApi.DataFlow.All, NAudio.CoreAudioApi.DeviceState.Active))
            Console.WriteLine($"{device.DataFlow}: {device.FriendlyName} [{device.DeviceFriendlyName}]");
        using var output = new VoiceOutput();
        var sources = new List<string>();
        output.Changed += (source, error) => sources.Add($"{source}{(error == null ? "" : ": " + error)}");
        output.Device = loopback.Id;
        var peak = 0f;
        var input = devices.EnumerateAudioEndPoints(NAudio.CoreAudioApi.DataFlow.Capture, NAudio.CoreAudioApi.DeviceState.Active)
            .First(device => device.FriendlyName.Contains("CABLE Output"));
        using var capture = new NAudio.CoreAudioApi.WasapiCapture(input);
        capture.DataAvailable += (_, data) =>
        {
            for (var i = 0; i + 3 < data.BytesRecorded; i += 4) peak = Math.Max(peak, Math.Abs(BitConverter.ToSingle(data.Buffer, i)));
        };
        capture.StartRecording();
        Thread.Sleep(1000);
        var silent = peak;
        output.RemoteActive = true;
        var phase = 0;
        for (var packet = 0; packet < 75; packet++)
        {
            var bytes = new byte[640];
            for (var i = 0; i < 320; i++) BitConverter.TryWriteBytes(bytes.AsSpan(i * 2), (short)(8000 * Math.Sin(phase++ * 2 * Math.PI * 440 / 16000)));
            output.Receive(bytes);
            Thread.Sleep(20);
        }
        var loud = peak;
        output.RemoteActive = false;
        Thread.Sleep(800);
        peak = 0;
        Thread.Sleep(500);
        Console.WriteLine($"silent {silent:F3}, remote {loud:F3}, after {peak:F3}; routes: {string.Join(" > ", sources)}");
        capture.StopRecording();
        return loud > 0.1 && silent < 0.01 && peak < 0.01 ? 0 : 1;
    }

    private static async Task Picture(Window window, string name)
    {
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        await Task.Delay(150);
        var content = (FrameworkElement)window.Content;
        var image = new RenderTargetBitmap((int)(content.ActualWidth * 2), (int)(content.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
        var visual = new DrawingVisual();
        var size = new Rect(0, 0, content.ActualWidth, content.ActualHeight);
        using (var context = visual.RenderOpen())
        {
            context.DrawRectangle(window.Background, null, size);
            context.DrawRectangle(new VisualBrush(content) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = size }, null, size);
        }
        image.Render(visual);
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(image) } };
        using var file = File.Create(Path.Combine(folder, name + ".png"));
        encoder.Save(file);
    }

    private static async Task Screen(string name)
    {
        await Task.Delay(250);
        var area = Forms.SystemInformation.VirtualScreen;
        using var image = new System.Drawing.Bitmap(area.Width, area.Height);
        using (var graphics = System.Drawing.Graphics.FromImage(image)) graphics.CopyFromScreen(area.Location, default, area.Size);
        image.Save(Path.Combine(folder, name + ".png"));
    }

    /// Types like a real keyboard, without the tag that marks Remote Go's own keys.
    private static void Keyboard(ushort key, bool up) => keybd_event((byte)key, 0, up ? 2u : 0u, 0);
    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, nuint extra);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
}
