using System;
using System.Drawing;
using System.Windows.Forms;
using SignalClassifier.Workbench.Controls;

namespace SignalClassifier.Workbench;

public partial class MainForm
{
    private ToolTip? _toolTip;

    private void InitializeComponent()
    {
        Text = "RandySDRDecoder";
        Size = new Size(1350, 900);
        MinimumSize = new Size(1000, 700);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(20, 24, 31);
        ForeColor = Color.WhiteSmoke;
        Font = new Font("Segoe UI", 9F);

        // Initialize tooltips for all buttons
        _toolTip = new ToolTip();
        _toolTip.InitialDelay = 500;
        _toolTip.ReshowDelay = 100;
        _toolTip.ShowAlways = true;

        // Handle form closing safely to stop capture and dispose resources
        this.FormClosing += MainForm_FormClosing;

        var topSplit = CreateHorizontalSplit();
        topSplit.FixedPanel = FixedPanel.Panel1;
        var contentSplit = CreateHorizontalSplit();
        var dashboardSplit = CreateHorizontalSplit();
        Controls.Add(topSplit);
        topSplit.Panel2.Controls.Add(contentSplit);
        contentSplit.Panel1.Controls.Add(dashboardSplit);

        var controlsScroll = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = Color.FromArgb(35, 40, 50)
        };
        var controls = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(12, 6, 12, 6)
        };
        controls.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < 4; i++)
            controls.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        controlsScroll.Controls.Add(controls);
        topSplit.Panel1.Controls.Add(controlsScroll);

        var liveRow = CreateControlRow();
        var modes = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 5, 6, 0) };
        _rbLiveMode = new RadioButton { Text = "Live", AutoSize = true };
        _rbFileMode = new RadioButton { Text = "WAV", AutoSize = true };
        modes.Controls.Add(_rbLiveMode);
        modes.Controls.Add(_rbFileMode);
        liveRow.Controls.Add(modes);
        _cmbDevices = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 235, Margin = new Padding(3, 7, 6, 3) };
        liveRow.Controls.Add(_cmbDevices);
        _btnRefreshDevices = CreateStyledButton("Refresh");
        _toolTip.SetToolTip(_btnRefreshDevices, "Refresh the list of available audio input devices");
        
        _btnToggleListen = CreateStyledButton("Start Tap");
        _toolTip.SetToolTip(_btnToggleListen, "Start listening to live audio stream for signal detection");
        
        _btnTestPlayback = CreateStyledButton("Test Audio");
        _toolTip.SetToolTip(_btnTestPlayback, "Run audio playback test to verify your speakers/headphones are working");
        
        _btnSetDefault = CreateStyledButton("Set Default");
        _toolTip.SetToolTip(_btnSetDefault, "Set the currently selected device as the default audio input");
        
        _btnScanSources = CreateStyledButton("Scan Sources");
        _toolTip.SetToolTip(_btnScanSources, "Scan and list all available audio sources on your system");
        
        _btnSettings = CreateStyledButton("Settings");
        _toolTip.SetToolTip(_btnSettings, "Open application settings and configuration options");
        
        liveRow.Controls.AddRange(new Control[] { _btnRefreshDevices, _btnToggleListen, _btnTestPlayback, _btnSetDefault, _btnScanSources, _btnSettings });
        controls.Controls.Add(liveRow, 0, 0);

        var recordRow = CreateControlRow();
        recordRow.Controls.Add(CreateRowLabel("RECORDING"));
        _btnStartRecord = CreateStyledButton("Record");
        _toolTip.SetToolTip(_btnStartRecord, "Begin recording the live audio stream for later analysis");
        
        _btnStopRecord = CreateStyledButton("Stop");
        _toolTip.SetToolTip(_btnStopRecord, "Stop the current recording session");
        
        _btnPlayRecorded = CreateStyledButton("Playback");
        _toolTip.SetToolTip(_btnPlayRecorded, "Play back the most recently recorded audio stream");
        _lblRecordingStatus = new Label { Text = "Not recording", AutoSize = true, ForeColor = Color.Silver, Margin = new Padding(6, 10, 8, 0) };
        recordRow.Controls.AddRange(new Control[] { _btnStartRecord, _btnStopRecord, _btnPlayRecorded, _lblRecordingStatus });
        controls.Controls.Add(recordRow, 0, 1);

        var wavRow = CreateControlRow();
        wavRow.Controls.Add(CreateRowLabel("WAV FILE"));
        _txtWavPath = new TextBox { ReadOnly = true, Width = 300, BackColor = Color.FromArgb(24, 28, 35), ForeColor = Color.WhiteSmoke, Margin = new Padding(3, 7, 6, 3) };
        _btnBrowseWav = CreateStyledButton("Browse");
        _toolTip.SetToolTip(_btnBrowseWav, "Open file browser to select a WAV audio file for analysis");
        
        _btnAnalyzeWav = CreateStyledButton("Analyze");
        _toolTip.SetToolTip(_btnAnalyzeWav, "Run signal classification analysis on the selected WAV file");
        
        _btnPlayWav = CreateStyledButton("Play Audio");
        _toolTip.SetToolTip(_btnPlayWav, "Play the selected WAV file through your audio output device");
        wavRow.Controls.AddRange(new Control[] { _txtWavPath, _btnBrowseWav, _btnAnalyzeWav, _btnPlayWav });
        controls.Controls.Add(wavRow, 0, 2);

        var testRow = CreateControlRow();
        testRow.Controls.Add(CreateRowLabel("SELF-TEST"));
        _btnGenTestFiles = CreateStyledButton("Generate Test Files");
        _toolTip.SetToolTip(_btnGenTestFiles, "Create sample WAV files with DMR, P25, NXDN, and YSF signals for testing the classifier");
        testRow.Controls.Add(_btnGenTestFiles);
        testRow.Controls.Add(new Label { Text = "DMR / P25 / NXDN / YSF", AutoSize = true, ForeColor = Color.Silver, Margin = new Padding(6, 10, 0, 0) });
        controls.Controls.Add(testRow, 0, 3);

        var dashboard = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.FromArgb(25, 30, 38),
            Padding = new Padding(8)
        };
        dashboard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
        dashboard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
        dashboard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38));

        var status = CreateCard("SIGNAL STATUS", out var statusBody);
        var statusStack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
        _lblPrimaryMode = new Label { Text = "WAITING FOR SIGNAL", Font = new Font("Segoe UI", 15F, FontStyle.Bold), ForeColor = Color.FromArgb(105, 200, 245), AutoSize = true, Margin = new Padding(0, 2, 0, 6) };
        _lblEncryptionBanner = new Label { Text = "NO LOCK", Font = new Font("Segoe UI", 11F, FontStyle.Bold), ForeColor = Color.Silver, AutoSize = true, Margin = new Padding(0, 0, 0, 6) };
        _lblMorseText = new Label { Text = "Morse: --", Font = new Font("Consolas", 10F), ForeColor = Color.FromArgb(140, 220, 165), AutoSize = true, Margin = new Padding(0, 0, 0, 6) };
        _lblCaptureDebug = new Label { Text = "Capture: not started", ForeColor = Color.Silver, AutoSize = true, MaximumSize = new Size(320, 0) };
        statusStack.Controls.AddRange(new Control[] { _lblPrimaryMode, _lblEncryptionBanner, _lblMorseText, _lblCaptureDebug });
        statusBody.Controls.Add(statusStack);
        dashboard.Controls.Add(status, 0, 0);

        var metrics = CreateCard("SIGNAL & TELEMETRY", out var metricsBody);
        var metricsLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        metricsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        metricsLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _signalMeter = new SignalMeterControl { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 4) };
        metricsLayout.Controls.Add(_signalMeter, 0, 0);
        var telemetry = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 5, AutoScroll = true };
        telemetry.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65));
        telemetry.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35));
        string[] labels = { "Occupied BW", "Symbol rate", "Sync lock", "Payload entropy", "4-FSK eye" };
        _telemetryValues = new Label[labels.Length];
        for (int i = 0; i < labels.Length; i++)
        {
            telemetry.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            telemetry.Controls.Add(new Label { Text = labels[i], AutoSize = true, ForeColor = Color.Silver, Margin = new Padding(0, 1, 4, 1) }, 0, i);
            _telemetryValues[i] = new Label { Text = "N/A", AutoSize = true, Margin = new Padding(0, 1, 0, 1) };
            telemetry.Controls.Add(_telemetryValues[i], 1, i);
        }
        metricsLayout.Controls.Add(telemetry, 0, 1);
        metricsBody.Controls.Add(metricsLayout);
        dashboard.Controls.Add(metrics, 1, 0);

        var scan = CreateCard("AUDIO SOURCE SCAN", out var scanBody);
        _lblScanResults = new TextBox
        {
            Text = "Select Scan Sources to inspect audio devices.",
            Dock = DockStyle.Fill,
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            ReadOnly = true,
            BackColor = Color.FromArgb(20, 24, 31),
            ForeColor = Color.WhiteSmoke,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Consolas", 9F)
        };
        scanBody.Controls.Add(_lblScanResults);
        dashboard.Controls.Add(scan, 2, 0);
        dashboardSplit.Panel1.Controls.Add(dashboard);

        var visualizer = CreateCard("SPECTRUM & EYE DIAGRAM", out var visualizerBody);
        _spectrumAndEyeControl = new SpectrumAndEyeControl { Dock = DockStyle.Fill };
        visualizerBody.Controls.Add(_spectrumAndEyeControl);
        dashboardSplit.Panel2.Controls.Add(visualizer);

        var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Color.FromArgb(25, 30, 38), Padding = new Padding(8) };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60));
        var scoreboard = CreateCard("PROTOCOL SCOREBOARD", out var scoreboardBody);
        _lstProtocolScores = new ListView
        {
            Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true,
            GridLines = true, HeaderStyle = ColumnHeaderStyle.Nonclickable,
            Font = new Font("Consolas", 9F), BackColor = Color.FromArgb(20, 24, 31), ForeColor = Color.WhiteSmoke
        };
        _lstProtocolScores.Columns.Add("Protocol", 120);
        _lstProtocolScores.Columns.Add("Confidence", 120);
        _lstProtocolScores.Columns.Add("Sync", 70);
        _lstProtocolScores.Columns.Add("Encryption", 120);
        scoreboardBody.Controls.Add(_lstProtocolScores);
        bottom.Controls.Add(scoreboard, 0, 0);
        var log = CreateCard("EVENT LOG", out var logBody);
        _txtLog = new RichTextBox
        {
            Dock = DockStyle.Fill, ReadOnly = true, ScrollBars = RichTextBoxScrollBars.Vertical,
            Font = new Font("Consolas", 9F), BackColor = Color.FromArgb(20, 24, 31),
            ForeColor = Color.WhiteSmoke, BorderStyle = BorderStyle.FixedSingle
        };
        logBody.Controls.Add(_txtLog);
        bottom.Controls.Add(log, 1, 0);
        contentSplit.Panel2.Controls.Add(bottom);

        _btnRefreshDevices.Click += BtnRefreshDevices_Click;
        _btnToggleListen.Click += BtnToggleListen_Click;
        _btnTestPlayback.Click += BtnTestPlayback_Click;
        _btnSetDefault.Click += BtnSetDefault_Click;
        _btnScanSources.Click += BtnScanSources_Click;
        _btnSettings.Click += (s, e) => { using var settings = new SettingsForm(_settings); settings.ShowDialog(this); };
        _btnStartRecord.Click += BtnStartRecord_Click;
        _btnStopRecord.Click += BtnStopRecord_Click;
        _btnPlayRecorded.Click += BtnPlayRecorded_Click;
        _rbLiveMode.CheckedChanged += (s, e) => { if (_rbLiveMode.Checked) EnableLiveMode(); };
        _rbFileMode.CheckedChanged += (s, e) => { if (_rbFileMode.Checked) EnableFileMode(); };
        _btnBrowseWav.Click += BtnBrowseWav_Click;
        _btnAnalyzeWav.Click += BtnAnalyzeWav_Click;
        _btnPlayWav.Click += BtnPlayWav_Click;
        _btnGenTestFiles.Click += BtnGenTestFiles_Click;

        _silenceWatchdogTimer = new System.Windows.Forms.Timer { Interval = 150 };
        _silenceWatchdogTimer.Tick += SilencWatchdogTimer_Tick;
        Shown += (s, e) =>
        {
            SetInitialSplit(topSplit, controls.Height + controlsScroll.Padding.Vertical);
            SetInitialSplit(contentSplit, (int)(contentSplit.ClientSize.Height * 0.64));
            SetInitialSplit(dashboardSplit, (int)(dashboardSplit.ClientSize.Height * 0.64));
            _rbLiveMode.Checked = true;
        };
    }

    private void MainForm_FormClosing(object? sender, FormClosingEventArgs e)
    {
        // Stop live capture and dispose resources to prevent freeze on close
        if (_capture != null)
        {
            try
            {
                _capture.StopRecording();
                _capture.Dispose();
                _capture = null;
            }
            catch { /* Ignore disposal errors during close */ }
        }

        // Stop recording if active
        if (_recordingWriter != null)
        {
            try
            {
                _recordingWriter.Dispose();
                _recordingWriter = null;
            }
            catch { /* Ignore disposal errors during close */ }
        }

        // Cancel any ongoing analysis
        _analysisCts?.Cancel();

        // Stop timers
        _silenceWatchdogTimer?.Stop();
        _signalMeterTimer?.Stop();

        // Dispose audio reader if playing
        if (_audioReader != null)
        {
            try
            {
                _audioReader.Dispose();
                _audioReader = null;
            }
            catch { /* Ignore disposal errors during close */ }
        }

        // Dispose tooltip
        _toolTip?.Dispose();

        Log("Form closing - resources cleaned up");
    }

    private static SplitContainer CreateHorizontalSplit() => new()
    {
        Dock = DockStyle.Fill,
        Orientation = Orientation.Horizontal,
        SplitterWidth = 7,
        BackColor = Color.FromArgb(75, 96, 116),
        Panel1MinSize = 0,
        Panel2MinSize = 0
    };

    private static void SetInitialSplit(SplitContainer split, int distance)
    {
        int max = split.ClientSize.Height - split.SplitterWidth - split.Panel2MinSize;
        if (max >= split.Panel1MinSize)
            split.SplitterDistance = Math.Clamp(distance, split.Panel1MinSize, max);
    }

    private static FlowLayoutPanel CreateControlRow() => new()
    {
        Dock = DockStyle.Fill,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        WrapContents = true,
        Margin = Padding.Empty
    };

    private static Label CreateRowLabel(string text) => new()
    {
        Text = text,
        Width = 110,
        Height = 30,
        TextAlign = ContentAlignment.MiddleLeft,
        ForeColor = Color.FromArgb(153, 183, 205),
        Font = new Font("Segoe UI", 8F, FontStyle.Bold),
        Margin = new Padding(0, 3, 4, 3)
    };

    private static Button CreateStyledButton(string text)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            MinimumSize = new Size(75, 32),
            Margin = new Padding(3, 2, 3, 2),
            Padding = new Padding(6, 0, 6, 0),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(55, 66, 81),
            ForeColor = Color.WhiteSmoke,
            UseVisualStyleBackColor = false
        };
        button.FlatAppearance.BorderColor = Color.FromArgb(83, 105, 125);
        button.FlatAppearance.MouseOverBackColor = Color.FromArgb(65, 92, 113);
        return button;
    }

    private static TableLayoutPanel CreateCard(string title, out Panel body)
    {
        var card = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
            Padding = new Padding(10), Margin = new Padding(4),
            BackColor = Color.FromArgb(35, 41, 51)
        };
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        card.Controls.Add(new Label
        {
            Text = title, AutoSize = true, UseMnemonic = false, Margin = new Padding(0, 0, 0, 6),
            ForeColor = Color.FromArgb(145, 190, 215), Font = new Font("Segoe UI", 9F, FontStyle.Bold)
        }, 0, 0);
        body = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        card.Controls.Add(body, 0, 1);
        return card;
    }
}
