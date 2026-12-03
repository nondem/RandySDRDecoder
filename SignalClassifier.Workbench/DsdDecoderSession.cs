using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using NAudio.Wave;

namespace SignalClassifier.Workbench;

internal sealed class DsdDecoderSession : IAsyncDisposable
{
    private readonly Process _process = new();
    private readonly UdpClient _voice;
    private readonly CancellationTokenSource _receiveCts = new();
    private readonly Action<string> _onMessage;
    private readonly Action<byte[]> _onVoice;
    private readonly Action<Exception> _onFailure;
    private readonly object _messageLock = new();
    private readonly StreamWriter _messages;
    private readonly WaveFileWriter _voiceWriter;
    private readonly DecoderMode _mode;
    private TcpListener? _listener;
    private TcpClient? _input;
    private Task? _stdoutTask;
    private Task? _stderrTask;
    private Task? _voiceTask;
    private bool _started;
    private int _disposed;
    private Exception? _failure;
    private long _voiceFrames;
    private long _fileVoiceFrames;
    private bool _fileInput;
    private bool _fileCompleted;

    public string DirectoryPath { get; }
    public string VoicePath => Path.Combine(DirectoryPath, "decoded-voice.wav");
    public long VoiceFrames => _fileInput ? Interlocked.Read(ref _fileVoiceFrames) : Interlocked.Read(ref _voiceFrames);
    public WaveFormat VoiceFormat { get; }

    public DsdDecoderSession(string executable, DecoderMode mode, string directory,
        Action<string> onMessage, Action<byte[]> onVoice, Action<Exception> onFailure)
    {
        if (!File.Exists(executable))
            throw new FileNotFoundException("DSD-FME is not installed. Run Install-Decoder.ps1 or select its executable in Settings.", executable);
        _mode = mode;
        DirectoryPath = directory;
        Directory.CreateDirectory(directory);
        _voice = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        _onMessage = onMessage;
        _onVoice = onVoice;
        _onFailure = onFailure;
        VoiceFormat = new WaveFormat(8000, 16, DecoderModes.VoiceChannels(mode));
        try
        {
            _messages = new StreamWriter(Path.Combine(directory, "decoder-output.txt")) { AutoFlush = true };
            try { _voiceWriter = new WaveFileWriter(VoicePath, VoiceFormat); }
            catch { _messages.Dispose(); throw; }
        }
        catch { _voice.Dispose(); _receiveCts.Dispose(); _process.Dispose(); throw; }
        _process.StartInfo = new ProcessStartInfo(Path.GetFullPath(executable))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = directory
        };
    }

    public async Task StartAsync(string? wavFile, bool inverted, string phase2Parameters, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (_started || Volatile.Read(ref _disposed) != 0)
            throw new InvalidOperationException("Decoder session cannot be started twice.");
        _fileInput = wavFile != null;
        if (wavFile == null)
        {
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
        }
        var input = wavFile ?? $"tcp:127.0.0.1:{((IPEndPoint)_listener!.LocalEndpoint).Port}";
        var output = $"udp:127.0.0.1:{((IPEndPoint)_voice.Client.LocalEndPoint!).Port}";
        foreach (var argument in BuildArguments(_mode, input, output, inverted, phase2Parameters))
            _process.StartInfo.ArgumentList.Add(argument);
        if (_fileInput)
        {
            _process.StartInfo.ArgumentList.Add("-w");
            _process.StartInfo.ArgumentList.Add("backend-voice.wav");
        }
        if (!_process.Start()) throw new IOException("DSD-FME failed to start.");
        _started = true;
        _stdoutTask = ReadMessagesAsync(_process.StandardOutput);
        _stderrTask = ReadMessagesAsync(_process.StandardError);
        _voiceTask = ReceiveVoiceAsync();
        if (_listener != null)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            var accept = _listener.AcceptTcpClientAsync(timeout.Token).AsTask();
            var exit = _process.WaitForExitAsync(timeout.Token);
            if (await Task.WhenAny(accept, exit) != accept)
            {
                timeout.Token.ThrowIfCancellationRequested();
                throw new IOException("DSD-FME exited before connecting to the audio source. See decoder-output.txt.");
            }
            _input = await accept;
            _input.SendTimeout = 3000;
            _input.NoDelay = true;
            _listener.Stop();
        }
    }

    internal static string[] BuildArguments(DecoderMode mode, string input, string output, bool inverted, string parameters)
    {
        var args = new List<string> { DecoderModes.Switch(mode), mode == DecoderMode.P25Phase2 ? "-m2" : "-ma",
            "-i", input, "-o", output, "-Z" };
        if (inverted)
        {
            args.Add(mode switch
            {
                DecoderMode.Dmr => "-xr",
                DecoderMode.Nxdn48 or DecoderMode.Nxdn96 => "-xn",
                _ => throw new ArgumentException("Manual inversion is available for DMR and NXDN.")
            });
        }
        if (!string.IsNullOrWhiteSpace(parameters))
        {
            if (mode != DecoderMode.P25Phase2 || !Regex.IsMatch(parameters, @"\A[0-9a-fA-F]{11}\z"))
                throw new ArgumentException("P25 Phase 2 parameters must be 11 hexadecimal digits: WACN (5), system ID (3), NAC (3).");
            args.AddRange(["-X", parameters]);
        }
        return args.ToArray();
    }

    public void WriteAudio(ReadOnlySpan<float> mono)
    {
        if (_failure != null) throw new IOException("Decoder failed.", _failure);
        if (_input == null || _process.HasExited) throw new IOException("Decoder audio connection is not active.");
        var pcm = new byte[mono.Length * 2];
        for (var i = 0; i < mono.Length; i++)
        {
            if (!float.IsFinite(mono[i]) || mono[i] < -1 || mono[i] > 1)
                throw new InvalidDataException("Decoder input exceeds PCM headroom. Reduce the SDR/source gain; the original recording is unmodified.");
            var sample = (short)Math.Round(mono[i] * (mono[i] < 0 ? 32768 : 32767));
            BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(i * 2), sample);
        }
        _input.GetStream().Write(pcm);
    }

    public async Task WaitForCompletionAsync(CancellationToken token)
    {
        await _process.WaitForExitAsync(token);
        await Task.WhenAll(_stdoutTask!, _stderrTask!);
        if (_process.ExitCode != 0)
            throw new IOException($"DSD-FME exited with code {_process.ExitCode}. See decoder-output.txt.");
        if (_failure != null) throw new IOException("Decoder output failed.", _failure);
        if (_fileInput)
        {
            using var voice = new WaveFileReader(Path.Combine(DirectoryPath, "backend-voice.wav"));
            if (voice.WaveFormat.Encoding != WaveFormatEncoding.Pcm || voice.WaveFormat.BitsPerSample != 16 ||
                voice.WaveFormat.SampleRate != 8000 || voice.Length % voice.WaveFormat.BlockAlign != 0)
                throw new InvalidDataException("Backend WAV voice output has an unexpected or incomplete PCM format.");
            Interlocked.Exchange(ref _fileVoiceFrames, voice.Length / voice.WaveFormat.BlockAlign);
            _fileCompleted = true;
        }
    }

    private async Task ReceiveVoiceAsync()
    {
        try
        {
            while (true)
            {
                var packet = await _voice.ReceiveAsync(_receiveCts.Token);
                if (!IPAddress.IsLoopback(packet.RemoteEndPoint.Address))
                    throw new InvalidDataException("Decoder voice arrived from a non-local endpoint.");
                if (packet.Buffer.Length % VoiceFormat.BlockAlign != 0)
                    throw new InvalidDataException("Decoder voice contains a partial PCM frame.");
                if (!_fileInput)
                {
                    _voiceWriter.Write(packet.Buffer, 0, packet.Buffer.Length);
                    Interlocked.Add(ref _voiceFrames, packet.Buffer.Length / VoiceFormat.BlockAlign);
                }
                _onVoice(packet.Buffer);
            }
        }
        catch (OperationCanceledException) when (_receiveCts.IsCancellationRequested) { }
        catch (Exception ex) { ReportFailure(ex); }
    }

    private async Task ReadMessagesAsync(StreamReader reader)
    {
        var pending = new StringBuilder();
        var buffer = new char[2048];
        try
        {
            int count;
            while ((count = await reader.ReadAsync(buffer)) > 0)
            {
                foreach (var ch in buffer.AsSpan(0, count))
                {
                    if (ch is '\r' or '\n' || pending.Length >= 8192)
                    {
                        PublishMessage(pending.ToString());
                        pending.Clear();
                    }
                    if (ch is not '\r' and not '\n') pending.Append(ch);
                }
            }
            PublishMessage(pending.ToString());
        }
        catch (Exception ex) { ReportFailure(ex); }
    }

    private void PublishMessage(string message)
    {
        message = Regex.Replace(message, @"\x1B\[[0-?]*[ -/]*[@-~]", "");
        message = new string(message.Where(ch => !char.IsControl(ch) || ch == '\t').ToArray()).Trim();
        if (message.Length == 0) return;
        lock (_messageLock) _messages.WriteLine(message);
        _onMessage(message);
    }

    private void ReportFailure(Exception ex)
    {
        if (Interlocked.CompareExchange(ref _failure, ex, null) == null)
            _onFailure(ex);
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _listener?.Stop();
        _input?.Dispose();
        try
        {
            if (_started)
            {
                // The Cygwin build retries indefinitely at TCP EOF. Stop our owned
                // process explicitly; managed output writers still finalize the WAV.
                if (!_process.HasExited) _process.Kill(entireProcessTree: true);
                await _process.WaitForExitAsync();
                await Task.WhenAll(_stdoutTask!, _stderrTask!);
            }
            if (_voiceTask != null)
            {
                await Task.Delay(100);
                _receiveCts.Cancel();
                await _voiceTask;
            }
            if (_fileInput && !_fileCompleted)
                PublishMessage("Offline decoding did not complete. backend-voice.wav may be incomplete; no finalized voice result is available.");
        }
        finally
        {
            _receiveCts.Cancel();
            _voice.Dispose();
            _voiceWriter.Dispose();
            _messages.Dispose();
            _receiveCts.Dispose();
            _process.Dispose();
        }
        if (_fileCompleted)
            File.Move(Path.Combine(DirectoryPath, "backend-voice.wav"), VoicePath, overwrite: true);
        else if (_fileInput)
            File.Delete(VoicePath);
        if (_failure != null) throw new IOException("Decoder session failed.", _failure);
    }
}
