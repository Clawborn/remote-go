using System.Diagnostics;
using System.Drawing;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace RemoteGo;

/// Turns remote buttons into actions. Timing and behavior follow the macOS app.
internal sealed class Controller : IDisposable
{
    private const long IdleLimit = 30 * 60 * 1000, VoiceLimit = 30 * 60 * 1000;
    private static readonly Shortcut Backspace = new(0x08);
    private readonly Settings settings;
    private readonly Output output = new();
    private readonly VoiceOutput voiceOutput = new();
    private readonly VoiceInput voice = new();
    private readonly AgentApps apps = new();
    private readonly Dictionary<ButtonId, Press> presses = new();
    private readonly DispatcherTimer timer = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(15) };
    private readonly DispatcherTimer idle = new() { Interval = TimeSpan.FromSeconds(30) };
    private readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
    private readonly PointerIndicator indicator = new();
    private readonly Banner banner = new();
    internal readonly AppSwitcher Switcher = new();
    private long lastActivity = Environment.TickCount64, lastTick;
    private (double X, double Y) remainder;
    private bool agentBusy, usageBusy, disposed;

    // Dictation
    private Action? voiceRelease;
    private Shortcut? toggled;
    private long? voiceDown, voiceTapped, audioStopAt, sessionEndsAt;

    internal bool Pointer { get; private set; }
    internal bool Learning { get; private set; }
    internal bool Recording { get; set; }
    internal bool IdlePaused { get; private set; }
    internal int Connections { get; private set; }
    internal ButtonId? Last { get; private set; }
    internal HashSet<ButtonId> Pressed { get; } = [];
    internal Message Status { get; private set; } = "遥控器未连接 · 可先配置按键";
    internal Message? VoiceStatus { get; private set; }
    internal VoiceOutput.Source Listening { get; private set; }
    internal string? VoiceCapabilities => voice.Capabilities;
    /// Something the window shows has changed.
    internal event Action? Changed;
    internal event Action? Saved;
    internal event Action<ButtonId>? Learned;

    private sealed class Press(long time, string? app)
    {
        internal readonly long Time = time;
        internal readonly string? App = app;
        internal long HoldAfter;
        internal Action? Tap, Hold, Release;
        internal Action? Repeat;
        internal long NextRepeat;
        internal int RepeatEvery;
        internal bool Pointer;
    }

    internal Controller(Settings settings)
    {
        this.settings = settings;
        output.Failed += () => Report("Windows 拒绝向当前窗口发送按键");
        voice.Status += message => ReportVoice(message);
        voice.Button += down => Input(ButtonId.Voice, down);
        voice.Interrupted += () => { if (voiceOutput.RemoteActive) { CloseToggle(); StopAudio(); } };
        voice.Samples += voiceOutput.Receive;
        voiceOutput.Changed += (source, error) => dispatcher.BeginInvoke(() =>
        {
            if (disposed) return;
            Listening = source;
            if (error != null) ReportVoice(error);
            else if (source == VoiceOutput.Source.Remote) ReportVoice("遥控器正在收音");
            else if (source == VoiceOutput.Source.Computer) ReportVoice("电脑正在收音");
            else ReportVoice(null);
        });
        timer.Tick += (_, _) => Tick();
        idle.Tick += (_, _) => PauseIfIdle();
    }

    internal void Start()
    {
        voiceOutput.Device = settings.VoiceOutput;
        voice.Start();
        idle.Start();
        Report(settings.Enabled ? "Remote Go 已启动" : "Remote Go 已暂停");
    }

    internal void Report(Message message) { Status = message; Changed?.Invoke(); }
    private void ReportVoice(Message? message) { VoiceStatus = message; Changed?.Invoke(); }

    internal void SetConnections(int count)
    {
        if (Connections == count) return;
        Connections = count;
        if (count == 0) Reset();
        Changed?.Invoke();
    }

    internal void SetEnabled(bool enabled, string pointerExit = "飞鼠已退出")
    {
        if (settings.Enabled == enabled) return;
        EndPointer(pointerExit);
        Reset();
        settings.Enabled = enabled;
        IdlePaused = false;
        lastActivity = Environment.TickCount64;
        Saved?.Invoke();
        Report(enabled ? "Remote Go 已启动" : "Remote Go 已暂停 · 按电源键恢复");
    }

    private void PauseIfIdle()
    {
        if (!settings.Enabled || Environment.TickCount64 - lastActivity < IdleLimit) return;
        if (voiceOutput.RemoteActive || toggled != null) { lastActivity = Environment.TickCount64; return; }
        SetEnabled(false);
        IdlePaused = true;
        Report("Remote Go 已暂停 · 遥控器休眠，按电源键恢复");
    }

    internal void SetLearning(bool value)
    {
        if (Learning == value) return;
        EndPointer("飞鼠已退出");
        Reset();
        Learning = value;
        Report(value ? "现在按一下要配置的遥控器按键" : "已退出按键学习");
    }

    internal void SetPointer(bool value)
    {
        if (Pointer == value) return;
        if (!value) { EndPointer("飞鼠已退出"); return; }
        if (!settings.Enabled || Learning || Recording) return;
        ReleasePresses();
        Switcher.Dismiss();
        Pointer = true;
        indicator.Begin(Strings.Text("飞鼠模式 · 长按信源退出"));
        Changed?.Invoke();
    }

    private void EndPointer(string message)
    {
        if (!Pointer) return;
        ReleasePresses();
        Pointer = false;
        indicator.End(Strings.Text(message));
        Changed?.Invoke();
    }

    internal void SwitchPreset(string id)
    {
        if (settings.Presets.All(preset => preset.Id != id)) return;
        ReleasePresses();
        settings.ActiveId = id;
        Saved?.Invoke();
        Changed?.Invoke();
    }

    internal void SetVoiceDevice(string? id)
    {
        StopDictation();
        settings.VoiceOutput = id;
        voiceOutput.Device = id;
        Saved?.Invoke();
        Changed?.Invoke();
    }

    internal void Input(ButtonId key, bool down)
    {
        if (disposed) return;
        if (!down)
        {
            var wasPressed = Pressed.Remove(key);
            if (wasPressed) lastActivity = Environment.TickCount64;
            if (key == ButtonId.Voice) EndVoice();
            if (presses.Remove(key, out var press)) Finish(press);
            if (key == ButtonId.Power && wasPressed && !Learning && !Recording) TogglePower();
            Changed?.Invoke();
            return;
        }
        if (!Pressed.Add(key)) return;
        PauseIfIdle();
        lastActivity = Environment.TickCount64;
        Last = key;
        if (Learning)
        {
            Learning = false;
            Pressed.Remove(key);
            Report(new("已识别 %@，可以编辑动作", key.Label));
            Learned?.Invoke(key);
            return;
        }
        if (key != ButtonId.Power && settings.Enabled && !Recording) Begin(key);
        Changed?.Invoke();
    }

    private void TogglePower()
    {
        var wasPointing = Pointer;
        SetEnabled(!settings.Enabled, "飞鼠已退出 · Remote Go 已暂停");
        if (!wasPointing) banner.Show([Strings.Text(settings.Enabled ? "Remote Go 已启动" : "Remote Go 已暂停")], 1.5);
    }

    private void Begin(ButtonId key)
    {
        if (key == ButtonId.Voice) { BeginVoice(); return; }
        // Any other button ends hands-free audio, unless a double press started it.
        if (toggled != null && toggled != settings.DoubleTapShortcut && voiceDown == null) StopAudio();
        var press = new Press(lastActivity, AgentApps.ForegroundApp);
        var rule = settings.Active.Active(key, press.App);
        presses[key] = press;
        timer.Start();

        if (key == ButtonId.Source && rule?.Action == Actions.SwitchApps)
        {
            OnHold(press, Gestures.LongHold, () => SetPointer(!Pointer),
                () => { if (!Switcher.Consume(ButtonId.Source)) ShowSwitcher(key); });
            return;
        }
        if (Switcher.Consume(key)) return;
        if (Pointer && BeginPointer(key, press)) return;
        if (key == ButtonId.Plus && press.App == Settings.Codex && rule?.Action == Actions.Previous)
        {
            OnHold(press, Gestures.LongHold, ShowUsage, () => Perform(rule, press));
            return;
        }
        var home = settings.HomePresets;
        if (key == ButtonId.Home && home.Enabled && home.SecondId.Length > 0
            && rule?.Action != Actions.Voice && rule?.HeldStroke == null)
        {
            OnHold(press, Gestures.HomeHold, () =>
            {
                SwitchPreset(home.Destination(settings.ActiveId));
                banner.Show([Strings.Text("已切换到 %@", settings.Active.Name)], 1.25);
            }, () => { if (rule != null && AgentApps.ForegroundApp == press.App) Perform(rule, press); });
            return;
        }
        if (rule == null) return;
        if (rule.HeldStroke is { } stroke) HoldKey(press, stroke);
        else if (rule.Action == Actions.Voice) press.Release = output.Press(settings.VoiceShortcut);
        else Perform(rule, press);
    }

    private static void OnHold(Press press, long after, Action hold, Action tap)
    {
        press.HoldAfter = after;
        press.Hold = hold;
        press.Tap = tap;
    }

    private void HoldKey(Press press, Shortcut stroke)
    {
        press.Release = output.Press(stroke);
        if (press.Release == null) return;
        press.Repeat = () => output.Repeat(stroke);
        press.NextRepeat = press.Time + 250 * (Forms.SystemInformation.KeyboardDelay + 1);
        press.RepeatEvery = (int)(1000 / (2.5 + 27.5 * Forms.SystemInformation.KeyboardSpeed / 31));
    }

    private static void Finish(Press press)
    {
        press.Release?.Invoke();
        press.Tap?.Invoke();
    }

    private void ReleasePresses()
    {
        foreach (var press in presses.Values) press.Release?.Invoke();
        presses.Clear();
    }

    // Pointer mode

    private bool BeginPointer(ButtonId key, Press press)
    {
        if (key == ButtonId.Back)
        {
            HoldKey(press, Backspace);
            return true;
        }
        if (key == ButtonId.Ok)
        {
            OnHold(press, Gestures.ClickHold, () => output.Click(right: true), () => output.Click(right: false));
            return true;
        }
        if (key == ButtonId.Plus || key == ButtonId.Minus)
        {
            var delta = key == ButtonId.Plus ? 120 : -120;
            output.Scroll(delta);
            press.Repeat = () => output.Scroll(delta);
            press.NextRepeat = press.Time + Gestures.ScrollDelay;
            press.RepeatEvery = (int)Gestures.ScrollInterval;
            return true;
        }
        if (!Gestures.IsArrow(key)) return false;
        press.Pointer = true;
        lastTick = press.Time;
        if (presses.Values.Count(item => item.Pointer) == 1)
        {
            remainder = default;
            var (x, y) = Gestures.Direction(key);
            MoveBy(x * Gestures.FirstStep, y * Gestures.FirstStep);
        }
        return true;
    }

    private void MoveBy(double x, double y)
    {
        var from = Forms.Cursor.Position;
        var scale = Overlay.ScaleAt(from);
        var target = Gestures.Clamp((from.X, from.Y), (from.X + x * scale + remainder.X, from.Y + y * scale + remainder.Y),
            [.. Forms.Screen.AllScreens.Select(screen => ((double)screen.Bounds.Left, (double)screen.Bounds.Top,
                (double)screen.Bounds.Right, (double)screen.Bounds.Bottom))]);
        var point = new Point((int)Math.Round(target.X), (int)Math.Round(target.Y));
        remainder = (target.X - point.X, target.Y - point.Y);
        if (point != from) output.Move(point);
    }

    private void Tick()
    {
        var now = Environment.TickCount64;
        TickVoice(now);
        double x = 0, y = 0;
        long longest = 0;
        foreach (var (key, press) in presses.ToArray())
        {
            if (!presses.ContainsKey(key)) continue;
            var heldFor = now - press.Time;
            if (press.Pointer && heldFor >= Gestures.PointerDelay)
            {
                var direction = Gestures.Direction(key);
                x += direction.X;
                y += direction.Y;
                longest = Math.Max(longest, heldFor);
            }
            if (press.Repeat != null && now >= press.NextRepeat)
            {
                press.NextRepeat = now + press.RepeatEvery;
                press.Repeat();
            }
            if (press.Hold is { } hold && heldFor >= press.HoldAfter)
            {
                press.Hold = press.Tap = null;
                hold();
            }
        }
        var length = Math.Sqrt(x * x + y * y);
        if (length > 0)
        {
            var distance = Gestures.PointerSpeed(longest) * Math.Min(now - lastTick, 35) / 1000;
            MoveBy(x * distance / length, y * distance / length);
        }
        lastTick = now;
        if (presses.Count == 0 && voiceDown == null && audioStopAt == null && sessionEndsAt == null) timer.Stop();
    }

    // Dictation

    private bool UsesDoubleTap => settings.HoldToTalk && settings.DoubleTapShortcut != null;

    private void BeginVoice()
    {
        if (toggled != null)
        {
            CloseToggle();
            StopAudio();
            return;
        }
        voiceDown = lastActivity;
        if (!settings.HoldToTalk) OpenToggle(settings.VoiceShortcut);
        else if (!UsesDoubleTap) voiceRelease = output.Press(settings.VoiceShortcut);
        StartAudio();
        timer.Start();
    }

    private void EndVoice()
    {
        if (voiceDown is not { } started) return;
        voiceDown = null;
        var now = Environment.TickCount64;
        var tap = now - started < Gestures.VoiceTap;
        if (!settings.HoldToTalk)
        {
            // A short press leaves dictation running until the next press.
            if (tap) return;
            CloseToggle();
            FinishAudio();
            return;
        }
        if (voiceRelease is { } release)
        {
            voiceRelease = null;
            voiceTapped = null;
            release();
            FinishAudio();
            return;
        }
        var doubleTap = UsesDoubleTap && tap && voiceTapped is { } previous && started - previous < Gestures.VoiceDoubleTap;
        voiceTapped = tap && !doubleTap ? now : null;
        if (doubleTap) OpenToggle(settings.DoubleTapShortcut!.Value);
        else StopAudio();
    }

    private void TickVoice(long now)
    {
        if (UsesDoubleTap && voiceDown is { } started && voiceRelease == null && toggled == null
            && now - started >= Gestures.VoiceTap)
            voiceRelease = output.Press(settings.VoiceShortcut);
        if (audioStopAt <= now) StopAudio();
        if (sessionEndsAt <= now)
        {
            StopDictation();
            ReportVoice("已达 30 分钟听写上限");
        }
    }

    private void OpenToggle(Shortcut shortcut) { if (output.Tap(shortcut)) toggled = shortcut; }

    private void CloseToggle()
    {
        if (toggled is { } shortcut) output.Tap(shortcut);
        toggled = null;
    }

    private void StartAudio()
    {
        audioStopAt = null;
        sessionEndsAt = Environment.TickCount64 + VoiceLimit;
        if (settings.VoiceOutput == null) return;
        voiceOutput.RemoteActive = true;
        voice.Capture(true);
    }

    /// Lets the last words reach the dictation app before the device goes quiet.
    private void FinishAudio()
    {
        voice.Capture(false);
        sessionEndsAt = null;
        audioStopAt = Environment.TickCount64 + 150;
    }

    private void StopAudio()
    {
        audioStopAt = sessionEndsAt = null;
        voice.Capture(false);
        voiceOutput.RemoteActive = false;
    }

    private void StopDictation()
    {
        voiceRelease?.Invoke();
        voiceRelease = null;
        voiceDown = voiceTapped = null;
        CloseToggle();
        StopAudio();
    }

    // Actions

    private void ShowSwitcher(ButtonId trigger)
    {
        EndPointer("飞鼠已退出");
        Switcher.Show(trigger);
    }

    private void Perform(Rule rule, Press press)
    {
        if (rule.Stroke is { } stroke) { output.Tap(stroke); return; }
        switch (rule.Action)
        {
            case Actions.Voice: output.Tap(settings.VoiceShortcut); break;
            case Actions.SwitchApps: ShowSwitcher(rule.Id); break;
            case Actions.Pointer: SetPointer(!Pointer); break;
            case Actions.YouTube: Open("https://www.youtube.com/"); break;
            case Actions.Netflix: Open("https://www.netflix.com/browse"); break;
            case Actions.Codex or Actions.Claude or Actions.CodexChat or Actions.ClaudeChat or Actions.CycleAgents
                or Actions.Sessions or Actions.Cycle or Actions.Previous or Actions.Next or Actions.GrokNext or Actions.GrokPrevious:
                RunAgent(rule.Action, press.App);
                break;
        }
    }

    internal async void RunAgent(string action, string? app)
    {
        if (agentBusy) return;
        agentBusy = true;
        try
        {
            if (action is not (Actions.Codex or Actions.Claude or Actions.CodexChat or Actions.ClaudeChat or Actions.Sessions))
                EndPointer("飞鼠已退出");
            var report = await Task.Run(() => apps.Run(action, app));
            if (!disposed && report != null) Report(report);
        }
        catch (Exception error) { if (!disposed) Report(error.Message); }
        finally { agentBusy = false; }
    }

    internal async void ShowUsage()
    {
        if (usageBusy) return;
        usageBusy = true;
        banner.Show([Strings.Text("正在读取 Codex 用量…")], 7);
        string[] lines;
        try { lines = [.. (await CodexUsage.Read()).Select(line => line.ToString())]; }
        catch (System.IO.IOException error) { lines = [Strings.Text(error.Message)]; }
        catch (Exception) { lines = [Strings.Text("暂时读不到用量，可在 Codex 设置中查看。")]; }
        usageBusy = false;
        if (!disposed) banner.Show([Strings.Text("Codex 用量"), .. lines], 5);
    }

    internal void Open(string address)
    {
        try { Process.Start(new ProcessStartInfo(address) { UseShellExecute = true })?.Dispose(); }
        catch (Exception error) { Report(error.Message); }
    }

    /// Lets go of everything, for example when the screen locks.
    internal void Reset()
    {
        EndPointer("飞鼠已退出");
        ReleasePresses();
        StopDictation();
        Switcher.Dismiss();
        Pressed.Clear();
    }

    public void Dispose()
    {
        if (disposed) return;
        Reset();
        disposed = true;
        timer.Stop();
        idle.Stop();
        voice.Dispose();
        voiceOutput.Dispose();
        indicator.Close();
        banner.Close();
    }
}
