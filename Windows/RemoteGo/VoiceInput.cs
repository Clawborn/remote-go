using System.IO;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Storage.Streams;

namespace RemoteGo;

/// Feeds the loopback device that dictation apps use as their microphone.
/// The remote's audio goes first. While another app listens and the remote is silent, the PC microphone is passed on,
/// so the same dictation app keeps working from the keyboard.
internal sealed class VoiceOutput : IDisposable
{
    internal enum Source { None, Remote, Computer }
    private static readonly string[] LoopbackNames = ["CABLE Input", "Remote Go Mic", "VB-Audio", "Virtual Cable", "VoiceMeeter Input"];
    private readonly BufferedWaveProvider remote = new(new WaveFormat(16000, 16, 1))
        { BufferDuration = TimeSpan.FromSeconds(2), DiscardOnBufferOverflow = true };
    private readonly Thread worker;
    private readonly AutoResetEvent wake = new(false);
    private volatile string? device;
    private volatile bool remoteWanted, disposed;
    private WasapiOut? player;
    private WasapiCapture? microphone;
    private Source route;
    private string? routeDevice;
    private long retryAt;
    internal event Action<Source, string?>? Changed;

    internal VoiceOutput()
    {
        worker = new(Run) { IsBackground = true, Name = "Remote Go audio" };
        worker.Start();
    }

    internal string? Device { get => device; set { device = value; wake.Set(); } }

    internal bool RemoteActive
    {
        get => remoteWanted;
        set
        {
            if (value && !remoteWanted) remote.ClearBuffer();
            remoteWanted = value;
            wake.Set();
        }
    }

    internal void Receive(byte[] samples)
    {
        if (remoteWanted && samples.Length > 0) remote.AddSamples(samples, 0, samples.Length);
    }

    internal static AppEntry[] Devices()
    {
        using var enumerator = new MMDeviceEnumerator();
        return enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active)
            .Select(device => { using (device) return new AppEntry(device.ID, device.FriendlyName); }).ToArray();
    }

    internal static AppEntry? Loopback(IEnumerable<AppEntry> devices) => LoopbackNames
        .Select(name => devices.FirstOrDefault(device => device.Name.Contains(name, StringComparison.OrdinalIgnoreCase)))
        .FirstOrDefault(device => device != null);

    private void Run()
    {
        while (!disposed)
        {
            try
            {
                var target = device;
                var next = target == null ? Source.None : remoteWanted ? Source.Remote
                    : IsListening(target) ? Source.Computer : Source.None;
                if ((next != route || target != routeDevice) && Environment.TickCount64 >= retryAt) Switch(next, target);
            }
            catch (Exception error)
            {
                Stop();
                route = Source.None;
                retryAt = Environment.TickCount64 + 1000;
                Changed?.Invoke(Source.None, error.Message);
            }
            wake.WaitOne(150);
        }
        Stop();
    }

    private void Switch(Source next, string? target)
    {
        Stop();
        route = next;
        routeDevice = target;
        if (next != Source.None)
        {
            using var enumerator = new MMDeviceEnumerator();
            IWaveProvider audio = remote;
            if (next == Source.Computer)
            {
                var input = ComputerMicrophone(enumerator, target!);
                if (input == null) { Changed?.Invoke(Source.None, null); return; }
                microphone = new WasapiCapture(input, true, 20);
                var buffer = new BufferedWaveProvider(microphone.WaveFormat)
                    { BufferDuration = TimeSpan.FromMilliseconds(500), DiscardOnBufferOverflow = true };
                microphone.DataAvailable += (_, data) => buffer.AddSamples(data.Buffer, 0, data.BytesRecorded);
                audio = buffer;
            }
            player = new WasapiOut(enumerator.GetDevice(target), AudioClientShareMode.Shared, true, 40);
            player.Init(audio);
            microphone?.StartRecording();
            player.Play();
        }
        Changed?.Invoke(next, null);
    }

    private void Stop()
    {
        try { microphone?.StopRecording(); } catch (Exception) { }
        try { microphone?.Dispose(); } catch (Exception) { }
        try { player?.Dispose(); } catch (Exception) { }
        microphone = null;
        player = null;
    }

    /// The recording side of a loopback pair belongs to the same adapter as its playback side.
    private static MMDevice? RecordingSide(MMDeviceEnumerator enumerator, string output)
    {
        using var playback = enumerator.GetDevice(output);
        var adapter = playback.DeviceFriendlyName;
        return enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active)
            .FirstOrDefault(input => input.DeviceFriendlyName == adapter);
    }

    /// The name to pick as the microphone in a dictation app.
    internal static string? MicrophoneName(string output)
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using var input = RecordingSide(enumerator, output);
            return input?.FriendlyName;
        }
        catch (System.Runtime.InteropServices.COMException) { return null; }
    }

    private static bool IsListening(string output)
    {
        using var enumerator = new MMDeviceEnumerator();
        // Only a loopback adapter may be fed. A real headset also pairs a playback and a recording side.
        using var playback = enumerator.GetDevice(output);
        if (Loopback([new(output, playback.FriendlyName)]) == null) return false;
        using var input = RecordingSide(enumerator, output);
        if (input == null) return false;
        var sessions = input.AudioSessionManager.Sessions;
        for (var i = 0; sessions != null && i < sessions.Count; i++)
        {
            using var session = sessions[i];
            if (session.State == NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateActive) return true;
        }
        return false;
    }

    private static MMDevice? ComputerMicrophone(MMDeviceEnumerator enumerator, string output)
    {
        using var loopback = RecordingSide(enumerator, output);
        bool Usable(MMDevice input) => input.ID != loopback?.ID && Loopback([new(input.ID, input.FriendlyName)]) == null
            && !input.FriendlyName.Contains("CABLE Output", StringComparison.OrdinalIgnoreCase);
        if (enumerator.HasDefaultAudioEndpoint(DataFlow.Capture, Role.Console))
        {
            var input = enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console);
            if (Usable(input)) return input;
        }
        return enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active).FirstOrDefault(Usable);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        wake.Set();
        worker.Join(2000);
    }
}

/// Keeps the remote's Bluetooth voice service connected. The packets themselves are handled by AtvvSession.
internal sealed class VoiceInput : IDisposable
{
    private static Guid Uuid(int id) => new($"ab5e000{id}-5a21-4f05-bc7d-af01f617b664");
    private readonly CancellationTokenSource shutdown = new();
    private readonly System.Windows.Threading.DispatcherTimer watchdog = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly SemaphoreSlim writes = new(1);
    private readonly AtvvSession session = new();
    private BluetoothLEDevice? device;
    private GattDeviceService? service;
    private GattCharacteristic? tx, audio, control;
    private bool disposed, connecting;
    private long connectedAt;
    private SynchronizationContext? ui;
    internal event Action<string>? Status;
    internal event Action<bool>? Button { add => session.Button += value; remove => session.Button -= value; }
    internal event Action<byte[]>? Samples { add => session.Samples += value; remove => session.Samples -= value; }
    internal event Action? Interrupted { add => session.Interrupted += value; remove => session.Interrupted -= value; }
    internal string? Capabilities => session.Capabilities;

    internal VoiceInput()
    {
        session.Send += Send;
        session.Status += message => Status?.Invoke(message);
    }

    internal void Capture(bool value) => session.Capture(value, Environment.TickCount64);

    internal void Start()
    {
        if (ui != null) return;
        ui = SynchronizationContext.Current ?? throw new InvalidOperationException("UI context is required.");
        watchdog.Tick += (_, _) => Tick();
        watchdog.Start();
        _ = Reconnect(shutdown.Token);
    }

    private async Task Reconnect(CancellationToken cancel)
    {
        while (!cancel.IsCancellationRequested)
        {
            try
            {
                if (device == null)
                {
                    var found = await DeviceInformation.FindAllAsync(
                        BluetoothLEDevice.GetDeviceSelectorFromPairingState(true));
                    if (cancel.IsCancellationRequested) return;
                    var match = found.FirstOrDefault(item => item.Name.Contains("Chromecast", StringComparison.OrdinalIgnoreCase)
                        && item.Name.Contains("Remote", StringComparison.OrdinalIgnoreCase));
                    if (match != null) await Connect(match, cancel);
                }
            }
            catch (Exception error) when (!cancel.IsCancellationRequested)
            {
                Disconnect();
                Status?.Invoke($"ATVV · {error.Message}");
            }
            catch (Exception) when (cancel.IsCancellationRequested) { return; }

            try { await Task.Delay(2500, cancel); }
            catch (OperationCanceledException) { return; }
        }
    }

    private async Task Connect(DeviceInformation info, CancellationToken cancel)
    {
        connecting = true;
        try
        {
            device = await BluetoothLEDevice.FromIdAsync(info.Id);
            if (disposed) { Disconnect(); return; }
            if (device == null) return;
            var services = await device.GetGattServicesForUuidAsync(Uuid(1), BluetoothCacheMode.Uncached);
            if (cancel.IsCancellationRequested) return;
            if (services.Status != GattCommunicationStatus.Success || services.Services.Count == 0)
                throw new IOException("ATVV service was not found.");
            service = services.Services[0];
            foreach (var extra in services.Services.Skip(1)) extra.Dispose();
            var characteristics = await service.GetCharacteristicsAsync(BluetoothCacheMode.Uncached);
            if (cancel.IsCancellationRequested) return;
            if (characteristics.Status != GattCommunicationStatus.Success)
                throw new IOException("ATVV characteristics are unavailable.");
            tx = characteristics.Characteristics.FirstOrDefault(item => item.Uuid == Uuid(2));
            audio = characteristics.Characteristics.FirstOrDefault(item => item.Uuid == Uuid(3));
            control = characteristics.Characteristics.FirstOrDefault(item => item.Uuid == Uuid(4));
            if (tx == null || audio == null || control == null) throw new IOException("ATVV channels are incomplete.");
            control.ValueChanged += Changed;
            audio.ValueChanged += Changed;
            await Subscribe(control);
            if (cancel.IsCancellationRequested) return;
            await Subscribe(audio);
            if (cancel.IsCancellationRequested) return;
            device.ConnectionStatusChanged += ConnectionChanged;
            connectedAt = Environment.TickCount64;
            await Write([0x0a, 1, 0, 0, 3, 3]);
        }
        finally { connecting = false; }
    }

    private static async Task Subscribe(GattCharacteristic characteristic)
    {
        var mode = characteristic.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Notify)
            ? GattClientCharacteristicConfigurationDescriptorValue.Notify
            : GattClientCharacteristicConfigurationDescriptorValue.Indicate;
        if (await characteristic.WriteClientCharacteristicConfigurationDescriptorAsync(mode) != GattCommunicationStatus.Success)
            throw new IOException("ATVV notification subscription failed.");
    }

    private void ConnectionChanged(BluetoothLEDevice sender, object args)
    {
        ui?.Post(_ =>
        {
            if (device == sender && sender.ConnectionStatus == BluetoothConnectionStatus.Disconnected) Disconnect();
        }, null);
    }

    private void Changed(GattCharacteristic sender, GattValueChangedEventArgs args)
    {
        if (args.CharacteristicValue.Length is 0 or > 2048) return;
        using var reader = DataReader.FromBuffer(args.CharacteristicValue);
        var bytes = new byte[reader.UnconsumedBufferLength];
        reader.ReadBytes(bytes);
        ui?.Post(_ =>
        {
            if (disposed) return;
            if (sender == control) session.Control(bytes, Environment.TickCount64);
            else if (sender == audio) session.Audio(bytes, Environment.TickCount64);
        }, null);
    }

    private void Tick()
    {
        var now = Environment.TickCount64;
        if (!connecting && device != null && !session.Ready && now - connectedAt > 10000)
        {
            Disconnect();
            Status?.Invoke("遥控器语音连接超时，正在重试");
        }
        session.Tick(now);
    }

    private async void Send(byte[] bytes)
    {
        try { await Write(bytes); }
        catch (Exception) when (disposed) { }
        catch (Exception error) { Disconnect(); Status?.Invoke($"ATVV · {error.Message}"); }
    }

    private async Task Write(byte[] bytes)
    {
        var characteristic = tx;
        if (characteristic == null) return;
        await writes.WaitAsync();
        try
        {
            if (tx != characteristic || disposed) return;
            using var writer = new DataWriter();
            writer.WriteBytes(bytes);
            var option = characteristic.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Write)
                ? GattWriteOption.WriteWithResponse : GattWriteOption.WriteWithoutResponse;
            if (await characteristic.WriteValueAsync(writer.DetachBuffer(), option) != GattCommunicationStatus.Success
                && tx == characteristic && !disposed) throw new IOException("The remote rejected the ATVV command.");
        }
        finally { writes.Release(); }
    }

    private void Disconnect()
    {
        tx = null;
        if (control != null) control.ValueChanged -= Changed;
        if (audio != null) audio.ValueChanged -= Changed;
        if (device != null) device.ConnectionStatusChanged -= ConnectionChanged;
        control = audio = null;
        service?.Dispose();
        service = null;
        device?.Dispose();
        device = null;
        session.Disconnect();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        shutdown.Cancel();
        watchdog.Stop();
        Disconnect();
    }
}
