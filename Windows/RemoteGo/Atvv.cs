using System.Buffers.Binary;

namespace RemoteGo;

internal sealed record VoiceFormat(bool Modern, byte Codec, int FrameBytes)
{
    internal static VoiceFormat? Read(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 7 || bytes[0] != 0x0b) return null;
        var version = BinaryPrimitives.ReadUInt16BigEndian(bytes[1..]);
        if (version != 0x100 && (version != 4 || bytes.Length < 9)) return null;
        var modern = version == 0x100;
        var codecs = bytes[modern ? 3 : 4];
        var size = BinaryPrimitives.ReadUInt16BigEndian(bytes[5..]);
        if ((codecs & 3) == 0 || size <= (modern ? 0 : 6) || size > 1024) return null;
        return new(modern, (byte)((codecs & 2) != 0 ? 2 : 1), size);
    }

    internal byte[] Open => Modern ? [0x0c, 0] : [0x0c, 0, Codec];
    internal byte[] Close(byte stream) => Modern ? [0x0d, stream] : [0x0d];
}

internal sealed class AtvvDecoder
{
    private static readonly int[] Steps =
    [
        7,8,9,10,11,12,13,14,16,17,19,21,23,25,28,31,34,37,41,45,50,55,60,66,73,80,88,97,
        107,118,130,143,157,173,190,209,230,253,279,307,337,371,408,449,494,544,598,658,724,
        796,876,963,1060,1166,1282,1411,1552,1707,1878,2066,2272,2499,2749,3024,3327,3660,
        4026,4428,4871,5358,5894,6484,7132,7845,8630,9493,10442,11487,12635,13899,15289,
        16818,18500,20350,22385,24623,27086,29794,32767
    ];
    private static readonly int[] Changes = [-1,-1,-1,-1,2,4,6,8];
    private int predictor, index;
    private short? previous;
    private readonly List<byte> pending = [];
    internal byte Codec { get; private set; }

    internal void Reset(byte codec)
    {
        pending.Clear();
        predictor = index = 0;
        previous = null;
        Codec = codec;
    }

    internal void Synchronize(byte codec, short sample, byte step)
    {
        pending.Clear();
        if (Codec != codec) previous = null;
        Codec = codec;
        predictor = sample;
        index = Math.Min((int)step, 88);
    }

    internal byte[] Convert(byte[] packet, VoiceFormat format)
    {
        pending.AddRange(packet);
        var output = new List<short>();
        while (pending.Count >= format.FrameBytes)
        {
            var frame = pending.GetRange(0, format.FrameBytes);
            pending.RemoveRange(0, format.FrameBytes);
            var dataOffset = 0;
            if (!format.Modern)
            {
                predictor = (short)(frame[3] << 8 | frame[4]);
                index = Math.Min((int)frame[5], 88);
                Append((short)predictor, output);
                dataOffset = 6;
            }
            for (var i = dataOffset; i < frame.Count; i++)
            {
                Append(Decode(frame[i] >> 4), output);
                Append(Decode(frame[i] & 15), output);
            }
        }
        var pcm = new byte[2 * output.Count];
        for (var i = 0; i < output.Count; i++)
            BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(i * 2), output[i]);
        return pcm;
    }

    private short Decode(int nibble)
    {
        var step = Steps[index];
        var delta = (step >> 3) + ((nibble & 4) != 0 ? step : 0)
            + ((nibble & 2) != 0 ? step >> 1 : 0) + ((nibble & 1) != 0 ? step >> 2 : 0);
        predictor = Math.Clamp(predictor + ((nibble & 8) != 0 ? -delta : delta), short.MinValue, short.MaxValue);
        index = Math.Clamp(index + Changes[nibble & 7], 0, 88);
        return (short)predictor;
    }

    private void Append(short value, List<short> output)
    {
        if (Codec == 1) output.Add((short)(((previous ?? value) + value) / 2));
        output.Add(value);
        previous = value;
    }
}

/// The remote's voice conversation, without any Bluetooth. Times are in milliseconds.
internal sealed class AtvvSession
{
    private readonly AtvvDecoder decoder = new();
    private VoiceFormat? format;
    private byte? stream, press;
    private bool wanted, opening;
    private long lastPacket, lastPing, pressedAt;
    internal event Action<byte[]>? Send;
    internal event Action<bool>? Button;
    internal event Action<byte[]>? Samples;
    internal event Action? Interrupted;
    internal event Action<string>? Status;
    internal bool Ready => format != null;
    internal string? Capabilities { get; private set; }

    internal void Capture(bool value, long now)
    {
        wanted = value;
        if (value) Request(now);
        else if (opening || stream != null)
        {
            if (format is { } available) Send?.Invoke(available.Close(stream.GetValueOrDefault()));
            opening = false;
            stream = null;
        }
    }

    private void Request(long now)
    {
        if (opening || stream != null || format is not { } available) return;
        opening = true;
        lastPacket = now;
        Send?.Invoke(available.Open);
    }

    internal void Audio(byte[] bytes, long now)
    {
        if (format is not { } available)
        {
            // Some remotes answer the first question on the audio channel.
            if (VoiceFormat.Read(bytes) != null) Control(bytes, now);
            return;
        }
        if (stream == null) return;
        lastPacket = now;
        var samples = decoder.Convert(bytes, available);
        if (samples.Length > 0) Samples?.Invoke(samples);
    }

    internal void Control(byte[] bytes, long now)
    {
        switch (bytes)
        {
            case [0x0b, ..]:
                format = VoiceFormat.Read(bytes);
                Capabilities = System.Convert.ToHexString(bytes);
                Status?.Invoke(format == null ? "遥控器音频格式不兼容" : "遥控器语音已连接");
                if (wanted) Request(now);
                break;
            case [0x08, ..]:
                if (wanted) Request(now);
                break;
            case [0x04, ..]:
                Started(bytes, now);
                break;
            case [0x00, 0x02, ..]:
                // Letting go of the button ends this stream. Hands-free dictation asks for a new one.
                stream = null;
                opening = false;
                ReleaseButton();
                if (wanted) Request(now);
                break;
            case [0x00, ..]:
                stream = null;
                opening = false;
                if (wanted && bytes is not [0, 4, ..]) Interrupted?.Invoke();
                break;
            case [0x0a, 1 or 2, _, _, _, _, _, ..] when stream != null && format?.Modern == true:
                decoder.Synchronize(bytes[1], BinaryPrimitives.ReadInt16BigEndian(bytes.AsSpan(4)), bytes[6]);
                break;
            case [0x0c, ..]:
                stream = null;
                opening = false;
                if (!wanted) break;
                Status?.Invoke("遥控器拒绝开启麦克风");
                Interrupted?.Invoke();
                break;
        }
    }

    private void Started(byte[] bytes, long now)
    {
        if (format is { } available && stream == null
            && (available.Modern ? bytes.Length >= 4 && bytes[2] is 1 or 2 && (opening || bytes[1] is 1 or 3) : opening))
        {
            opening = false;
            stream = available.Modern ? bytes[3] : (byte)0;
            decoder.Reset(available.Modern ? bytes[2] : available.Codec);
            lastPing = lastPacket = now;
        }
        // The remote already streams when it reports the button, so the stream is noted first.
        if (bytes is [4, 3, _, var id, ..] && press == null)
        {
            press = id;
            pressedAt = lastPing = now;
            Button?.Invoke(true);
        }
        if (!wanted) stream = null;
    }

    internal void Tick(long now)
    {
        if (press != null && !wanted && now - pressedAt >= 45000) ReleaseButton();
        if ((opening && now - lastPacket > 4000) || (stream != null && now - lastPacket > 2500))
        {
            Capture(false, now);
            Status?.Invoke("遥控器音频已中断");
            Interrupted?.Invoke();
        }
        if (format?.Modern == true && (stream ?? press) is byte id && now - lastPing >= 2500)
        {
            lastPing = now;
            Send?.Invoke([0x0e, id]);
        }
    }

    internal void Disconnect()
    {
        var active = wanted;
        wanted = opening = false;
        format = null;
        stream = null;
        ReleaseButton();
        if (active) Interrupted?.Invoke();
    }

    private void ReleaseButton()
    {
        if (press == null) return;
        press = null;
        Button?.Invoke(false);
    }
}
