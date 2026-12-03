using System.Diagnostics;

namespace SignalClassifier.Workbench;

public partial class MainForm
{
    private void InitializeComponent()
    {
        Text = "RandySDRDecoder";
        ClientSize = new Size(1100, 750);
        MinimumSize = new Size(850, 580);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 10);
        BackColor = Color.FromArgb(25, 30, 38);
        ForeColor = Color.WhiteSmoke;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16), ColumnCount = 1, RowCount = 9 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var row = 0; row < 8; row++) layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(layout);
        var source = Row();
        source.Controls.AddRange([Heading("1. Source"), _liveMode, _fileMode, _settingsButton]);
        layout.Controls.Add(source, 0, 0);
        _liveRow = Row();
        _liveRow.Controls.AddRange([Heading("SDR output (loopback)"), _sourceDevices, _refresh]);
        layout.Controls.Add(_liveRow, 0, 1);
        _fileRow = Row();
        _fileRow.Controls.AddRange([_wavPath, _browse, _playSource, _useRecording]);
        layout.Controls.Add(_fileRow, 0, 2);
        var protocol = Row();
        foreach (var mode in Enum.GetValues<DecoderMode>()) _protocol.Items.Add(DecoderModes.Name(mode));
        protocol.Controls.AddRange([Heading("2. Protocol"), _protocol, _inverted]);
        layout.Controls.Add(protocol, 0, 3);
        _phase2Row = Row();
        _phase2Row.Controls.AddRange([Heading("P25 P2 WACN / SYS / NAC"), _phase2Parameters,
            new Label { Text = "Optional, e.g. BEE00ABC123", AutoSize = true, Margin = new Padding(8) }]);
        _cwRow = Row();
        _cwRow.Controls.AddRange([Heading("CW sending speed"), _cwSpeed, Heading("WPM")]);
        var options = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.TopDown };
        options.Controls.AddRange([_phase2Row, _cwRow, _protocolHelp]);
        layout.Controls.Add(options, 0, 4);
        _voiceRow = Row();
        _voiceRow.Controls.AddRange([_outputHeading, _outputDevices, _monitorVoice]);
        layout.Controls.Add(_voiceRow, 0, 5);
        var actions = Row();
        actions.Controls.AddRange([_start, _record, _recordStatus, _openResults]);
        layout.Controls.Add(actions, 0, 6);
        var status = Row();
        status.Controls.AddRange([_meter, _state, _sourceFormat]);
        layout.Controls.Add(status, 0, 7);
        var results = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        results.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        results.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _morsePanel = new Panel { Dock = DockStyle.Top, Height = 110 };
        _morsePanel.Controls.Add(_transcript);
        _transcript.Font = new Font("Consolas", 12);
        results.Controls.Add(_morsePanel, 0, 0);
        var output = new GroupBox { Text = "Decoder output / frame data (full log saved with results)", Dock = DockStyle.Fill,
            ForeColor = ForeColor, Padding = new Padding(10) };
        _decoderOutput.BackColor = Color.FromArgb(18, 22, 28);
        _decoderOutput.ForeColor = Color.WhiteSmoke;
        _decoderOutput.Font = new Font("Consolas", 10);
        output.Controls.Add(_decoderOutput);
        results.Controls.Add(output, 0, 1);
        layout.Controls.Add(results, 0, 8);
        _start.Click += async (_, _) => await StartDecodingAsync();
        _record.Click += (_, _) => ToggleRecording();
        _refresh.Click += (_, _) => RefreshDevices();
        _protocol.SelectedIndexChanged += (_, _) => UpdateControls();
        _liveMode.CheckedChanged += (_, _) => { if (!_active) StopPlayback(); UpdateControls(); };
        _fileMode.CheckedChanged += (_, _) => { if (!_active) StopPlayback(); UpdateControls(); };
        _settingsButton.Click += (_, _) => { using var dialog = new SettingsForm(_settings); dialog.ShowDialog(this); };
        _browse.Click += (_, _) =>
        {
            using var dialog = new OpenFileDialog { Filter = "WAV recordings|*.wav", Title = "Open SDR/CW audio recording" };
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                _wavPath.Text = dialog.FileName;
                UpdateControls();
            }
        };
        _useRecording.Click += (_, _) =>
        {
            _fileMode.Checked = true;
            _wavPath.Text = _lastRecording;
            UpdateControls();
        };
        _playSource.Click += (_, _) =>
        {
            try
            {
                if (_playback != null) { StopPlayback(); return; }
                _playbackReader = new NAudio.Wave.AudioFileReader(_wavPath.Text);
                StartPlayback(_playbackReader);
                _playSource.Text = "Stop playback";
            }
            catch (Exception ex) { Log($"Source playback failed: {ex.Message}"); StopPlayback(); }
        };
        _openResults.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo(_results!) { UseShellExecute = true }); }
            catch (Exception ex) { Log($"Results folder could not be opened: {ex.Message}"); }
        };
    }

    private static FlowLayoutPanel Row() => new()
    {
        AutoSize = true, Dock = DockStyle.Fill, WrapContents = true, Margin = new Padding(0, 4, 0, 4)
    };

    private static Label Heading(string text) => new()
    {
        Text = text, AutoSize = true, Font = new Font("Segoe UI", 10, FontStyle.Bold), Margin = new Padding(0, 5, 10, 0)
    };
}
