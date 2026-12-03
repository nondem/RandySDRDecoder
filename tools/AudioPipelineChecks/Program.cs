using System.Buffers.Binary;
using NAudio.Wave;
using SignalClassifier.Core.DSP;
using SignalClassifier.Core;
using SignalClassifier.Workbench;
using System.Net;
using System.Net.Sockets;

if (args.Length > 0 && args[0].StartsWith("-f", StringComparison.Ordinal))
{
    await RunFakeDecoder(args);
    return;
}
if (args.Length == 2 && args[0] == "--cw-fixture")
{
    using var writer = new WaveFileWriter(args[1], WaveFormat.CreateIeeeFloatWaveFormat(48000, 1));
    var samples = MorseAudio("SOS PW A4.?/@-", 20);
    writer.WriteSamples(samples, 0, samples.Length);
    return;
}
var checks = new List<(string Name, Action Check)>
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
    ("Normalization state resets and silence is not amplified into a signal", CheckNormalization),
    ("ITU Morse text and timing are independent of packet boundaries", CheckMorse),
    ("Decoder conversion retains silence, rate and stereo frames", CheckDecoderConversion),
    ("Backend argument validation and PCM/metadata transport", () => CheckDecoderTransport().GetAwaiter().GetResult())
};
if (args.Length == 2 && args[0] == "--backend")
    checks.Add(("Official DSD-FME protocol-mode startup and EOF (not RF conformance)", () => CheckOfficialBackend(args[1]).GetAwaiter().GetResult()));
foreach (var (name, check) in checks)
{
    check();
    Console.WriteLine($"PASS: {name}");
}
Console.WriteLine($"All {checks.Count} audio pipeline checks passed.");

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

static float[] MorseAudio(string text, int wpm)
{
    var alphabet = new Dictionary<char, string>
    {
        ['S'] = "...", ['O'] = "---", ['P'] = ".--.", ['W'] = ".--", ['A'] = ".-", ['4'] = "....-",
        ['.'] = ".-.-.-", ['?'] = "..--..", ['/'] = "-..-.", ['@'] = ".--.-.", ['-'] = "-....-"
    };
    var samples = new List<float>();
    var dot = 57600 / wpm;
    foreach (var ch in text)
    {
        if (ch == ' ') { samples.AddRange(new float[4 * dot]); continue; }
        var pattern = alphabet[ch];
        for (var symbol = 0; symbol < pattern.Length; symbol++)
        {
            var length = pattern[symbol] == '.' ? dot : 3 * dot;
            samples.AddRange(Tone(48000, 1000, length).Select(v => v * 0.6f));
            if (symbol < pattern.Length - 1) samples.AddRange(new float[dot]);
        }
        samples.AddRange(new float[3 * dot]);
    }
    return samples.ToArray();
}

static void CheckMorse()
{
    const string expected = "SOS PW A4.?/@-";
    foreach (var speed in new[] { 5, 20, 60 })
    {
        var audio = MorseAudio(expected, speed);
        var state = new MorseDecoderState { WordsPerMinute = speed };
        var text = "";
        for (var offset = 0; offset < audio.Length;)
        {
            var size = Math.Min(offset % 1201 + 1, audio.Length - offset);
            text += MorseDecoder.DecodeBlock(audio.AsSpan(offset, size), ref state);
            offset += size;
        }
        text += MorseDecoder.Flush(ref state);
        Require(text.TrimEnd() == expected, $"Morse decoded incorrectly at {speed} WPM: '{text}'.");
        var wholeState = new MorseDecoderState { WordsPerMinute = speed };
        var whole = MorseDecoder.DecodeBlock(audio, ref wholeState) + MorseDecoder.Flush(ref wholeState);
        Require(whole == text, "CW decoding changes at packet boundaries.");
        var silent = new MorseDecoderState();
        Require(MorseDecoder.DecodeBlock(new float[48000], ref silent) == "" && MorseDecoder.Flush(ref silent) == "",
            "Silence generated Morse text.");
    }
    var tail = MorseAudio("P", 20).AsSpan(0, MorseAudio("P", 20).Length - 3 * 2880).ToArray();
    var tailState = new MorseDecoderState();
    Require(MorseDecoder.DecodeBlock(tail, ref tailState) == "", "Partial character flushed before a gap or EOF.");
    Require(MorseDecoder.Flush(ref tailState) == "P", "CW EOF lost the final character.");
}

static void CheckDecoderConversion()
{
    var converter = new DecoderAudioConverter();
    var source = new float[] { 0.25f, 0.75f, -0.25f, -0.75f, 0, 0 };
    Require(converter.Convert(source, 48000, 2).SequenceEqual(new float[] { 0.5f, -0.5f, 0 }),
        "Decoder downmix changed channel order, gain or silence.");
    var tone = Tone(44100, 3000, 44100);
    var whole = new DecoderAudioConverter().Convert(tone, 44100, 1);
    var chunked = new List<float>();
    var stream = new DecoderAudioConverter();
    for (var offset = 0; offset < tone.Length; offset += 441)
        chunked.AddRange(stream.Convert(tone.AsSpan(offset, Math.Min(441, tone.Length - offset)), 44100, 1));
    Require(whole.SequenceEqual(chunked), "Backend conversion drifted between packets.");
    Require(stream.Flush().Length > 0, "The resampling tail was not flushed.");
    Expect<ArgumentException>(() => stream.Convert(new float[3], 48000, 2));
}

static async Task RunFakeDecoder(string[] arguments)
{
    string Option(string name) => arguments[Array.IndexOf(arguments, name) + 1];
    var mode = arguments[0];
    var channels = mode is "-ft" or "-fs" or "-f2" ? 2 : 1;
    var input = Option("-i");
    if (input.Contains("failure"))
    {
        Console.Error.WriteLine("Invalid input fixture.");
        Environment.ExitCode = 3;
        return;
    }
    if (input.StartsWith("tcp:", StringComparison.Ordinal))
    {
        var parts = input.Split(':');
        using var client = new TcpClient();
        await client.ConnectAsync(parts[1], int.Parse(parts[2]));
        var pcm = new byte[1920];
        await client.GetStream().ReadExactlyAsync(pcm);
        Require(BinaryPrimitives.ReadInt16LittleEndian(pcm) == 8192, "Live PCM scaling was incorrect.");
    }
    else
    {
        using var reader = new WaveFileReader(input);
        Require(reader.WaveFormat.SampleRate == 48000 && reader.WaveFormat.Channels == 1, "Invalid backend WAV contract.");
    }
    Console.Write("\u001b[31mColor Code=01 Source=123 Talkgroup=456\u001b[0m\r\n");
    Console.Error.WriteLine("Frame CRC OK");
    var target = Option("-o").Split(':');
    var pcmVoice = new byte[160 * channels * 2];
    for (var i = 0; i < pcmVoice.Length; i++) pcmVoice[i] = (byte)(i % 251);
    using var udp = new UdpClient();
    await udp.SendAsync(pcmVoice, new IPEndPoint(IPAddress.Parse(target[1]), int.Parse(target[2])));
    if (arguments.Contains("-w"))
    {
        using var writer = new WaveFileWriter(Option("-w"), new WaveFormat(8000, 16, channels));
        writer.Write(pcmVoice, 0, pcmVoice.Length);
    }
    await Task.Delay(100);
}

static async Task CheckDecoderTransport()
{
    var arguments = DsdDecoderSession.BuildArguments(DecoderMode.P25Phase2, "input with spaces.wav", "udp:127.0.0.1:12345", false, "BEE00ABC123");
    Require(arguments.Contains("-f2") && arguments.Contains("-m2") && arguments.Contains("BEE00ABC123") &&
        arguments.Contains("input with spaces.wav"), "P25 Phase 2 options or path escaping are wrong.");
    Expect<ArgumentException>(() => DsdDecoderSession.BuildArguments(DecoderMode.P25Phase2, "", "", false, "invalid"));
    Expect<ArgumentException>(() => DsdDecoderSession.BuildArguments(DecoderMode.Ysf, "", "", true, ""));
    foreach (var mode in Enum.GetValues<DecoderMode>().Where(m => m != DecoderMode.Morse))
    {
        var folder = Path.Combine(Path.GetTempPath(), $"decoder-transport-{Guid.NewGuid():N}");
        var messages = new List<string>();
        var voice = new List<byte>();
        try
        {
            var session = new DsdDecoderSession(Environment.ProcessPath!, mode, folder,
                text => { lock (messages) messages.Add(text); }, pcm => voice.AddRange(pcm), _ => { });
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                await session.StartAsync(null, false, "", timeout.Token);
                session.WriteAudio(Enumerable.Repeat(0.25f, 960).ToArray());
                await session.WaitForCompletionAsync(timeout.Token);
            }
            finally { await session.DisposeAsync(); }
            Require(voice.Count == 160 * session.VoiceFormat.BlockAlign, "Decoded UDP voice frame count or channels changed.");
            Require(messages.Any(m => m == "Color Code=01 Source=123 Talkgroup=456") && messages.Contains("Frame CRC OK"),
                "Backend metadata was lost or ANSI codes leaked into the display.");
            using var reader = new WaveFileReader(session.VoicePath);
            var data = new byte[voice.Count];
            Require(reader.Read(data, 0, data.Length) == data.Length && data.SequenceEqual(voice),
                "Saved decoded voice differs from received backend PCM.");
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }
    var failureFolder = Path.Combine(Path.GetTempPath(), $"decoder-failure-{Guid.NewGuid():N}");
    try
    {
        await using var failed = new DsdDecoderSession(Environment.ProcessPath!, DecoderMode.Dmr, failureFolder, _ => { }, _ => { }, _ => { });
        await failed.StartAsync("failure.wav", false, "", CancellationToken.None);
        var threw = false;
        try { await failed.WaitForCompletionAsync(CancellationToken.None); }
        catch (IOException) { threw = true; }
        Require(threw, "Nonzero backend exit was reported as success.");
    }
    finally { if (Directory.Exists(failureFolder)) Directory.Delete(failureFolder, true); }
    var fileFolder = Path.Combine(Path.GetTempPath(), $"decoder-file-{Guid.NewGuid():N}");
    Directory.CreateDirectory(fileFolder);
    try
    {
        using (var writer = new WaveFileWriter(Path.Combine(fileFolder, "input.wav"), new WaveFormat(48000, 16, 1)))
            writer.Write(new byte[9600], 0, 9600);
        var session = new DsdDecoderSession(Environment.ProcessPath!, DecoderMode.Dmr, fileFolder, _ => { }, _ => { }, _ => { });
        try
        {
            await session.StartAsync("input.wav", false, "", CancellationToken.None);
            await session.WaitForCompletionAsync(CancellationToken.None);
        }
        finally { await session.DisposeAsync(); }
        using var voice = new WaveFileReader(session.VoicePath);
        Require(voice.Length == 640 && session.VoiceFrames == 160, "Offline voice must come from the backend WAV, not an accelerated UDP preview.");
    }
    finally { Directory.Delete(fileFolder, true); }
}

static async Task CheckOfficialBackend(string executable)
{
    foreach (var mode in Enum.GetValues<DecoderMode>().Where(m => m != DecoderMode.Morse))
    {
        var folder = Path.Combine(Path.GetTempPath(), $"decoder-official-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            using (var wav = new WaveFileWriter(Path.Combine(folder, "input.wav"), new WaveFormat(48000, 16, 1)))
                wav.Write(new byte[9600], 0, 9600);
            var messages = new List<string>();
            await using var session = new DsdDecoderSession(executable, mode, folder,
                text => { lock (messages) messages.Add(text); }, _ => { }, _ => { });
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await session.StartAsync("input.wav", false, "", timeout.Token);
            await session.WaitForCompletionAsync(timeout.Token);
            Require(messages.Any(m => m.Contains("Decoding", StringComparison.OrdinalIgnoreCase)), "Backend mode was not selected.");
            Require(session.VoiceFrames == 0, "Silent input unexpectedly decoded voice.");
            Console.WriteLine($"  Official backend: {DecoderModes.Name(mode)} accepted WAV input and exited normally.");
        }
        finally { Directory.Delete(folder, true); }
    }
}
