using System.IO;
using System.Buffers.Binary;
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

internal sealed class VoiceInput : IDisposable
{
    private static Guid Uuid(int id) => new($"ab5e000{id}-5a21-4f05-bc7d-af01f617b664");
    private readonly CancellationTokenSource shutdown = new();
    private readonly System.Windows.Threading.DispatcherTimer watchdog = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly SemaphoreSlim writes = new(1);
    private readonly AtvvDecoder decoder = new();
    private BluetoothLEDevice? device;
    private GattDeviceService? service;
    private GattCharacteristic? tx, audio, control;
    private VoiceFormat? format;
    private byte? stream, press;
    private bool wanted, opening, disposed, connecting;
    private long lastPacket, lastPing, pressedAt;
    private SynchronizationContext? ui;
    internal event Action<bool>? Button;
    internal event Action<string>? Status;
    internal event Action<byte[]>? Samples;
    internal event Action? Interrupted;
    internal bool Ready => format != null;
    internal string? Capabilities { get; private set; }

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
            lastPacket = Environment.TickCount64;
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
            if (sender == control || (sender == audio && format == null && VoiceFormat.Read(bytes) != null))
                ReceiveControl(bytes);
            else if (sender == audio && stream != null && format is { } available)
            {
                lastPacket = Environment.TickCount64;
                Samples?.Invoke(decoder.Convert(bytes, available));
            }
        }, null);
    }

    private void ReceiveControl(byte[] bytes)
    {
        if (bytes[0] == 0x0b)
        {
            format = VoiceFormat.Read(bytes);
            Capabilities = Convert.ToHexString(bytes);
            Status?.Invoke(format == null ? "遥控器音频格式不兼容" : "遥控器语音已连接");
            if (wanted) Request();
            return;
        }

        // The remote is already streaming when it reports the button, so note the stream before anyone asks for one.
        var pressing = bytes.Length >= 4 && bytes[0] == 4 && bytes[1] == 3 && press == null;
        if (bytes is [4, ..] && stream == null && format is { } available
            && (!available.Modern ? opening : bytes.Length >= 4 && bytes[2] is 1 or 2 && (opening || bytes[1] is 1 or 3)))
        {
            opening = false;
            stream = available.Modern ? bytes[3] : (byte)0;
            decoder.Reset(available.Modern ? bytes[2] : available.Codec);
            lastPing = lastPacket = Environment.TickCount64;
        }
        if (pressing)
        {
            press = bytes[3];
            pressedAt = lastPing = Environment.TickCount64;
            Button?.Invoke(true);
        }
        if (bytes is [4, ..] && !wanted) stream = null;
        if (bytes is [0, 2, ..])
        {
            // Letting go ends this stream. Hands-free dictation asks for a new one.
            stream = null;
            opening = false;
            ReleaseButton();
            if (wanted) Request();
            return;
        }

        switch (bytes[0])
        {
            case 0x08:
                if (wanted) Request();
                break;
            case 0x00:
                stream = null;
                opening = false;
                if (wanted && bytes is not [0, 4, ..]) Interrupted?.Invoke();
                break;
            case 0x0a when stream != null && format?.Modern == true && bytes.Length >= 7 && bytes[1] is 1 or 2:
                decoder.Synchronize(bytes[1], BinaryPrimitives.ReadInt16BigEndian(bytes.AsSpan(4)), bytes[6]);
                break;
            case 0x0c:
                stream = null;
                opening = false;
                if (wanted) Interrupted?.Invoke();
                break;
        }
    }

    internal void Capture(bool value)
    {
        wanted = value;
        if (value) Request();
        else if ((opening || stream.HasValue) && format is { } available)
        {
            Send(available.Close(stream.GetValueOrDefault()));
            opening = false;
            stream = null;
        }
    }

    private void Request()
    {
        if (opening || stream != null || format is not { } available) return;
        opening = true;
        lastPacket = Environment.TickCount64;
        Send(available.Open);
    }

    private void Tick()
    {
        var now = Environment.TickCount64;
        if (!connecting && device != null && format == null && now - lastPacket > 10000)
        {
            Disconnect();
            Status?.Invoke("遥控器语音连接超时，正在重试");
        }
        else if (press != null && !wanted && now - pressedAt >= 45000)
            ReleaseButton();

        if ((opening && now - lastPacket > 4000) || (stream != null && now - lastPacket > 2500))
        {
            Capture(false);
            Interrupted?.Invoke();
            Status?.Invoke("遥控器音频已中断");
        }
        if (format?.Modern == true && (stream ?? press) is byte id && now - lastPing >= 2500)
        {
            lastPing = now;
            Send([0x0e, id]);
        }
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

    private void ReleaseButton()
    {
        if (!press.HasValue) return;
        press = null;
        Button?.Invoke(false);
    }

    private void Disconnect()
    {
        var wasConnected = device != null || wanted;
        wanted = opening = false;
        format = null;
        stream = null;
        tx = null;
        if (control != null) control.ValueChanged -= Changed;
        if (audio != null) audio.ValueChanged -= Changed;
        if (device != null) device.ConnectionStatusChanged -= ConnectionChanged;
        control = audio = null;
        service?.Dispose();
        service = null;
        device?.Dispose();
        device = null;
        ReleaseButton();
        if (wasConnected) Interrupted?.Invoke();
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
