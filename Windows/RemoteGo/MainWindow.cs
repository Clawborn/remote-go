using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Microsoft.Win32;
using Path = System.IO.Path;

namespace RemoteGo;

/// The settings window. Layout and wording follow the macOS app.
internal sealed class MainWindow : Window
{
    private readonly Settings settings;
    private readonly string config;
    private readonly Controller controller;
    private readonly RawRemote raw = new();
    private readonly BitmapImage artwork = new();
    private readonly Dictionary<ButtonId, Hotspot> hotspots = new();
    private KeyboardHook? mediaFilter;
    private ButtonId? selection = ButtonId.Voice;
    private string? editingApp;
    private AppEntry[] outputs = [];
    private bool building, checkingUpdates;
    private KeyRecorder? recorder;
    private object? recordingFor;
    internal bool ReallyClosing { get; set; }
    internal Controller Controller => controller;
    /// Tray text and menus need a refresh.
    internal event Action? ModeChanged;

    // Parts that change without a rebuild
    private readonly Ellipse connectionDot = new() { Width = 6, Height = 6, Margin = new(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
    private TextBlock connectionText = new(), sidebarHint = new(), keyName = new(), keyAction = new(), footerText = new(), lastText = new();
    private TextBlock? voiceText;
    private CheckBox goSwitch = new(), pointerSwitch = new();
    private Button learnButton = new(), lastButton = new();
    private Border keyIcon = new();
    private StackPanel details = new();
    private Border notice = new();

    internal MainWindow(Settings settings, string config)
    {
        this.settings = settings;
        this.config = config;
        Strings.English = settings.English;
        controller = new(settings);
        artwork.BeginInit();
        artwork.StreamSource = typeof(MainWindow).Assembly.GetManifestResourceStream("RemoteGo.Remote.png");
        artwork.CacheOption = BitmapCacheOption.OnLoad;
        artwork.EndInit();

        Title = "Remote Go";
        Icon = BitmapFrame.Create(new Uri("pack://application:,,,/RemoteGo.ico"));
        Width = 976;
        Height = 800;
        MinWidth = 836;
        MinHeight = 680;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        UseLayoutRounding = true;
        this.Paint(BackgroundProperty, "Canvas").Paint(ForegroundProperty, "Ink").Paint(FontFamilyProperty, "TextFont");

        raw.Edge += controller.Input;
        raw.Connection += count => { controller.SetConnections(count); UpdateMediaFilter(); };
        controller.Changed += Refresh;
        controller.Saved += Save;
        controller.Learned += Select;
        SourceInitialized += (_, _) =>
        {
            var source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)!;
            source.AddHook(Receive);
            Look.Caption(this);
            if (!raw.Start(source.Handle)) controller.Report("Windows 无法注册 HID 输入");
        };
        Activated += (_, _) => LoadOutputs();
        Deactivated += (_, _) => StopRecording();
        Closing += (_, e) =>
        {
            StopRecording();
            if (ReallyClosing) return;
            e.Cancel = true;
            Hide();
        };
        LoadOutputs();
        if (!settings.VoiceOutputChosen && settings.VoiceOutput == null) settings.VoiceOutput = VoiceOutput.Loopback(outputs)?.Id;
        Build();
    }

    internal void Start()
    {
        controller.Start();
        UpdateMediaFilter();
    }

    internal void Stop()
    {
        mediaFilter?.Dispose();
        controller.Dispose();
    }

    private nint Receive(nint window, int message, nint w, nint l, ref bool handled)
    {
        if (message == RawRemote.InputMessage) raw.Receive(l);
        if (message == RawRemote.DeviceMessage) raw.DeviceChanged(w, l);
        return 0;
    }

    private void UpdateMediaFilter()
    {
        var wanted = settings.Enabled && controller.Connections > 0;
        if (wanted == (mediaFilter != null)) return;
        mediaFilter?.Dispose();
        mediaFilter = wanted ? new((key, _) => RemoteMediaKeys.ShouldDrop(key, raw.Touched)) : null;
    }

    private static string T(string key, params string[] arguments) => Strings.Text(key, arguments);

    private void Save()
    {
        try { settings.Save(config); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { controller.Report(error.Message); }
    }

    // Layout

    internal void Build()
    {
        var root = new DockPanel();
        void Dock_(UIElement element, Dock side) { DockPanel.SetDock(element, side); root.Children.Add(element); }
        Dock_(Header(), Dock.Top);
        Dock_(Look.Line(), Dock.Top);
        notice = new Border().Paint(Border.BackgroundProperty, "AccentTint");
        Dock_(notice, Dock.Top);
        Dock_(Footer(), Dock.Bottom);
        Dock_(Look.Line(), Dock.Bottom);
        var body = new Grid();
        body.ColumnDefinitions.Add(new() { Width = new(40, GridUnitType.Star), MinWidth = 300, MaxWidth = 400 });
        body.ColumnDefinitions.Add(new() { Width = new(1) });
        body.ColumnDefinitions.Add(new() { Width = new(60, GridUnitType.Star) });
        body.Children.Add(Sidebar());
        var divider = new Rectangle().Paint(Shape.FillProperty, "Line");
        Grid.SetColumn(divider, 1);
        body.Children.Add(divider);
        details = new StackPanel { Margin = new(28), MaxWidth = 600 };
        var scroll = new ScrollViewer { Content = details, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        Grid.SetColumn(scroll, 2);
        body.Children.Add(scroll);
        root.Children.Add(body);
        Content = root;
        RefreshNotice();
        RefreshDetails();
        Refresh();
    }

    private UIElement Header()
    {
        var bar = new DockPanel { Margin = new(24, 14, 24, 14), LastChildFill = false };
        var icon = new Image { Source = Icon, Width = 34, Height = 34, Margin = new(0, 0, 12, 0) };
        RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
        bar.Children.Add(icon);
        bar.Children.Add(Look.Label("Remote Go", 19, weight: FontWeights.SemiBold));

        var right = new StackPanel { Orientation = Orientation.Horizontal };
        connectionText = Look.Label("", 11, weight: FontWeights.Medium);
        (connectionDot.Parent as Panel)?.Children.Remove(connectionDot);
        var pill = new Border
        {
            CornerRadius = new(13), Padding = new(10, 5, 10, 6), VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { connectionDot, connectionText } }
        }.Paint(Border.BackgroundProperty, "Pill");
        right.Children.Add(pill);

        goSwitch = Switch("Go", T("启用 Remote Go"), on => { controller.SetEnabled(on); });
        goSwitch.Margin = new(20, 0, 0, 0);
        right.Children.Add(goSwitch);
        right.Children.Add(new Rectangle { Width = 1, Height = 22, Margin = new(16, 0, 16, 0) }.Paint(Shape.FillProperty, "Line"));
        pointerSwitch = Switch(new StackPanel { Orientation = Orientation.Horizontal,
            Children = { Icons.Cursor(13), Look.Label(T("飞鼠模式")) } }, T("飞鼠模式"), controller.SetPointer);
        pointerSwitch.ToolTip = T("信源键长按 1 秒");
        ToolTipService.SetShowOnDisabled(pointerSwitch, true);
        right.Children.Add(pointerSwitch);

        var globe = IconButton(Icons.Glyph(Icons.Globe, 16, "Secondary"), settings.English ? "简体中文" : "English", () =>
        {
            settings.English = Strings.English = !settings.English;
            Save();
            Build();
            ModeChanged?.Invoke();
        });
        globe.ToolTip = T("切换界面语言");
        globe.Margin = new(14, 0, 2, 0);
        right.Children.Add(globe);
        Button gear = null!;
        gear = IconButton(Icons.Glyph(Icons.Gear, 15, "Accent"), T("设置"), () => OpenMenu(gear, SettingsMenu()));
        right.Children.Add(gear);
        DockPanel.SetDock(right, Dock.Right);
        bar.Children.Add(right);
        return bar;
    }

    private IEnumerable<object> SettingsMenu()
    {
        yield return Item(T(checkingUpdates ? "正在检查更新…" : "检查更新…"), () => CheckUpdates(false), enabled: !checkingUpdates);
        yield return Item(T("自动检查更新"), () => { settings.CheckUpdates = !settings.CheckUpdates; Save(); ModeChanged?.Invoke(); },
            settings.CheckUpdates);
        yield return Item(T("登录时在托盘启动"), ToggleStartup, Startup.Enabled);
        yield return new Separator();
        yield return Item(T("蓝牙设置…"), () => controller.Open("ms-settings:bluetooth"));
        yield return Item(T("复制诊断信息"), CopyDiagnostics);
    }

    internal void ToggleStartup()
    {
        try { Startup.Enabled = !Startup.Enabled; }
        catch (Exception error) { controller.Report(new("无法更改登录启动 · %@", error.Message)); }
        ModeChanged?.Invoke();
    }

    private UIElement Sidebar()
    {
        var panel = new DockPanel { Margin = new(24) };
        void Add(FrameworkElement element, Dock side) { DockPanel.SetDock(element, side); panel.Children.Add(element); }
        var heading = new DockPanel();
        learnButton = IconButton(Icons.Waves(13), "", () => controller.SetLearning(!controller.Learning));
        learnButton.Width = learnButton.Height = 28;
        DockPanel.SetDock(learnButton, Dock.Right);
        heading.Children.Add(learnButton);
        heading.Children.Add(Look.Label(T("Chromecast 遥控器"), weight: FontWeights.Bold));
        Add(heading, Dock.Top);
        sidebarHint = Look.Label("", 12, "Secondary");
        sidebarHint.Margin = new(0, 2, 0, 12);
        Add(sidebarHint, Dock.Top);

        keyIcon = new Border { Width = 32, Height = 32, CornerRadius = new(8), Margin = new(0, 0, 11, 0) }.Paint(Border.BackgroundProperty, "AccentTint");
        keyName = Look.Label("", 12, weight: FontWeights.SemiBold);
        keyAction = Look.Label("", 11, "Secondary");
        keyAction.Margin = new(0, 3, 0, 0);
        var summary = new DockPanel { Margin = new(0, 16, 0, 0) };
        summary.Children.Add(keyIcon);
        summary.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { keyName, keyAction } });
        Add(summary, Dock.Bottom);
        Add(Look.Line(new(0, 12, 0, 0)), Dock.Bottom);

        panel.Children.Add(new Border { CornerRadius = new(16), Padding = new(0, 12, 0, 12), Child = Picture() }
            .Paint(Border.BackgroundProperty, "Stage"));
        return new Border { Child = panel }.Paint(Border.BackgroundProperty, "Sidebar");
    }

    private UIElement Picture()
    {
        // Pixel coordinates of the bundled 388 x 1080 image, with room for the side buttons.
        var canvas = new Canvas { Width = 510, Height = 1080 };
        const double left = (510 - 436) / 2.0;
        var image = new Image { Source = artwork, Width = 388, Height = 1080,
            Effect = new DropShadowEffect { BlurRadius = 60, ShadowDepth = 18, Direction = 270, Opacity = 0.16 } };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        Canvas.SetLeft(image, left);
        canvas.Children.Add(image);
        hotspots.Clear();
        foreach (var key in RemoteButtons.Keys)
        {
            var spot = new Hotspot(key);
            spot.Click += (_, _) => Select(key.Id);
            spot.MouseEnter += (_, _) => spot.Render(selection == key.Id, controller.Pressed.Contains(key.Id));
            spot.MouseLeave += (_, _) => spot.Render(selection == key.Id, controller.Pressed.Contains(key.Id));
            Canvas.SetLeft(spot, left + key.X - key.Width / 2);
            Canvas.SetTop(spot, key.Y - key.Height / 2);
            canvas.Children.Add(spot);
            hotspots[key.Id] = spot;
        }
        AutomationProperties.SetName(canvas, T("Chromecast 遥控器正面按键图"));
        return new Viewbox { Child = canvas, MaxHeight = 520 };
    }

    private UIElement Footer()
    {
        var bar = new DockPanel { Margin = new(24, 10, 24, 11), LastChildFill = true };
        var icon = Icons.Glyph(Icons.Info, 13, "Secondary");
        icon.Margin = new(0, 0, 9, 0);
        bar.Children.Add(icon);
        lastText = Look.Label("", 11);
        lastButton = new Button { Content = lastText, Padding = new(4, 1, 4, 2) }.Paint(StyleProperty, "Plain");
        lastButton.Click += (_, _) => { if (controller.Last is { } last) Select(last); };
        DockPanel.SetDock(lastButton, Dock.Right);
        bar.Children.Add(lastButton);
        footerText = Look.Label("", 11, "Secondary");
        bar.Children.Add(footerText);
        return bar;
    }

    // State

    internal void Select(ButtonId id)
    {
        StopRecording();
        controller.SetLearning(false);
        selection = id;
        RefreshDetails();
        Refresh();
    }

    private Message FooterStatus()
    {
        if (controller.Connections == 0 && !controller.Learning)
            return settings.Enabled ? "待机 · 等待遥控器连接" : "遥控器未连接 · 可先配置按键";
        if (controller.Pointer) return "飞鼠模式 · 长按信源退出";
        return controller.Status.Key == "Remote Go 已启动" ? "Remote Go 已启动 · 未配置的遥控器按键暂停" : controller.Status;
    }

    internal void Refresh()
    {
        building = true;
        goSwitch.IsChecked = settings.Enabled;
        pointerSwitch.IsChecked = controller.Pointer;
        pointerSwitch.IsEnabled = settings.Enabled;
        building = false;
        connectionDot.Paint(Shape.FillProperty, controller.Connections > 0 ? "Green" : "Orange");
        connectionText.Text = T(controller.Connections > 0 ? "已连接" : "未连接");
        sidebarHint.Text = T(controller.Learning ? "按下实体键以定位" : "点选图上的按键进行编辑");
        learnButton.Content = controller.Learning ? Icons.Glyph(Icons.Cancel, 13, "Secondary") : Icons.Waves(13);
        learnButton.ToolTip = T(controller.Learning ? "取消" : "学习按键");
        AutomationProperties.SetName(learnButton, T(controller.Learning ? "取消" : "学习按键"));
        foreach (var (id, spot) in hotspots)
        {
            spot.Render(selection == id, controller.Pressed.Contains(id));
            spot.Describe(T(id.Label), ActionTitle(id));
        }
        keyIcon.Child = selection == ButtonId.Voice ? Icons.Glyph(Icons.Microphone, 16, "Accent") : Icons.Remote(17);
        keyName.Text = selection is { } key ? T(key.Label) : T("选择一个按键");
        keyAction.Text = selection is { } chosen ? ActionTitle(chosen) : T("点选图上的按键进行编辑");
        footerText.Text = FooterStatus().ToString();
        footerText.ToolTip = footerText.Text;
        lastButton.IsEnabled = controller.Last != null;
        lastText.Text = controller.Last is { } last ? T("最近按键  ") + T(last.Label) : T("尚未收到按键");
        lastText.Paint(TextBlock.ForegroundProperty, controller.Last == null ? "Tertiary" : "Accent");
        if (voiceText != null)
        {
            voiceText.Text = controller.VoiceStatus?.ToString() ?? "";
            voiceText.Visibility = voiceText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        UpdateMediaFilter();
        if (shownPreset != settings.ActiveId) RefreshDetails();
        ModeChanged?.Invoke();
    }

    private Rule EditorRule(ButtonId id) => settings.Active.Get(id, editingApp);

    private string ActionTitle(ButtonId id)
    {
        if (id == ButtonId.Power) return T("切换启用改键");
        if (id == ButtonId.Voice) return Keys.Format(settings.VoiceShortcut);
        var rule = EditorRule(id);
        return rule.Action == Actions.Key ? rule.Stroke is { } stroke ? Keys.Format(stroke) : T("键盘快捷键") : T(Actions.Title(rule.Action));
    }

    // Details

    private string? shownPreset;

    internal void RefreshDetails()
    {
        shownPreset = settings.ActiveId;
        voiceText = null;
        details.Children.Clear();
        var heading = new DockPanel();
        var saved = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center,
            Children = { Icons.Circled(Icons.Done, 12, "Secondary"), Look.Label(T("自动保存"), 11, "Secondary") } };
        ((TextBlock)saved.Children[1]).Margin = new(7, 0, 0, 1);
        DockPanel.SetDock(saved, Dock.Right);
        heading.Children.Add(saved);
        heading.Children.Add(Look.Label(T("按键设置"), 18, weight: FontWeights.SemiBold));
        details.Children.Add(heading);

        // Preset
        details.Children.Add(Caption(T("当前预设"), 18));
        var presetRow = new DockPanel();
        Button more = null!;
        more = IconButton(Icons.Circled(Icons.More, 17, "Accent"), T("管理预设"), () => OpenMenu(more, PresetMenu()));
        more.ToolTip = T("管理预设");
        more.Margin = new(7, 0, -2, 0);
        DockPanel.SetDock(more, Dock.Right);
        presetRow.Children.Add(more);
        presetRow.Children.Add(Picker(T("当前预设"), settings.Presets.Select(preset => (preset.Id, T(preset.Name))), settings.ActiveId,
            id => { StopRecording(); controller.SwitchPreset(id); RefreshDetails(); Refresh(); }, large: true));
        details.Children.Add(presetRow);
        details.Children.Add(Look.Line(new(0, 20, 0, 0)));

        // App
        var appCaption = new DockPanel { Margin = new(0, 14, 0, 4) };
        var add = IconButton(Icons.Glyph(Icons.Add, 12, "Accent"), T("添加应用…"), AddApp);
        add.ToolTip = T("添加应用…");
        add.Margin = new(0, 0, -4, 0);
        DockPanel.SetDock(add, Dock.Right);
        appCaption.Children.Add(add);
        appCaption.Children.Add(Look.Label(T("按应用改键"), 11, "Secondary", FontWeights.Medium));
        details.Children.Add(appCaption);
        details.Children.Add(Picker(T("按应用改键"), settings.KnownApps.Select(app => (app.Id, T(app.Name))).Prepend(("", T("默认映射"))),
            editingApp ?? "", id => { StopRecording(); editingApp = id.Length == 0 ? null : id; RefreshDetails(); Refresh(); }, large: true));

        if (selection == ButtonId.Power) PowerCard();
        else if (selection == ButtonId.Voice) VoiceCard();
        else if (selection is { } id)
        {
            ButtonCard(id);
            if (id == ButtonId.Home) HomeCard();
        }
    }

    private StackPanel Card()
    {
        var content = new StackPanel();
        details.Children.Add(new Border { Child = content, CornerRadius = new(12), Padding = new(18), Margin = new(0, 20, 0, 0) }
            .Paint(Border.BackgroundProperty, "Card"));
        return content;
    }

    private static TextBlock Note(string text)
    {
        var note = Look.Label(text, 12, "Secondary", wrap: true);
        note.Margin = new(0, 11, 0, 0);
        note.LineHeight = 18;
        return note;
    }

    private static TextBlock Caption(string text, double top)
    {
        var label = Look.Label(text, 11, "Secondary", FontWeights.Medium);
        label.Margin = new(0, top, 0, 8);
        return label;
    }

    private static DockPanel Row(string label, FrameworkElement control, double top = 9, bool fill = false)
    {
        var row = new DockPanel { Margin = new(0, top, 0, 0), MinHeight = 24, LastChildFill = fill };
        var text = Look.Label(label);
        if (fill) text.Margin = new(0, 0, 10, 0);
        row.Children.Add(text);
        if (!fill) DockPanel.SetDock(control, Dock.Right);
        row.Children.Add(control);
        return row;
    }

    private void PowerCard()
    {
        var card = Card();
        card.Children.Add(Look.Label(T("电源"), 20, weight: FontWeights.SemiBold));
        var text = Look.Label(T("按一下暂停改键，再按一下恢复。暂停期间只有电源键可用。"), wrap: true);
        text.Margin = new(0, 12, 0, 0);
        card.Children.Add(text);
        card.Children.Add(Note(T("如果电源键只发红外信号，电脑收不到。可用「学习按键」确认。")));
    }

    private void VoiceCard()
    {
        var card = Card();
        card.Children.Add(Look.Label(T("语音键"), 20, weight: FontWeights.SemiBold));
        card.Children.Add(Row(T("语音快捷键"), ShortcutButton("voice", settings.VoiceShortcut, chord => settings.VoiceShortcut = chord), 12));
        card.Children.Add(Row(T("快捷键模式"), Picker(T("快捷键模式"), [("hold", T("按住说话")), ("toggle", T("点按开始或结束"))],
            settings.HoldToTalk ? "hold" : "toggle", mode => EditVoice(() => settings.HoldToTalk = mode == "hold")), fill: true));
        if (settings.HoldToTalk)
        {
            var row = new DockPanel { Margin = new(0, 9, 0, 0), MinHeight = 24, LastChildFill = false };
            var box = new CheckBox { Content = T("双击语音键"), IsChecked = settings.DoubleTapShortcut != null, VerticalAlignment = VerticalAlignment.Center };
            box.Click += (_, _) => EditVoice(() => settings.DoubleTapShortcut =
                box.IsChecked == true ? new('H', KeyMods.Windows) : null);
            row.Children.Add(box);
            if (settings.DoubleTapShortcut is { } chord)
            {
                var button = ShortcutButton("double", chord, value => settings.DoubleTapShortcut = value);
                DockPanel.SetDock(button, Dock.Right);
                row.Children.Add(button);
            }
            card.Children.Add(row);
        }
        var devices = outputs.Select(device => (device.Id, device.Name)).Prepend(("", T("使用电脑麦克风"))).ToList();
        if (settings.VoiceOutput is { } saved && outputs.All(device => device.Id != saved)) devices.Add((saved, T("已选设备未连接")));
        card.Children.Add(Row(T("遥控器麦克风"), Picker(T("遥控器麦克风"), devices, settings.VoiceOutput ?? "", id =>
        {
            settings.VoiceOutputChosen = true;
            controller.SetVoiceDevice(id.Length == 0 ? null : id);
            RefreshDetails();
        }), fill: true));
        var name = settings.VoiceOutput is { } output ? VoiceOutput.MicrophoneName(output) : null;
        card.Children.Add(Note(settings.VoiceOutput != null && name == null ? T("这个设备没有对应的录音端，听写软件收不到遥控器的声音。") : name == null
            ? T("在听写软件里设成相同的快捷键。现在由电脑麦克风收音。")
            : T("在听写软件里设成相同的快捷键，麦克风选 %@。", name)));
        voiceText = Note("");
        card.Children.Add(voiceText);

        if (VoiceOutput.Loopback(outputs) != null) return;
        var setup = Card();
        setup.Children.Add(new StackPanel { Orientation = Orientation.Horizontal,
            Children = { Icons.Glyph(Icons.Microphone, 14), new Border { Width = 8 }, Look.Label(T("设置遥控器麦克风"), 12, weight: FontWeights.Medium) } });
        setup.Children.Add(Note(T("Windows 需要一个虚拟声卡，才能把遥控器的声音交给听写软件。可以安装免费的 VB-CABLE，装好后重启电脑。")));
        var get = new Button { Content = T("获取 VB-CABLE…"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 10, 0, 0) };
        get.Click += (_, _) => controller.Open("https://vb-audio.com/Cable/");
        setup.Children.Add(get);
        var hint = Look.Label(T("仅使用按键时，无需安装。"), 11, "Secondary");
        hint.Margin = new(0, 10, 0, 0);
        setup.Children.Add(hint);
    }

    private void EditVoice(Action change)
    {
        StopRecording();
        controller.Reset();
        change();
        Save();
        RefreshDetails();
        Refresh();
    }

    private void ButtonCard(ButtonId id)
    {
        var rule = EditorRule(id);
        var scoped = editingApp != null;
        var overridden = scoped && settings.Active.Override(id, editingApp) != null;
        var editable = !scoped || overridden;
        var card = Card();

        var title = new DockPanel();
        void Link(string text, string color, Action action)
        {
            var link = new Button { Content = Look.Label(text, 13, color), VerticalAlignment = VerticalAlignment.Center }.Paint(StyleProperty, "Plain");
            link.Click += (_, _) => action();
            link.Margin = new(0, 0, -5, 0);
            DockPanel.SetDock(link, Dock.Right);
            title.Children.Add(link);
        }
        if (overridden) Link(T("恢复默认"), "Accent", () => Remove(id));
        else if (scoped && rule.Action == Actions.Key) Link(T("自定义快捷键"), "Accent", () => SetRule(rule));
        else if (!scoped && rule.Action != Actions.None) Link(T("清除映射"), "Secondary", () => Remove(id));
        var current = Look.Label(scoped && !overridden ? T("沿用默认 · %@", ActionTitle(id)) : ActionTitle(id), 12, "Secondary");
        current.Margin = new(0, 4, 0, 0);
        title.Children.Add(new StackPanel { Children = { Look.Label(T(id.Label), 20, weight: FontWeights.SemiBold), current } });
        card.Children.Add(title);

        var grid = new Grid { Margin = new(0, 2, 0, 0) };
        grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        void Field(string label, FrameworkElement control)
        {
            grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
            var text = Look.Label(label);
            text.Margin = new(0, 10, 15, 0);
            control.Margin = new(0, 10, 0, 0);
            Grid.SetRow(text, grid.RowDefinitions.Count - 1);
            Grid.SetRow(control, grid.RowDefinitions.Count - 1);
            Grid.SetColumn(control, 1);
            grid.Children.Add(text);
            grid.Children.Add(control);
        }
        if (rule.Action != Actions.None && editable)
        {
            var name = new TextBox { Text = rule.Name == id.Label ? T(id.Label) : rule.Name };
            AutomationProperties.SetName(name, T("显示名称"));
            name.TextChanged += (_, _) =>
            {
                if (name.Text.Trim().Length == 0) return;
                settings.Active.Set(EditorRule(id) with { Name = name.Text.Trim() == T(id.Label) ? id.Label : name.Text.Trim() }, editingApp);
                Save();
            };
            Field(T("显示名称"), name);
        }
        Button choose = null!;
        var chosen = scoped && !overridden ? T("沿用默认映射") : T(Actions.Title(rule.Action));
        choose = new Button { Content = Look.Label(chosen) }.Paint(StyleProperty, "Picker");
        AutomationProperties.SetName(choose, T("按下时") + " " + chosen);
        choose.Click += (_, _) => OpenMenu(choose, ActionMenu(id, scoped && !overridden ? Actions.None : rule.Action, scoped), choose.ActualWidth);
        Field(T("按下时"), choose);
        if (rule.Action == Actions.Key && editable)
        {
            var button = ShortcutButton(id, rule.Stroke, chord => settings.Active.Set(EditorRule(id).WithShortcut(chord), editingApp));
            button.HorizontalAlignment = HorizontalAlignment.Left;
            Field(T("快捷键"), button);
        }
        card.Children.Add(grid);

        foreach (var note in Notes(id, rule)) card.Children.Add(Note(T(note)));
        if (id == ButtonId.Plus && rule.Action == Actions.Previous)
            card.Children.Add(CardButton(T("查看 Codex 用量"), controller.ShowUsage));
        if (rule.Action is Actions.CodexChat or Actions.ClaudeChat)
            card.Children.Add(CardButton(T("试开对话框"), () => controller.RunAgent(rule.Action, null)));
    }

    private static IEnumerable<string> Notes(ButtonId id, Rule rule)
    {
        var action = rule.Action;
        if (action == Actions.Sessions) yield return "在 Codex 或 Claude 中打开会话列表，用 ↑／↓ 选择，按确定进入。";
        if (action == Actions.Cycle) yield return "短按轮换最近 3 个 Codex 会话，并尝试聚焦输入框。";
        if (action is Actions.Next or Actions.Previous) yield return "按 Codex 左侧列表顺序移动，到首尾停止。切换后尝试聚焦对话输入框。";
        if (action is Actions.GrokNext or Actions.GrokPrevious) yield return "按 Grok Bot 左栏顺序切换会话，到首尾停止。切换后聚焦对话输入框。";
        if (id == ButtonId.Plus && action == Actions.Previous) yield return "在 Codex 前台，短按往左栏上一项，按住 1 秒显示 Codex 用量。";
        if (action == Actions.CycleAgents) yield return "在 Codex 与 Claude 间来回切换，进入各自当前会话的输入框。";
        if (action == Actions.SwitchApps)
            yield return id == ButtonId.Source ? "短按切换应用，按住 1 秒进入或退出飞鼠模式。应用列表里用方向键选择，按确定打开。"
                : "列出正在运行的 App。用方向键选择，按确定打开，按返回关闭。";
        if (action is Actions.Play or Actions.Fullscreen or Actions.YouTubePlay or Actions.Captions)
            yield return "先把视频播放器切到前台。使用网页播放器时，点一下视频区域，让快捷键发送给播放器。";
        if ((id == ButtonId.Source && action == Actions.SwitchApps) || action == Actions.Pointer)
            yield return "飞鼠模式下，方向键移动指针，确定短按左击、按住右击，音量键滚动，返回键删除文字。长按信源键 1 秒退出。";
        if (action is Actions.Raise or Actions.Lower) yield return "短按调节一次音量，按住连续调节。";
        else if (rule.HeldStroke != null) yield return "短按发送一次，长按按电脑的键盘设置连发。";
        if (action == Actions.Voice) yield return "发送语音快捷键，保留按下与松开的时长。";
        if (id == ButtonId.Mute || id == ButtonId.Source || id == ButtonId.Plus || id == ButtonId.Minus)
            yield return "如果这颗键只向电视发红外信号，电脑收不到。可用「学习按键」确认。";
    }

    private void HomeCard()
    {
        var home = settings.HomePresets;
        var card = Card();
        void Edit(HomeSwitch value) { settings.Home = value; Save(); RefreshDetails(); }
        var toggle = Switch(Look.Label(T("长按主页键切换预设")), T("长按主页键切换预设"), on => Edit(home with { Enabled = on }));
        building = true;
        toggle.IsChecked = home.Enabled;
        building = false;
        card.Children.Add(toggle);
        if (!home.Enabled) return;
        if (EditorRule(ButtonId.Home) is { } rule && (rule.HeldStroke != null || rule.Action == Actions.Voice))
            card.Children.Add(Note(T("主页键映射到键盘时，长按用于发送该键。")));
        card.Children.Add(Row(T("预设一"), Picker(T("预设一"), settings.Presets.Where(preset => preset.Id != home.SecondId)
            .Select(preset => (preset.Id, T(preset.Name))), home.FirstId, id => Edit(home with { FirstId = id })), fill: true));
        card.Children.Add(Row(T("预设二"), Picker(T("预设二"), settings.Presets.Where(preset => preset.Id != home.FirstId)
            .Select(preset => (preset.Id, T(preset.Name))), home.SecondId, id => Edit(home with { SecondId = id })), fill: true));
    }

    private void SetRule(Rule rule)
    {
        StopRecording();
        controller.Reset();
        settings.Active.Set(rule with { CodexOnly = false }, editingApp);
        Save();
        RefreshDetails();
        Refresh();
    }

    private void Remove(ButtonId id)
    {
        StopRecording();
        controller.Reset();
        settings.Active.Remove(id, editingApp);
        Save();
        RefreshDetails();
        Refresh();
    }

    private IEnumerable<object> ActionMenu(ButtonId id, string selected, bool scoped)
    {
        MenuItem Choice(string action, string title) => Item(title, () =>
        {
            if (action == Actions.None) Remove(id);
            else SetRule(EditorRule(id) with { Action = action });
        }, action == selected);
        yield return Choice(Actions.None, scoped ? T("沿用默认映射") : T(Actions.None));
        yield return new Separator();
        foreach (var (title, actions) in Actions.Groups)
        {
            var group = new MenuItem { Header = T(title) };
            foreach (var action in actions) group.Items.Add(Choice(action, T(Actions.Title(action))));
            yield return group;
        }
        yield return new Separator();
        yield return Choice(Actions.Suppress, T(Actions.Suppress));
    }

    // Controls

    private CheckBox Switch(object content, string name, Action<bool> changed)
    {
        var box = new CheckBox { Content = content, VerticalAlignment = VerticalAlignment.Center }.Paint(StyleProperty, "Switch");
        AutomationProperties.SetName(box, name);
        box.Checked += (_, _) => { if (!building) changed(true); };
        box.Unchecked += (_, _) => { if (!building) changed(false); };
        return box;
    }

    private static Button IconButton(UIElement icon, string name, Action action)
    {
        var button = new Button { Content = icon, VerticalAlignment = VerticalAlignment.Center }.Paint(StyleProperty, "Plain");
        AutomationProperties.SetName(button, name);
        button.Click += (_, _) => action();
        return button;
    }

    private static Button CardButton(string text, Action action)
    {
        var button = new Button { Content = text, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 11, 0, 0) };
        button.Click += (_, _) => action();
        return button;
    }

    private static Button Picker(string name, IEnumerable<(string Id, string Title)> options, string selected, Action<string> choose, bool large = false)
    {
        var items = options.ToList();
        var title = items.Find(item => item.Id == selected).Title ?? "";
        var button = new Button { Content = Look.Label(title), Height = large ? 29 : 24 }.Paint(StyleProperty, "Picker");
        AutomationProperties.SetName(button, $"{name} {title}");
        button.Click += (_, _) => OpenMenu(button, items.Select(item => Item(item.Title, () => choose(item.Id), item.Id == selected)), button.ActualWidth);
        return button;
    }

    private static MenuItem Item(string title, Action action, bool isChecked = false, bool enabled = true)
    {
        var item = new MenuItem { Header = title, IsChecked = isChecked, IsEnabled = enabled };
        item.Click += (_, _) => action();
        return item;
    }

    private static void OpenMenu(Button owner, IEnumerable<object> items, double width = 0)
    {
        var menu = new ContextMenu { PlacementTarget = owner, Placement = PlacementMode.Bottom, MinWidth = width, MaxHeight = 460,
            HorizontalOffset = width > 0 ? -6 : 0 };
        foreach (var item in items) menu.Items.Add(item);
        owner.ContextMenu = menu;
        menu.Closed += (_, _) => owner.ContextMenu = null;
        menu.IsOpen = true;
    }

    private Button ShortcutButton(object target, Shortcut? current, Action<Shortcut> save)
    {
        var recording = recordingFor?.Equals(target) == true;
        var button = new Button { Content = recording ? T("请按快捷键…") : current is { } chord ? Keys.Format(chord) : T("请按快捷键…") };
        button.Click += (_, _) =>
        {
            if (recording) { StopRecording(); RefreshDetails(); return; }
            StopRecording();
            controller.Reset();
            controller.Recording = true;
            recordingFor = target;
            recorder = new(chord => Dispatcher.BeginInvoke(() =>
            {
                if (recordingFor?.Equals(target) != true) return;
                StopRecording();
                if (chord is { } value) { save(value); Save(); }
                RefreshDetails();
                Refresh();
            }));
            RefreshDetails();
        };
        return button;
    }

    private void StopRecording()
    {
        if (recorder == null) return;
        recorder.Dispose();
        recorder = null;
        recordingFor = null;
        controller.Recording = false;
        Dispatcher.BeginInvoke(RefreshDetails);
    }

    private void LoadOutputs()
    {
        AppEntry[] found;
        try { found = VoiceOutput.Devices(); }
        catch (Exception) { found = []; }
        if (found.SequenceEqual(outputs)) return;
        outputs = found;
        if (selection == ButtonId.Voice && IsLoaded) RefreshDetails();
    }

    // Presets

    private IEnumerable<object> PresetMenu()
    {
        yield return Item(T("复制为新预设…"), () => NamePreset("复制预设", "复制当前的整套按键配置。", T("%@ 副本", settings.Active.Name),
            name => AddPreset(name, settings.Active.Rules, settings.Active.AppRules)));
        yield return Item(T("新建空白预设…"), () => NamePreset("新建空白预设", "输入这套按键配置的名称。", "", name => AddPreset(name, [], new())));
        yield return Item(T("重命名…"), () => NamePreset("重命名预设", "输入这套按键配置的名称。", settings.Active.Name, name =>
            settings.Presets[settings.Presets.IndexOf(settings.Active)] = settings.Active with { Name = name }, settings.Active.Id),
            enabled: !settings.Active.IsBuiltIn);
        yield return new Separator();
        yield return Item(T("导入预设…"), ImportPreset);
        yield return Item(T("导出当前预设…"), ExportPreset);
        yield return new Separator();
        yield return Item(T("删除此预设…"), DeletePreset, enabled: !settings.Active.IsBuiltIn);
    }

    private void NamePreset(string title, string text, string initial, Action<string> save, string? ignoring = null)
    {
        var dialog = new Dialog(this, T(title), T(text), T("保存"), T("取消"), initial);
        if (dialog.ShowDialog() != true) return;
        var name = dialog.Input.Trim();
        if (name.Length == 0 || settings.Presets.Any(preset => preset.Id != ignoring && (preset.Name == name || T(preset.Name) == name)))
        {
            new Dialog(this, T("这个名称无法保存"), T("请输入非空、且与现有预设不重复的名称。"), T("关闭")).ShowDialog();
            return;
        }
        controller.Reset();
        save(name);
        Save();
        controller.Report(new("已保存预设「%@」", name));
        RefreshDetails();
    }

    private void AddPreset(string name, List<Rule> rules, Dictionary<string, List<Rule>> appRules, bool activate = true)
    {
        var preset = new Preset(Guid.NewGuid().ToString(), name, [.. rules], appRules.ToDictionary(pair => pair.Key, pair => pair.Value.ToList()));
        settings.Presets.Add(preset);
        if (activate) settings.ActiveId = preset.Id;
    }

    private void DeletePreset()
    {
        var preset = settings.Active;
        if (preset.IsBuiltIn) return;
        if (new Dialog(this, T("删除「%@」？", preset.Name), T("这套预设的按键配置将被删除。"), T("删除"), T("取消")).ShowDialog() != true) return;
        controller.Reset();
        settings.Presets.Remove(preset);
        settings.ActiveId = Settings.CodingId;
        Save();
        RefreshDetails();
        Refresh();
    }

    private void ImportPreset()
    {
        var picker = new OpenFileDialog { Title = T("从文件导入预设"), Filter = "Remote Go|*.remote-go.json;*.json" };
        if (picker.ShowDialog(this) != true) return;
        PresetFile file;
        try { file = PresetFile.Read(picker.FileName); }
        catch (Exception error) when (error is IOException or InvalidDataException or JsonException or UnauthorizedAccessException)
        {
            controller.Report("无法导入，请选择有效的 Remote Go 预设文件");
            return;
        }
        if (new Dialog(this, T("预览导入的预设"), T("导入后可在预设列表中选择使用。"), T("导入预设"), T("取消"), preview: Preview(file)).ShowDialog() != true) return;
        var name = file.Name;
        for (var i = 2; settings.Presets.Any(preset => preset.Name == name); i++) name = $"{file.Name} {i}";
        settings.CustomApps.AddRange(file.AppsToRegister(settings.KnownApps));
        AddPreset(name, file.Rules, file.AppRules, activate: false);
        Save();
        controller.Report(new("已导入预设「%@」· 请从预设列表选择", name));
        RefreshDetails();
    }

    private UIElement Preview(PresetFile file)
    {
        var list = new StackPanel { Margin = new(12, 4, 12, 12) };
        list.Children.Add(Look.Label(file.Name, 14, weight: FontWeights.SemiBold));
        void Section(string title, List<Rule> rules)
        {
            list.Children.Add(Caption(title, 12));
            foreach (var rule in rules)
                list.Children.Add(Row(T(rule.Id.Label), Look.Label(rule.Id == ButtonId.Power ? T("切换启用改键")
                    : rule.Action == Actions.Key && rule.Stroke is { } stroke ? Keys.Format(stroke) : T(Actions.Title(rule.Action)), color: "Secondary"), 0));
        }
        Section(T(file.Rules.Count == 0 ? "没有默认按键映射" : "默认映射"), file.Rules);
        foreach (var (app, rules) in file.AppRules.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            Section(T(settings.KnownApps.Concat(file.Applications).FirstOrDefault(known => known.Id == app)?.Name ?? app), rules);
        return new Border { CornerRadius = new(8), Height = 240, Margin = new(0, 12, 0, 0),
            Child = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } }.Paint(Border.BackgroundProperty, "Card");
    }

    private void ExportPreset()
    {
        var preset = settings.Active;
        var name = string.Concat(T(preset.Name).Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c));
        var picker = new SaveFileDialog { Title = T("导出当前预设"), Filter = "Remote Go|*.remote-go.json", FileName = name + ".remote-go.json" };
        if (picker.ShowDialog(this) != true) return;
        try
        {
            var apps = settings.KnownApps.Where(app => preset.AppRules.ContainsKey(app.Id)).ToList();
            File.WriteAllText(picker.FileName, JsonSerializer.Serialize(
                new PresetFile(PresetFile.FileFormat, 1, preset.Name, preset.Rules, preset.AppRules, apps), Settings.Json));
            controller.Report(new("已导出预设「%@」", preset.Name));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { controller.Report("无法导出预设"); }
    }

    private void AddApp()
    {
        var picker = new OpenFileDialog { Title = T("选择要单独改键的应用"), Filter = "Windows|*.exe",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) };
        if (picker.ShowDialog(this) != true) return;
        var name = Path.GetFileNameWithoutExtension(picker.FileName);
        if (AgentApps.ApplicationId(name) is not { } id) { controller.Report("无法识别该应用"); return; }
        if (settings.KnownApps.All(app => app.Id != id)) settings.CustomApps.Add(new(id, name));
        editingApp = id;
        Save();
        RefreshDetails();
    }

    // Updates and diagnostics

    private void RefreshNotice()
    {
        var tag = settings.AvailableUpdate;
        notice.Visibility = Updates.IsNewer(tag) ? Visibility.Visible : Visibility.Collapsed;
        if (notice.Visibility != Visibility.Visible) return;
        var row = new DockPanel { Margin = new(24, 8, 24, 8) };
        var later = new Button { Content = T("稍后") }.Paint(StyleProperty, "Plain");
        later.Click += (_, _) => { settings.AvailableUpdate = null; Save(); RefreshNotice(); ModeChanged?.Invoke(); };
        var view = new Button { Content = T("查看更新…"), Margin = new(0, 0, 8, 0) };
        view.Click += (_, _) => controller.Open($"{Updates.ReleasesPage}/tag/{tag}");
        DockPanel.SetDock(later, Dock.Right);
        DockPanel.SetDock(view, Dock.Right);
        row.Children.Add(later);
        row.Children.Add(view);
        row.Children.Add(Look.Label(T("有新版本：%@", tag!), 12));
        notice.Child = row;
    }

    internal async void CheckUpdates(bool automatic)
    {
        if (checkingUpdates || (automatic && (!settings.CheckUpdates || DateTimeOffset.Now - settings.LastUpdateCheck < TimeSpan.FromDays(1)))) return;
        checkingUpdates = true;
        try
        {
            var release = await Updates.Latest();
            settings.LastUpdateCheck = DateTimeOffset.Now;
            settings.AvailableUpdate = Updates.IsNewer(release?.Tag) ? release!.Tag : null;
            Save();
            RefreshNotice();
            if (automatic) return;
            if (settings.AvailableUpdate == null)
            {
                new Dialog(this, T("已是最新正式版"), T("当前版本：%@", Updates.Current.ToString()), T("关闭")).ShowDialog();
                return;
            }
            var notes = release!.Notes.Length > 1200 ? release.Notes[..1200] + "…" : release.Notes;
            if (new Dialog(this, T("发现新版本 %@", release.Tag.TrimStart('v')), T("下载后退出 Remote Go，用新版文件夹替换原来的。预设保存在本机，会继续保留。")
                + (notes.Length > 0 ? "\n\n" + notes : ""), T("打开 GitHub 下载页…"), T("稍后")).ShowDialog() == true) controller.Open(release.Page);
        }
        catch (Exception error) when (error is System.Net.Http.HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            if (automatic) return;
            var text = error.Message.StartsWith("GitHub") ? error.Message : "请检查网络连接后重试，也可以直接打开发布页。";
            if (new Dialog(this, T("暂时无法检查更新"), T(text), T("打开 GitHub 发布页…"), T("关闭")).ShowDialog() == true) controller.Open(Updates.ReleasesPage);
        }
        finally
        {
            checkingUpdates = false;
            ModeChanged?.Invoke();
        }
    }

    internal string Diagnostics() => string.Join(Environment.NewLine,
    [
        $"Remote Go {Updates.Current} · {Environment.OSVersion.Version} · {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}",
        $"HID collections: {controller.Connections} · enabled: {settings.Enabled}",
        $"Voice: {controller.VoiceStatus?.Key ?? "-"} · capabilities: {controller.VoiceCapabilities ?? "-"}",
        $"Loopback: {VoiceOutput.Loopback(outputs)?.Name ?? "-"} · in use: {controller.Listening}",
        "Reports (latest last):", .. raw.Log.DefaultIfEmpty("none")
    ]);

    private void CopyDiagnostics()
    {
        try { Clipboard.SetText(Diagnostics()); controller.Report("已复制诊断信息"); }
        catch (System.Runtime.InteropServices.COMException error) { controller.Report(error.Message); }
    }

    /// One key on the remote picture.
    private sealed class Hotspot : Button
    {
        private readonly PhysicalKey key;
        private readonly Border shape;
        private readonly System.Windows.Shapes.Path? mark;

        internal Hotspot(PhysicalKey key)
        {
            this.key = key;
            Width = key.Width;
            Height = key.Height;
            this.Paint(StyleProperty, "Hotspot");
            var data = key.Mark switch
            {
                "↑" => "M0,10 L10,0 L20,10", "↓" => "M0,0 L10,10 L20,0", "←" => "M10,0 L0,10 L10,20", "→" => "M0,0 L10,10 L0,20",
                "+" => "M12,0 V24 M0,12 H24", "−" => "M0,0 H24", _ => null
            };
            if (data != null)
                mark = new() { Data = Geometry.Parse(data), StrokeThickness = 3.6, StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            shape = new Border { CornerRadius = new(IsSide ? 15 : key.Width / 2), Child = mark };
            Content = shape;
        }

        private bool IsSide => key.X > 388;

        internal void Render(bool selected, bool pressed)
        {
            var color = pressed ? Color.FromRgb(52, 199, 89) : Color.FromRgb(66, 122, 235);
            var lit = selected || pressed || IsMouseOver || IsKeyboardFocused;
            shape.Background = lit ? new SolidColorBrush(color) { Opacity = pressed ? 0.38 : 0.22 }
                : new SolidColorBrush(Colors.White) { Opacity = IsSide ? 0.93 : 0 };
            shape.BorderThickness = new(selected || pressed ? 6 : 2.4);
            shape.BorderBrush = lit ? new SolidColorBrush(color) : IsSide ? new SolidColorBrush(Colors.Black) { Opacity = 0.2 } : Brushes.Transparent;
            if (mark != null) mark.Stroke = lit ? new SolidColorBrush(color) : new SolidColorBrush(Colors.Black) { Opacity = 0.65 };
        }

        internal void Describe(string name, string action)
        {
            ToolTip = $"{name} · {action}";
            AutomationProperties.SetName(this, name);
            AutomationProperties.SetHelpText(this, action);
        }
    }
}

/// A small modal with a title, text and up to two buttons.
internal sealed class Dialog : Window
{
    private readonly TextBox? input;
    internal string Input => input?.Text ?? "";

    internal Dialog(Window owner, string title, string text, string accept, string? cancel = null, string? initial = null, UIElement? preview = null)
    {
        if (owner.IsVisible) Owner = owner;
        WindowStartupLocation = owner.IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
        Title = "Remote Go";
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = !owner.IsVisible;
        SizeToContent = SizeToContent.WidthAndHeight;
        this.Paint(BackgroundProperty, "Canvas").Paint(ForegroundProperty, "Ink").Paint(FontFamilyProperty, "TextFont");
        SourceInitialized += (_, _) => Look.Caption(this);
        var body = new StackPanel { Margin = new(24, 20, 24, 20), Width = preview == null ? 340 : 432 };
        body.Children.Add(Look.Label(title, 15, weight: FontWeights.SemiBold, wrap: true));
        if (preview != null) body.Children.Add(preview);
        var message = Look.Label(text, 12, "Secondary", wrap: true);
        message.Margin = new(0, 10, 0, 0);
        body.Children.Add(message);
        if (initial != null)
        {
            input = new TextBox { Text = initial, Margin = new(0, 12, 0, 0) };
            body.Children.Add(input);
            Loaded += (_, _) => { input.Focus(); input.SelectAll(); };
        }
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 18, 0, 0) };
        if (cancel != null) buttons.Children.Add(new Button { Content = cancel, IsCancel = true, MinWidth = 72, Margin = new(0, 0, 8, 0) });
        var confirm = new Button { Content = accept, IsDefault = true, IsCancel = cancel == null, MinWidth = 72 }.Paint(StyleProperty, "Primary");
        confirm.Click += (_, _) => DialogResult = true;
        buttons.Children.Add(confirm);
        body.Children.Add(buttons);
        Content = body;
    }
}
