using System.Buffers.Binary;
using NAudio.Wave;
using SignalClassifier.Core.DSP;
using SignalClassifier.Core;
using SignalClassifier.Workbench;

var checks = new (string Name, Action Check)[]
{
    ("Native WAV fidelity and callback jitter", CheckRecording),
    ("PCM and IEEE float decoding", CheckFormats),
    ("Malformed packets and unsupported formats fail explicitly", CheckInvalidData),
    ("Slow analysis does not block capture and overflow is explicit", CheckBackpressure),
    ("Concurrent recording stop preserves complete frames", CheckStop),
    ("Analysis failures propagate", CheckAnalysisFailure),
    ("Sustained audio reaches the classification engine", CheckEngineDelivery),
    ("Resampling preserves count and packet-boundary continuity", CheckResampling),
    ("Resampling rejects aliases and preserves in-band tones", CheckResamplingQuality),
    ("Normalization state resets and silence is not amplified into a signal", CheckNormalization)
};
foreach (var (name, check) in checks)
{
    check();
    Console.WriteLine($"PASS: {name}");
}
Console.WriteLine($"All {checks.Length} audio pipeline checks passed.");

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static void Expect<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new InvalidOperationException($"Expected {typeof(T).Name}.");
}

static byte[] FloatBytes(float[] samples)
{
    var bytes = new byte[samples.Length * 4];
    for (var i = 0; i < samples.Length; i++)
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(i * 4), BitConverter.SingleToInt32Bits(samples[i]));
    return bytes;
}

static void CheckRecording()
{
    foreach (var format in new WaveFormat[] { WaveFormat.CreateIeeeFloatWaveFormat(48000, 2), new WaveFormatExtensible(48000, 32, 2) })
    {
        var path = Path.Combine(Path.GetTempPath(), $"audio-check-{Guid.NewGuid():N}.wav");
        try
        {
            var source = Enumerable.Range(0, 96000).Select(i =>
                i % 2 == 0 ? (float)Math.Sin(i * 0.071) * 0.7f : (float)Math.Cos(i * 0.031) * 0.2f).ToArray();
            source[0] = 1.25f; // Native floating-point headroom must not be hard-clipped.
            var bytes = FloatBytes(source);
            var received = new List<float>();
            using (var pipeline = new CaptureAudioPipeline(format, samples => received.AddRange(samples)))
            {
                pipeline.StartRecording(path);
                var offset = 0;
                var sizes = new[] { 960, 3840, 8, 792, 6400, 16 };
                var packetIndex = 0;
                while (offset < bytes.Length)
                {
                    var size = Math.Min(sizes[packetIndex++ % sizes.Length], bytes.Length - offset);
                    var reused = Enumerable.Repeat((byte)0xcc, size + 4096).ToArray();
                    bytes.AsSpan(offset, size).CopyTo(reused);
                    pipeline.PushPacket(reused, size);
                    Array.Fill(reused, (byte)0xff);
                    offset += size;
                    if (packetIndex % 25 == 0) Thread.Sleep(11);
                }
                var summary = pipeline.StopRecording();
                Require(summary.Frames == 48000 && summary.Seconds == 1, "Recording duration must be based on frames, not callback time.");
            }
            Require(received.SequenceEqual(source), "Analysis must receive every sample exactly once, without reused-buffer tails.");
            using var reader = new WaveFileReader(path);
            Require(reader.WaveFormat.SampleRate == format.SampleRate && reader.WaveFormat.Channels == 2 &&
                reader.WaveFormat.BitsPerSample == 32 && reader.WaveFormat.Encoding == format.Encoding,
                "Recording format changed.");
            Require(reader.Length == bytes.Length && reader.Length % reader.WaveFormat.BlockAlign == 0,
                "WAV must contain complete frames.");
            var actual = new byte[bytes.Length];
            Require(reader.Read(actual, 0, actual.Length) == actual.Length && actual.SequenceEqual(bytes),
                "Native WAV payload must be byte-identical to valid captured bytes.");
        }
        finally { File.Delete(path); }
    }
}

static void CheckFormats()
{
    var pcmCases = new (int Bits, byte[] Data, float[] Expected)[]
    {
        (8, [0, 128, 255], [-1, 0, 127 / 128f]),
        (16, [0, 128, 0, 0, 255, 127], [-1, 0, 32767 / 32768f]),
        (24, [0, 0, 128, 0, 0, 0, 255, 255, 127], [-1, 0, 8388607 / 8388608f]),
        (32, [0, 0, 0, 128, 0, 0, 0, 0, 255, 255, 255, 127], [-1, 0, 2147483647 / 2147483648f])
    };
    foreach (var (bits, data, expected) in pcmCases)
        Require(CaptureAudioPipeline.DecodeSamples(data, new WaveFormat(48000, bits, 1)).SequenceEqual(expected), $"PCM {bits} decoding failed.");
    var values = new float[] { -0.5f, 0, 0.25f, 1.25f };
    Require(CaptureAudioPipeline.DecodeSamples(FloatBytes(values), WaveFormat.CreateIeeeFloatWaveFormat(48000, 1)).SequenceEqual(values), "Float interpreted as integer PCM.");
    Require(CaptureAudioPipeline.DecodeSamples(FloatBytes(values), new WaveFormatExtensible(48000, 32, 1)).SequenceEqual(values), "Extensible float interpreted as PCM.");
    var doubles = values.SelectMany(v => BitConverter.GetBytes((double)v)).ToArray();
    var float64 = WaveFormat.CreateCustomFormat(WaveFormatEncoding.IeeeFloat, 48000, 1, 48000 * 8, 8, 64);
    Require(CaptureAudioPipeline.DecodeSamples(doubles, float64).SequenceEqual(values), "Float64 decoding failed.");
    var pcm24 = new WaveFormatExtensible(48000, 24, 1);
    Require(CaptureAudioPipeline.DecodeSamples(pcmCases[2].Data, pcm24).SequenceEqual(pcmCases[2].Expected), "Extensible integer PCM decoding failed.");
}

static void CheckInvalidData()
{
    using var pipeline = new CaptureAudioPipeline(new WaveFormat(48000, 16, 2), _ => { });
    Expect<InvalidDataException>(() => pipeline.PushPacket(new byte[16], 2));
    Expect<InvalidDataException>(() => pipeline.PushPacket(new byte[16], 20));
    Expect<InvalidDataException>(() => pipeline.PushPacket(new byte[16], -1));
    pipeline.PushPacket(new byte[16], 0);
    Expect<NotSupportedException>(() => CaptureAudioPipeline.DecodeSamples([], WaveFormat.CreateALawFormat(48000, 1)));
    Expect<InvalidDataException>(() => CaptureAudioPipeline.DecodeSamples(FloatBytes([float.NaN]), WaveFormat.CreateIeeeFloatWaveFormat(48000, 1)));
}

static void CheckBackpressure()
{
    using var entered = new ManualResetEventSlim();
    using var release = new ManualResetEventSlim();
    using var pipeline = new CaptureAudioPipeline(new WaveFormat(48000, 16, 1), _ =>
    {
        entered.Set();
        if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException("Test analysis was not released.");
    });
    try
    {
        pipeline.PushPacket(new byte[2], 2);
        Require(entered.Wait(TimeSpan.FromSeconds(5)), "Analysis did not start.");
        for (var i = 0; i < 256; i++) pipeline.PushPacket(new byte[2], 2);
        Expect<IOException>(() => pipeline.PushPacket(new byte[2], 2));
    }
    finally { release.Set(); }
}

static void CheckStop()
{
    var path = Path.Combine(Path.GetTempPath(), $"audio-stop-{Guid.NewGuid():N}.wav");
    try
    {
        using var pipeline = new CaptureAudioPipeline(new WaveFormat(48000, 16, 2), _ => { });
        pipeline.StartRecording(path);
        pipeline.PushPacket(new byte[400], 400);
        using var start = new ManualResetEventSlim();
        var producer = Task.Run(() =>
        {
            start.Wait();
            for (var i = 0; i < 100; i++) pipeline.PushPacket(new byte[400], 400);
        });
        start.Set();
        var summary = pipeline.StopRecording();
        producer.GetAwaiter().GetResult();
        using var reader = new WaveFileReader(path);
        Require(reader.Length == summary.Frames * 4 && reader.Length % 4 == 0, "Concurrent stop lost or split a frame.");
    }
    finally { File.Delete(path); }
}

static void CheckAnalysisFailure()
{
    var pipeline = new CaptureAudioPipeline(new WaveFormat(48000, 16, 1), _ => throw new InvalidOperationException("analysis failed"));
    pipeline.PushPacket(new byte[2], 2);
    Expect<InvalidOperationException>(() => pipeline.Dispose());
}

static void CheckEngineDelivery()
{
    using var engine = new SignalClassificationEngine();
    var updates = 0;
    engine.OnClassificationUpdated += _ => updates++;
    var samples = Tone(48000, 2000, 4800);
    for (var i = 0; i < 300; i++)
        engine.PushSamples(samples, 48000, 1);
    Require(updates > 0, "The engine did not analyze incoming audio.");
}

static float[] Tone(int rate, int frequency, int frames) =>
    Enumerable.Range(0, frames).Select(i => (float)Math.Sin(2 * Math.PI * frequency * i / rate)).ToArray();

static void CheckResampling()
{
    foreach (var rate in new[] { 44100, 96000, 22050 })
    {
        var input = Tone(rate, 4000, rate + 17);
        var whole = new StreamingResampler(rate, 48000).Process(input);
        var chunked = new List<float>();
        var resampler = new StreamingResampler(rate, 48000);
        for (var offset = 0; offset < input.Length;)
        {
            var count = Math.Min(offset % 73 + 1, input.Length - offset);
            chunked.AddRange(resampler.Process(input.AsSpan(offset, count)));
            offset += count;
        }
        Require(whole.Length == (int)Math.Ceiling(input.Length * 48000.0 / rate), "Resampling rate drifted.");
        Require(whole.SequenceEqual(chunked), "Resampling depends on packet boundaries.");
    }
}

static void CheckResamplingQuality()
{
    var aliased = new StreamingResampler(96000, 48000).Process(Tone(96000, 30000, 96000));
    var aliasRms = Math.Sqrt(aliased.Skip(100).Select(v => (double)v * v).Average());
    Require(aliasRms < 0.001, $"Downsampling alias exceeds -60 dBFS: {aliasRms}");
    var output = new StreamingResampler(44100, 48000).Process(Tone(44100, 5000, 44100));
    double error = 0;
    for (var i = 100; i < output.Length; i++)
    {
        var expected = Math.Sin(2 * Math.PI * 5000 * (i / 48000.0 - 32 / 44100.0));
        error += Math.Pow(output[i] - expected, 2);
    }
    var rmsError = Math.Sqrt(error / (output.Length - 100));
    Require(rmsError < 0.001, $"In-band resampling error exceeds -60 dBFS: {rmsError}");
    Console.WriteLine($"  Alias RMS={aliasRms:E3}; 5 kHz error RMS={rmsError:E3}");
}

static void CheckNormalization()
{
    var source = Tone(44100, 2000, 44100);
    var stream = new AudioNormalizer();
    var expected = new AudioNormalizer().Normalize(source, 44100, 1).NormalizedSamples;
    var chunked = new List<float>();
    for (var offset = 0; offset < source.Length; offset += 147)
        chunked.AddRange(stream.Normalize(source.AsSpan(offset, Math.Min(147, source.Length - offset)), 44100, 1).NormalizedSamples);
    Require(chunked.SequenceEqual(expected), "Normalization depends on packet boundaries.");
    stream.Reset();
    Require(stream.Normalize(source, 44100, 1).NormalizedSamples.SequenceEqual(expected), "Reset leaked previous source state.");
    Require(!new AudioNormalizer().Normalize(Tone(48000, 2000, 4800).Select(v => v * 0.00001f).ToArray(), 48000, 1).HasSignal,
        "AGC converted sub-squelch noise into signal.");
    Expect<ArgumentException>(() => stream.Normalize(new float[3], 48000, 2));
}
