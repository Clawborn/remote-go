using System.IO;
using System.Windows;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace RemoteGo;

internal static class Program
{
    private const string Instance = @"Local\RemoteGo.Desktop", ShowRequest = @"Local\RemoteGo.Show";

    [STAThread]
    private static int Main(string[] arguments)
    {
        if (arguments is ["--self-test", var folder]) return SelfTest.Run(folder);
        if (arguments is ["--audio-test"]) return SelfTest.RunAudio();
        using var instance = new Mutex(true, Instance, out var first);
        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowRequest);
        if (!first)
        {
            show.Set();
            return 0;
        }
        var app = CreateApp();
        var config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RemoteGo", "settings.json");
        var settings = Settings.Load(config);
        var window = new MainWindow(settings, config);
        // Raw Input needs a window handle even while the app only shows its tray icon.
        new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle();
        using var tray = new Tray(window, settings);
        ThreadPool.RegisterWaitForSingleObject(show, (_, _) => app.Dispatcher.BeginInvoke(tray.Open), null, -1, false);
        SystemEvents.SessionSwitch += (_, e) =>
        {
            if (e.Reason == SessionSwitchReason.SessionLock) app.Dispatcher.BeginInvoke(window.Controller.Reset);
        };
        SystemEvents.PowerModeChanged += (_, e) =>
        {
            if (e.Mode == PowerModes.Suspend) app.Dispatcher.BeginInvoke(window.Controller.Reset);
        };
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category == UserPreferenceCategory.General) app.Dispatcher.BeginInvoke(() => Look.Apply());
        };
        app.SessionEnding += (_, _) => window.ReallyClosing = true;
        window.Start();
        if (!arguments.Contains(Startup.Argument)) window.Show();
        var updates = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromHours(1) };
        updates.Tick += (_, _) => window.CheckUpdates(true);
        updates.Start();
        window.CheckUpdates(true);
        app.Run();
        window.Stop();
        return 0;
    }

    internal static Application CreateApp()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Look.Apply();
        app.Resources.MergedDictionaries.Add(new() { Source = new("pack://application:,,,/RemoteGo;component/Theme.xaml") });
        using var strings = typeof(Program).Assembly.GetManifestResourceStream("RemoteGo.English.json")!;
        Strings.Load(strings);
        return app;
    }
}

/// Starts Remote Go in the tray when the person signs in.
internal static class Startup
{
    internal const string Argument = "--tray";
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "RemoteGo";
    private static string Command => $"\"{Environment.ProcessPath}\" {Argument}";

    internal static bool Enabled
    {
        get { using var key = Registry.CurrentUser.OpenSubKey(Key); return key?.GetValue(Name) as string == Command; }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(Key);
            if (value) key.SetValue(Name, Command);
            else key.DeleteValue(Name, false);
        }
    }
}

internal sealed class Tray : IDisposable
{
    private readonly MainWindow window;
    private readonly Settings settings;
    private readonly Forms.NotifyIcon icon = new() { Visible = true };

    internal Tray(MainWindow window, Settings settings)
    {
        this.window = window;
        this.settings = settings;
        using var stream = Application.GetResourceStream(new("pack://application:,,,/RemoteGo.ico")).Stream;
        icon.Icon = new(stream, Forms.SystemInformation.SmallIconSize);
        icon.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) Open(); };
        icon.ContextMenuStrip = new();
        icon.ContextMenuStrip.Opening += (_, e) => { Fill(); e.Cancel = false; };
        window.ModeChanged += Update;
        window.IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is true || settings.TrayHintShown || window.ReallyClosing) return;
            settings.TrayHintShown = true;
            icon.ShowBalloonTip(4000, "Remote Go", Strings.Text("窗口已收起，遥控器继续可用。点托盘图标重新打开。"), Forms.ToolTipIcon.None);
        };
        Update();
    }

    internal void Open()
    {
        window.Show();
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        Output.ClaimForeground();
        window.Activate();
    }

    private string Status => Strings.Text(window.Controller.Listening switch
    {
        VoiceOutput.Source.Remote => "遥控器正在收音",
        VoiceOutput.Source.Computer => "电脑正在收音",
        _ => !settings.Enabled ? "Remote Go 已暂停" : window.Controller.Connections > 0 ? "Remote Go 已启动" : "待机 · 等待遥控器连接"
    });

    private void Update() => icon.Text = Status.StartsWith("Remote Go") ? Status : "Remote Go · " + Status;

    private void Fill()
    {
        var items = icon.ContextMenuStrip!.Items;
        items.Clear();
        items.Add(new Forms.ToolStripMenuItem(Status) { Enabled = false });
        items.Add(new Forms.ToolStripSeparator());
        items.Add(Strings.Text("打开 %@", "Remote Go"), null, (_, _) => Open());
        items.Add(Strings.Text(settings.Enabled ? "暂停改键" : "启用 Remote Go"), null, (_, _) => window.Controller.SetEnabled(!settings.Enabled));
        items.Add(new Forms.ToolStripMenuItem(Strings.Text("登录时在托盘启动"), null, (_, _) => window.ToggleStartup()) { Checked = Startup.Enabled });
        items.Add(new Forms.ToolStripSeparator());
        items.Add(Strings.Text("检查更新…"), null, (_, _) => window.CheckUpdates(false));
        items.Add(new Forms.ToolStripSeparator());
        items.Add(Strings.Text("退出 %@", "Remote Go"), null, (_, _) =>
        {
            window.ReallyClosing = true;
            window.Close();
            Application.Current.Shutdown();
        });
    }

    public void Dispose()
    {
        icon.Visible = false;
        icon.Dispose();
    }
}
