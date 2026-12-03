using System.Collections.Concurrent;
using System.Diagnostics;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using SignalClassifier.Core.DSP;
using SignalClassifier.Workbench.Controls;

namespace SignalClassifier.Workbench;

public partial class MainForm : Form
{
    private sealed record AudioDevice(string Id, string Name)
    {
        public override string ToString() => Name;
    }

    private readonly AppSettings _settings;
    private readonly ConcurrentQueue<string> _messages = new();
    private readonly ConcurrentQueue<string> _morseText = new();
    private readonly System.Windows.Forms.Timer _displayTimer = new() { Interval = 100 };
    private readonly RadioButton _liveMode = new() { Text = "Live SDR audio", AutoSize = true };
    private readonly RadioButton _fileMode = new() { Text = "WAV recording", AutoSize = true };
    private readonly ComboBox _sourceDevices = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 340 };
    private readonly ComboBox _outputDevices = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
    private readonly ComboBox _protocol = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230 };
    private readonly TextBox _wavPath = new() { ReadOnly = true, Width = 420 };
    private readonly TextBox _phase2Parameters = new() { Width = 130, MaxLength = 11 };
    private readonly NumericUpDown _cwSpeed = new() { Minimum = 5, Maximum = 60, Width = 65 };
    private readonly CheckBox _inverted = new() { Text = "Invert input", AutoSize = true };
    private readonly CheckBox _monitorVoice = new() { Text = "Play decoded voice", Checked = true, AutoSize = true };
    private readonly Button _start = new() { Text = "Start decoding", AutoSize = true };
    private readonly Button _record = new() { Text = "Record source", AutoSize = true, Enabled = false };
    private readonly Button _openResults = new() { Text = "Open results", AutoSize = true, Enabled = false };
    private readonly Button _playSource = new() { Text = "Play source", AutoSize = true, Enabled = false };
    private readonly Button _useRecording = new() { Text = "Use last recording", AutoSize = true, Enabled = false };
    private readonly Button _settingsButton = new() { Text = "Settings", AutoSize = true };
    private readonly Button _browse = new() { Text = "Browse...", AutoSize = true };
    private readonly Button _refresh = new() { Text = "Refresh devices", AutoSize = true };
    private readonly Label _state = new() { Text = "Ready", AutoSize = true };
    private readonly Label _sourceFormat = new() { Text = "Select an audio source and protocol.", AutoSize = true };
    private readonly Label _recordStatus = new() { Text = "Source recording off", AutoSize = true };
    private readonly Label _outputHeading = Heading("3. Voice output");
    private readonly Label _protocolHelp = new() { AutoSize = true, MaximumSize = new Size(1050, 0) };
    private readonly RichTextBox _decoderOutput = new() { ReadOnly = true, Dock = DockStyle.Fill };
    private readonly TextBox _transcript = new() { ReadOnly = true, Multiline = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical };
    private readonly SignalMeterControl _meter = new() { Width = 260, Height = 42 };
    private FlowLayoutPanel _liveRow = null!;
    private FlowLayoutPanel _fileRow = null!;
    private FlowLayoutPanel _phase2Row = null!;
    private FlowLayoutPanel _cwRow = null!;
    private FlowLayoutPanel _voiceRow = null!;
    private Panel _morsePanel = null!;
    private WasapiLoopbackCapture? _capture;
    private CaptureAudioPipeline? _pipeline;
    private MMDevice? _captureDevice;
    private MMDevice? _playbackDevice;
    private IWavePlayer? _playback;
    private AudioFileReader? _playbackReader;
    private BufferedWaveProvider? _liveVoice;
    private DsdDecoderSession? _decoder;
    private CancellationTokenSource? _sessionCts;
    private Task? _liveCompletion;
    private Task? _preparationTask;
    private Task? _backendStartupTask;
    private Task? _endTask;
    private DecoderAudioConverter _converter = new();
    private MorseDecoderState _cwState = new();
    private DecoderMode _activeMode;
    private bool _active;
    private bool _ending;
    private bool _recording;
    private bool _closing;
    private float _level;
    private string? _lastRecording;
    private string? _results;
    private string? _sessionFailure;

    public MainForm()
    {
        _settings = AppSettings.Load(out var settingsError);
        InitializeComponent();
        _cwSpeed.Value = Math.Clamp(_settings.MorseWordsPerMinute, 5, 60);
        RefreshDevices();
        _displayTimer.Tick += (_, _) => DrainDisplay();
        _displayTimer.Start();
        if (settingsError != null) Log(settingsError);
        _protocol.SelectedIndex = 0;
        _liveMode.Checked = true;
    }

    private DecoderMode SelectedMode => (DecoderMode)_protocol.SelectedIndex;

    private void Log(string message) => _messages.Enqueue(message);

    private void DrainDisplay()
    {
        while (_messages.TryDequeue(out var message)) _decoderOutput.AppendText(message + Environment.NewLine);
        var maximum = Math.Max(100, _settings.LogMaxLines);
        if (_decoderOutput.Lines.Length > maximum)
            _decoderOutput.Lines = _decoderOutput.Lines.TakeLast(maximum).ToArray();
        _decoderOutput.SelectionStart = _decoderOutput.TextLength;
        _decoderOutput.ScrollToCaret();
        while (_morseText.TryDequeue(out var text)) _transcript.AppendText(text);
        _meter.CurrentLevel = (int)(Math.Clamp(Volatile.Read(ref _level), 0, 1) * 100);
    }

    private void RefreshDevices()
    {
        try
        {
            var sourceId = (_sourceDevices.SelectedItem as AudioDevice)?.Id ?? _settings.SelectedRenderDevice;
            var outputId = (_outputDevices.SelectedItem as AudioDevice)?.Id ?? _settings.SelectedPlaybackDevice;
            using var enumerator = new MMDeviceEnumerator();
            var devices = enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
            _sourceDevices.Items.Clear();
            _outputDevices.Items.Clear();
            foreach (var device in devices)
            {
                using (device)
                {
                    var item = new AudioDevice(device.ID, device.FriendlyName);
                    _sourceDevices.Items.Add(item);
                    _outputDevices.Items.Add(item);
                }
            }
            using var defaultOutput = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            SelectDevice(_sourceDevices, sourceId);
            SelectDevice(_outputDevices, string.IsNullOrEmpty(outputId) ? defaultOutput.ID : outputId);
        }
        catch (Exception ex) { Log($"Audio devices could not be listed: {ex.Message}"); }
    }

    private static void SelectDevice(ComboBox combo, string id)
    {
        var match = combo.Items.Cast<AudioDevice>().FirstOrDefault(d => d.Id == id || d.Name == id);
        if (match != null) combo.SelectedItem = match;
        else if (combo.Items.Count > 0) combo.SelectedIndex = 0;
    }

    private void UpdateControls()
    {
        var editable = !_active && !_ending;
        _liveRow.Visible = _liveMode.Checked;
        _fileRow.Visible = _fileMode.Checked;
        _phase2Row.Visible = SelectedMode == DecoderMode.P25Phase2;
        _cwRow.Visible = SelectedMode == DecoderMode.Morse;
        _morsePanel.Visible = SelectedMode == DecoderMode.Morse;
        _voiceRow.Visible = SelectedMode != DecoderMode.Morse || _fileMode.Checked;
        _outputHeading.Text = SelectedMode == DecoderMode.Morse ? "3. Preview output" : "3. Voice output";
        _inverted.Visible = SelectedMode is DecoderMode.Dmr or DecoderMode.Nxdn48 or DecoderMode.Nxdn96;
        if (!_inverted.Visible) _inverted.Checked = false;
        _protocolHelp.Text = SelectedMode switch
        {
            DecoderMode.Auto => "Auto detects DMR and P25. Select NXDN or System Fusion explicitly. Encrypted calls remain muted.",
            DecoderMode.P25Phase2 => "P25 Phase 2 traffic may require WACN + system ID + NAC (11 hex digits). No automatic radio tuning.",
            DecoderMode.Morse => "Use a clean keyed CW tone. Set its sending speed; text continues across audio packets.",
            _ => "Use unfiltered SDR discriminator audio, not decoded speech or stereo I/Q. Encrypted calls remain muted."
        };
        foreach (var control in new Control[] { _liveMode, _fileMode, _protocol, _sourceDevices, _outputDevices,
            _browse, _refresh, _settingsButton, _inverted, _phase2Parameters, _cwSpeed, _monitorVoice })
            control.Enabled = editable;
        _start.Enabled = !_ending;
        _start.Text = _active ? "Stop decoding" : "Start decoding";
        _record.Enabled = _active && _capture != null && !_ending;
        _playSource.Enabled = editable && _fileMode.Checked && File.Exists(_wavPath.Text);
        _useRecording.Enabled = editable && File.Exists(_lastRecording);
        _openResults.Enabled = editable && _results != null;
        _monitorVoice.Visible = SelectedMode != DecoderMode.Morse;
    }

    private string ResolveDecoder()
    {
        if (!string.IsNullOrWhiteSpace(_settings.DecoderExecutablePath))
            return Path.GetFullPath(_settings.DecoderExecutablePath);
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
        {
            var path = Path.Combine(directory.FullName, "tools", "dsd-fme", "dsd-fme-portable", "dsd-fme", "dsd-fme.exe");
            if (File.Exists(path)) return path;
        }
        throw new FileNotFoundException("DSD-FME was not found. Run Install-Decoder.ps1, or select dsd-fme.exe in Settings.");
    }

    private async Task StartDecodingAsync()
    {
        if (_active) { await EndSessionAsync(cancelled: true); return; }
        _active = true;
        _sessionFailure = null;
        _activeMode = SelectedMode;
        _results = null;
        _converter = new DecoderAudioConverter();
        _cwState = new MorseDecoderState { WordsPerMinute = (int)_cwSpeed.Value, EnergyThreshold = _settings.MorseEnergyThreshold };
        _sessionCts = new CancellationTokenSource();
        var token = _sessionCts.Token;
        _decoderOutput.Clear();
        _transcript.Clear();
        UpdateControls();
        try
        {
            StopPlayback();
            if (_liveMode.Checked && _sourceDevices.SelectedItem is not AudioDevice)
                throw new InvalidOperationException("Select the SDR's audio output device.");
            if (_fileMode.Checked && !File.Exists(_wavPath.Text))
                throw new FileNotFoundException("Select an existing WAV recording.");
            var root = string.IsNullOrWhiteSpace(_settings.DecodedOutputFolder)
                ? Path.Combine(AppContext.BaseDirectory, "Decoded") : _settings.DecodedOutputFolder;
            _results = Path.Combine(root, DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + "_" + Guid.NewGuid().ToString("N")[..8]);
            Directory.CreateDirectory(_results);
            if (_fileMode.Checked) _sourceFormat.Text = Path.GetFileName(_wavPath.Text) + " | converted to 48 kHz mono";
            _settings.SelectedRenderDevice = (_sourceDevices.SelectedItem as AudioDevice)?.Id ?? "";
            _settings.SelectedPlaybackDevice = (_outputDevices.SelectedItem as AudioDevice)?.Id ?? "";
            _settings.MorseWordsPerMinute = (int)_cwSpeed.Value;
            try { _settings.Save(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log($"Preferences were not saved: {ex.Message}"); }
            if (_liveMode.Checked && _activeMode != DecoderMode.Morse && _monitorVoice.Checked &&
                (_sourceDevices.SelectedItem as AudioDevice)?.Id == (_outputDevices.SelectedItem as AudioDevice)?.Id)
                throw new InvalidOperationException("Choose a different voice output from the SDR loopback source, or turn off 'Play decoded voice', to prevent audio feedback.");

            string? inputFile = null;
            if (_activeMode != DecoderMode.Morse)
            {
                var executable = ResolveDecoder();
                if (_fileMode.Checked)
                {
                    _state.Text = "Preparing WAV input...";
                    Directory.CreateDirectory(_results);
                    inputFile = "decoder-input.wav";
                    var path = _wavPath.Text;
                    _preparationTask = Task.Run(() => PrepareWav(path, Path.Combine(_results, inputFile), token), token);
                    await _preparationTask;
                    token.ThrowIfCancellationRequested();
                }
                _decoder = new DsdDecoderSession(executable, _activeMode, _results, Log, ReceiveVoice, FailSession);
                var parameters = _activeMode == DecoderMode.P25Phase2 ? _phase2Parameters.Text.Trim() : "";
                _backendStartupTask = _decoder.StartAsync(inputFile, _inverted.Checked, parameters, token);
                await _backendStartupTask;
                token.ThrowIfCancellationRequested();
            }
            if (_liveMode.Checked)
            {
                if (_decoder != null && _monitorVoice.Checked) StartVoicePlayback(_decoder.VoiceFormat);
                StartCapture();
                _state.Text = $"Listening - {DecoderModes.Name(_activeMode)}";
                if (_decoder != null) _liveCompletion = WatchDecoderAsync(_decoder, token);
            }
            else
            {
                _state.Text = $"Decoding WAV - {DecoderModes.Name(_activeMode)}";
                if (_decoder != null) await _decoder.WaitForCompletionAsync(token);
                else
                {
                    var path = _wavPath.Text;
                    _preparationTask = Task.Run(() => ReadMorseWav(path, token), token);
                    await _preparationTask;
                }
                await EndSessionAsync(cancelled: false);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            _sessionFailure = ex.Message;
            Log($"Decoding failed: {ex.Message}");
            await EndSessionAsync(cancelled: true);
        }
    }

    private async Task WatchDecoderAsync(DsdDecoderSession decoder, CancellationToken token)
    {
        try
        {
            await decoder.WaitForCompletionAsync(token);
            if (!token.IsCancellationRequested) FailSession(new IOException("The live decoder exited unexpectedly."));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { if (!token.IsCancellationRequested) FailSession(ex); }
    }

    private void StartCapture()
    {
        var source = (AudioDevice)_sourceDevices.SelectedItem!;
        using var enumerator = new MMDeviceEnumerator();
        _captureDevice = enumerator.GetDevice(source.Id);
        _capture = new WasapiLoopbackCapture(_captureDevice);
        var capture = _capture;
        var format = capture.WaveFormat;
        _sourceFormat.Text = $"{source.Name} | {format.SampleRate:N0} Hz, {format.BitsPerSample}-bit, {format.Channels} channel(s)";
        _pipeline = new CaptureAudioPipeline(format, samples =>
        {
            UpdateLevel(samples);
            var mono = _converter.Convert(samples, format.SampleRate, format.Channels);
            if (_activeMode == DecoderMode.Morse) _morseText.Enqueue(MorseDecoder.DecodeBlock(mono, ref _cwState));
            else _decoder!.WriteAudio(mono);
        });
        var pipeline = _pipeline;
        capture.DataAvailable += (_, packet) =>
        {
            try
            {
                if (Volatile.Read(ref _sessionFailure) != null) return;
                pipeline.PushPacket(packet.Buffer, packet.BytesRecorded);
            }
            catch (Exception ex) { FailSession(ex); }
        };
        capture.RecordingStopped += (_, args) =>
        {
            if (args.Exception != null) FailSession(args.Exception);
        };
        capture.StartRecording();
        Log("Live loopback started. Route the SDR signal to this endpoint; idle intervals may contain no packets.");
        UpdateControls();
    }

    private void FailSession(Exception error)
    {
        if (Interlocked.CompareExchange(ref _sessionFailure, error.Message, null) != null) return;
        Log($"Decoder/capture error: {error.Message}");
        if (_closing || !IsHandleCreated) return;
        BeginInvoke(async () =>
        {
            if (!_active || _ending) return;
            _sessionFailure = error.Message;
            await EndSessionAsync(cancelled: true);
        });
    }

    private static void UpdateInputPcm(WaveFileWriter writer, float[] samples)
    {
        if (samples.Any(s => s < -1 || s > 1 || !float.IsFinite(s)))
            throw new InvalidDataException("Input exceeds PCM headroom. Reduce the SDR/source gain.");
        writer.WriteSamples(samples, 0, samples.Length);
    }

    private void PrepareWav(string source, string target, CancellationToken token)
    {
        using var reader = new AudioFileReader(source);
        using var writer = new WaveFileWriter(target, new WaveFormat(48000, 16, 1));
        var converter = new DecoderAudioConverter();
        var buffer = new float[Math.Max(1, reader.WaveFormat.SampleRate / 20) * reader.WaveFormat.Channels];
        int count;
        while ((count = reader.Read(buffer, 0, buffer.Length)) > 0)
        {
            token.ThrowIfCancellationRequested();
            UpdateLevel(buffer.AsSpan(0, count));
            UpdateInputPcm(writer, converter.Convert(buffer.AsSpan(0, count), reader.WaveFormat.SampleRate, reader.WaveFormat.Channels));
        }
        UpdateInputPcm(writer, converter.Flush());
    }

    private void ReadMorseWav(string source, CancellationToken token)
    {
        using var reader = new AudioFileReader(source);
        var buffer = new float[Math.Max(1, reader.WaveFormat.SampleRate / 20) * reader.WaveFormat.Channels];
        int count;
        while ((count = reader.Read(buffer, 0, buffer.Length)) > 0)
        {
            token.ThrowIfCancellationRequested();
            UpdateLevel(buffer.AsSpan(0, count));
            var mono = _converter.Convert(buffer.AsSpan(0, count), reader.WaveFormat.SampleRate, reader.WaveFormat.Channels);
            _morseText.Enqueue(MorseDecoder.DecodeBlock(mono, ref _cwState));
        }
        _morseText.Enqueue(MorseDecoder.DecodeBlock(_converter.Flush(), ref _cwState));
    }

    private void UpdateLevel(ReadOnlySpan<float> samples)
    {
        double sum = 0;
        foreach (var sample in samples) sum += sample * sample;
        Volatile.Write(ref _level, samples.Length == 0 ? 0 : (float)Math.Min(1, Math.Sqrt(sum / samples.Length)));
    }

    private void ReceiveVoice(byte[] pcm)
    {
        var output = _liveVoice;
        output?.AddSamples(pcm, 0, pcm.Length);
    }

    private void StartVoicePlayback(WaveFormat format)
    {
        _liveVoice = new BufferedWaveProvider(format) { BufferDuration = TimeSpan.FromSeconds(2), DiscardOnBufferOverflow = false };
        StartPlayback(_liveVoice);
    }

    private void StartPlayback(IWaveProvider provider)
    {
        if (_outputDevices.SelectedItem is not AudioDevice selected)
            throw new InvalidOperationException("Select an audio output device.");
        using var enumerator = new MMDeviceEnumerator();
        _playbackDevice = enumerator.GetDevice(selected.Id);
        var playback = new WasapiOut(_playbackDevice, AudioClientShareMode.Shared, true, 100);
        _playback = playback;
        playback.PlaybackStopped += (_, args) =>
        {
            if (args.Exception != null) FailSession(args.Exception);
            if (!_closing && IsHandleCreated)
                BeginInvoke(() => { if (_playback == playback) StopPlayback(); });
        };
        _playback.Init(provider);
        _playback.Play();
        _playSource.Text = "Stop audio";
    }

    private void StopPlayback()
    {
        _liveVoice = null;
        var playback = _playback;
        _playback = null;
        playback?.Stop();
        playback?.Dispose();
        _playbackReader?.Dispose();
        _playbackReader = null;
        _playbackDevice?.Dispose();
        _playbackDevice = null;
        _playSource.Text = "Play source";
    }

    private void ToggleRecording()
    {
        try
        {
            if (_recording)
            {
                var summary = _pipeline!.StopRecording();
                _recording = false;
                _record.Text = "Record source";
                _recordStatus.Text = $"Saved {summary.Seconds:F1}s of source audio";
                Log($"Original source WAV saved: {_lastRecording}");
            }
            else
            {
                var folder = Path.Combine(AppContext.BaseDirectory, "Recordings");
                Directory.CreateDirectory(folder);
                _lastRecording = Path.Combine(folder, $"Capture_{DateTime.Now:yyyyMMdd_HHmmss_fff}.wav");
                _pipeline!.StartRecording(_lastRecording);
                _recording = true;
                _record.Text = "Stop recording";
                _recordStatus.Text = "Recording original source audio";
            }
            UpdateControls();
        }
        catch (Exception ex) { FailSession(ex); }
    }

    private Task EndSessionAsync(bool cancelled)
    {
        if (_endTask is { IsCompleted: false }) return _endTask;
        _endTask = EndSessionCoreAsync(cancelled);
        return _endTask;
    }

    private async Task EndSessionCoreAsync(bool cancelled)
    {
        if (_ending || !_active) return;
        _ending = true;
        _sessionCts?.Cancel();
        UpdateControls();
        var decoder = _decoder;
        var live = _capture != null;
        try
        {
            if (_preparationTask != null)
            {
                try { await _preparationTask; }
                catch (OperationCanceledException) when (_sessionCts!.IsCancellationRequested) { }
            }
            if (_backendStartupTask != null)
            {
                try { await _backendStartupTask; }
                catch (OperationCanceledException) when (_sessionCts!.IsCancellationRequested) { }
            }
        }
        catch (Exception ex)
        {
            _sessionFailure = ex.Message;
            Log($"Session preparation error: {ex.Message}");
        }
        try
        {
            var capture = _capture;
            try { capture?.StopRecording(); }
            catch (Exception ex) { ShutdownError(ex); }
            try { capture?.Dispose(); }
            catch (Exception ex) { ShutdownError(ex); }
            _capture = null;
            if (_recording) ToggleRecording();
            try { _pipeline?.Dispose(); }
            catch (Exception ex) { ShutdownError(ex); }
            _pipeline = null;
            _captureDevice?.Dispose();
            _captureDevice = null;
            if (_activeMode == DecoderMode.Morse)
            {
                if (live) _morseText.Enqueue(MorseDecoder.DecodeBlock(_converter.Flush(), ref _cwState));
                _morseText.Enqueue(MorseDecoder.Flush(ref _cwState));
            }
            if (decoder != null) await decoder.DisposeAsync();
            if (_liveCompletion != null) await _liveCompletion;
        }
        catch (Exception ex)
        {
            _sessionFailure = ex.Message;
            Log($"Session shutdown error: {ex.Message}");
        }
        finally
        {
            StopPlayback();
            _decoder = null;
            _liveCompletion = null;
            _preparationTask = null;
            _backendStartupTask = null;
            _sessionCts?.Dispose();
            _sessionCts = null;
            _active = false;
            _ending = false;
            _recording = false;
            _record.Text = "Record source";
            Volatile.Write(ref _level, 0);
            if (_results != null)
            {
                var temporary = Path.Combine(_results, "decoder-input.wav");
                try { if (File.Exists(temporary)) File.Delete(temporary); }
                catch (IOException ex) { Log($"Temporary input could not be removed: {ex.Message}"); }
            }
            DrainDisplay();
            if (_activeMode == DecoderMode.Morse && _results != null)
            {
                try { File.WriteAllText(Path.Combine(_results, "morse.txt"), _transcript.Text); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ShutdownError(ex); }
            }
            if (_sessionFailure != null) _state.Text = "Error - " + _sessionFailure;
            else if (cancelled) _state.Text = "Stopped - partial session saved";
            else if (decoder?.VoiceFrames > 0) _state.Text = "Finished - decoded voice and frame log saved";
            else _state.Text = _activeMode == DecoderMode.Morse ? "Morse decoding finished" : "Finished - no voice decoded; inspect the frame log";
            UpdateControls();
        }
        if (!live && !cancelled && _sessionFailure == null && decoder?.VoiceFrames > 0 && _monitorVoice.Checked && !_closing)
        {
            try
            {
                _playbackReader = new AudioFileReader(decoder.VoicePath);
                StartPlayback(_playbackReader);
            }
            catch (Exception ex) { Log($"Decoded voice playback failed: {ex.Message}"); StopPlayback(); }
        }
    }

    private void ShutdownError(Exception ex)
    {
        _sessionFailure = ex.Message;
        Log($"Session shutdown error: {ex.Message}");
    }

    protected override async void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_closing)
        {
            e.Cancel = true;
            _closing = true;
            await EndSessionAsync(cancelled: true);
            StopPlayback();
            _displayTimer.Stop();
            _displayTimer.Dispose();
            Close();
            return;
        }
        base.OnFormClosing(e);
    }
}
