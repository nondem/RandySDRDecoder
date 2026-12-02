using System.Buffers.Binary;
using System.Threading.Channels;
using NAudio.Wave;

namespace SignalClassifier.Workbench;

internal sealed class CaptureAudioPipeline : IDisposable
{
    private readonly WaveFormat _format;
    private readonly object _recordingLock = new();
    private readonly Channel<byte[]> _packets = Channel.CreateBounded<byte[]>(256);
    private readonly Task _analysisTask;
    private WaveFileWriter? _writer;
    private long _recordedFrames;

    public CaptureAudioPipeline(WaveFormat format, Action<float[]> analyze)
    {
        ValidateFormat(format);
        _format = format;
        _analysisTask = Task.Run(async () =>
        {
            await foreach (var packet in _packets.Reader.ReadAllAsync())
                analyze(DecodeSamples(packet, _format));
        });
    }

    public void PushPacket(byte[] buffer, int bytesRecorded)
    {
        if (bytesRecorded < 0 || bytesRecorded > buffer.Length || bytesRecorded % _format.BlockAlign != 0)
            throw new InvalidDataException("Capture packet does not contain complete audio frames.");
        if (bytesRecorded == 0)
            return;
        if (_analysisTask.IsFaulted)
            _analysisTask.GetAwaiter().GetResult();

        // NAudio reuses its buffer; only BytesRecorded belongs to this packet.
        var packet = buffer.AsSpan(0, bytesRecorded).ToArray();
        lock (_recordingLock)
        {
            if (_writer != null)
            {
                _writer.Write(packet, 0, packet.Length);
                _recordedFrames += bytesRecorded / _format.BlockAlign;
            }
        }
        if (!_packets.Writer.TryWrite(packet))
            throw new IOException("Audio analysis cannot keep up with capture. Capture stopped rather than dropping samples.");
    }

    public void StartRecording(string path)
    {
        lock (_recordingLock)
        {
            if (_writer != null)
                throw new InvalidOperationException("Recording is already active.");
            _writer = new WaveFileWriter(path, _format);
            _recordedFrames = 0;
        }
    }

    public (long Frames, double Seconds) StopRecording()
    {
        lock (_recordingLock)
        {
            var writer = _writer;
            _writer = null;
            writer?.Dispose();
            return (_recordedFrames, (double)_recordedFrames / _format.SampleRate);
        }
    }

    public void Dispose()
    {
        _packets.Writer.TryComplete();
        try
        {
            _analysisTask.GetAwaiter().GetResult();
        }
        finally
        {
            StopRecording();
        }
    }

    internal static float[] DecodeSamples(ReadOnlySpan<byte> packet, WaveFormat format)
    {
        ValidateFormat(format);
        if (packet.Length % format.BlockAlign != 0)
            throw new InvalidDataException("Audio packet contains a partial frame.");
        var bytesPerSample = format.BitsPerSample / 8;
        var samples = new float[packet.Length / bytesPerSample];
        var floatingPoint = IsFloatingPoint(format);
        for (var i = 0; i < samples.Length; i++)
        {
            var value = packet.Slice(i * bytesPerSample, bytesPerSample);
            samples[i] = floatingPoint
                ? bytesPerSample == 4
                    ? BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(value))
                    : (float)BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64LittleEndian(value))
                : bytesPerSample switch
                {
                    1 => (value[0] - 128) / 128f,
                    2 => BinaryPrimitives.ReadInt16LittleEndian(value) / 32768f,
                    3 => ((value[0] | value[1] << 8 | value[2] << 16) << 8 >> 8) / 8388608f,
                    4 => BinaryPrimitives.ReadInt32LittleEndian(value) / 2147483648f,
                    _ => throw new NotSupportedException($"Unsupported capture format: {format}")
                };
            if (!float.IsFinite(samples[i]))
                throw new InvalidDataException("Capture contains a non-finite audio sample.");
        }
        return samples;
    }

    private static bool IsFloatingPoint(WaveFormat format) =>
        format.Encoding == WaveFormatEncoding.IeeeFloat ||
        format is WaveFormatExtensible extensible &&
        extensible.SubFormat == new Guid("00000003-0000-0010-8000-00aa00389b71");

    private static void ValidateFormat(WaveFormat format)
    {
        var pcm = format.Encoding == WaveFormatEncoding.Pcm ||
            format is WaveFormatExtensible extensible &&
            extensible.SubFormat == new Guid("00000001-0000-0010-8000-00aa00389b71");
        if (format.SampleRate <= 0 || format.Channels <= 0 ||
            format.BlockAlign != format.Channels * (format.BitsPerSample / 8) ||
            !(IsFloatingPoint(format) && format.BitsPerSample is 32 or 64 ||
              pcm && format.BitsPerSample is 8 or 16 or 24 or 32))
            throw new NotSupportedException($"Unsupported capture format: {format}");
    }
}
