using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using NAudio.CoreAudioApi;

namespace SignalClassifier.Workbench;

/// <summary>
/// Tabbed settings dialog for the Signal Classifier Workbench.
/// </summary>
public sealed class SettingsForm : Form
{
    private readonly AppSettings _settings;
    private readonly MMDeviceEnumerator _enumerator = new();

    // Audio tab controls
    private ComboBox? _cmbRenderDevices;
    private ComboBox? _cmbPlaybackDevices;
    private NumericUpDown? _nudOutputLatency;
    private CheckBox? _chkAutoStartLive;

    // DSP tab controls
    private NumericUpDown? _nudSquelchThreshold;
    private NumericUpDown? _nudAgcAttack;
    private NumericUpDown? _nudAgcDecay;
    private NumericUpDown? _nudDcBlocker;

    // Morse tab controls
    private NumericUpDown? _nudMorseEnergyThreshold;
    private NumericUpDown? _nudMorseMinWpm;
    private NumericUpDown? _nudMorseMaxWpm;

    // Display tab controls
    private NumericUpDown? _nudRefreshFps;
    private NumericUpDown? _nudLogMaxLines;
    private CheckBox? _chkShowGrid;

    // General tab controls
    private TextBox? _txtTestSignalFolder;
    private TextBox? _txtDefaultWavFolder;
    private Button? _btnBrowseTestSignal;
    private Button? _btnBrowseDefaultWav;

    // Dialog buttons
    private Button? _btnOk;
    private Button? _btnCancel;
    private Button? _btnApply;

    public SettingsForm(AppSettings settings)
    {
        _settings = settings;

        Text = "Settings";
        Size = new Size(760, 580);
        MinimumSize = new Size(700, 520);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Color.FromArgb(20, 24, 31);
        ForeColor = Color.WhiteSmoke;
        Font = new Font("Segoe UI", 9F);
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = false;
        MaximizeBox = false;

        BuildLayout();
        PopulateDevices();
        LoadSettingsIntoControls();
    }

    private void BuildLayout()
    {
        var outer = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(16),
        };
        outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        outer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        outer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        outer.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        outer.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        outer.Controls.Add(new Label
        {
            Text = "SETTINGS",
            AutoSize = true,
            Font = new Font("Segoe UI", 14F, FontStyle.Bold),
            ForeColor = Color.FromArgb(145, 190, 215),
            Margin = new Padding(3, 0, 0, 12)
        }, 0, 0);

        var navigation = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            WrapContents = true,
            Margin = new Padding(0, 0, 0, 8)
        };
        var pageHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(35, 41, 51),
            Margin = Padding.Empty
        };
        var pages = new[]
        {
            ("Audio", CreateAudioTab()),
            ("DSP", CreateDspTab()),
            ("Morse (CW)", CreateMorseTab()),
            ("Display", CreateDisplayTab()),
            ("General", CreateGeneralTab())
        };
        var navigationButtons = new Button[pages.Length];
        for (int i = 0; i < pages.Length; i++)
        {
            var (title, page) = pages[i];
            page.Dock = DockStyle.Fill;
            page.Visible = false;
            StylePage(page);
            pageHost.Controls.Add(page);

            var button = CreateStyledButton(title, 95);
            navigationButtons[i] = button;
            navigation.Controls.Add(button);
            button.Click += (s, e) =>
            {
                foreach (var item in pages)
                    item.Item2.Visible = false;
                foreach (var navButton in navigationButtons)
                    navButton.BackColor = Color.FromArgb(55, 66, 81);
                button.BackColor = Color.FromArgb(49, 102, 127);
                page.Visible = true;
                page.BringToFront();
            };
        }
        pages[0].Item2.Visible = true;
        navigationButtons[0].BackColor = Color.FromArgb(49, 102, 127);
        outer.Controls.Add(navigation, 0, 1);
        outer.Controls.Add(pageHost, 0, 2);

        // Button panel
        var btnPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            Padding = new Padding(0, 10, 0, 0),
        };

        _btnOk = CreateStyledButton("OK", 80);
        _btnCancel = CreateStyledButton("Cancel", 80);
        _btnApply = CreateStyledButton("Apply", 80);

        _btnOk.Click += (s, e) => { SaveSettings(); DialogResult = DialogResult.OK; Close(); };
        _btnCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
        _btnApply.Click += (s, e) => { SaveSettings(); };

        btnPanel.Controls.Add(_btnOk);
        btnPanel.Controls.Add(_btnCancel);
        btnPanel.Controls.Add(_btnApply);

        outer.Controls.Add(btnPanel, 0, 3);

        Controls.Add(outer);
        AcceptButton = _btnOk;
        CancelButton = _btnCancel;
    }

    private Panel CreateAudioTab()
    {
        var page = new Panel();
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 5,
            Padding = new Padding(15),
        };
        panel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.AutoSize));
        panel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100f));
        panel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.AutoSize));
        panel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.AutoSize));
        panel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.AutoSize));
        panel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.AutoSize));
        panel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 100f));

        panel.Controls.Add(new Label { Text = "WASAPI Loopback (Capture) Device:", AutoSize = true }, 0, 0);
        _cmbRenderDevices = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
        panel.Controls.Add(_cmbRenderDevices, 1, 0);

        panel.Controls.Add(new Label { Text = "Playback (Output) Device:", AutoSize = true }, 0, 1);
        _cmbPlaybackDevices = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
        panel.Controls.Add(_cmbPlaybackDevices, 1, 1);

        panel.Controls.Add(new Label { Text = "Output Latency (ms):", AutoSize = true }, 0, 2);
        _nudOutputLatency = new NumericUpDown { Minimum = 50, Maximum = 1000, Value = 100, Dock = DockStyle.Fill };
        panel.Controls.Add(_nudOutputLatency, 1, 2);

        panel.Controls.Add(new Label { Text = "Auto-start live capture on launch:", AutoSize = true }, 0, 3);
        _chkAutoStartLive = new CheckBox { Dock = DockStyle.Fill };
        panel.Controls.Add(_chkAutoStartLive, 1, 3);

        page.Controls.Add(panel);
        return page;
    }

    private Panel CreateDspTab()
    {
        var page = new Panel();
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 5,
            Padding = new Padding(15),
        };
        panel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.AutoSize));
        panel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100f));
        panel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.AutoSize));
        panel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.AutoSize));
        panel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.AutoSize));
        panel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.AutoSize));
        panel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 100f));

        panel.Controls.Add(new Label { Text = "Squelch Threshold (RMS):", AutoSize = true }, 0, 0);
        _nudSquelchThreshold = new NumericUpDown { Minimum = 0.001m, Maximum = 0.1m, Increment = 0.001m, DecimalPlaces = 4, Value = 0.004m, Dock = DockStyle.Fill };
        panel.Controls.Add(_nudSquelchThreshold, 1, 0);

        panel.Controls.Add(new Label { Text = "AGC Attack Coefficient:", AutoSize = true }, 0, 1);
        _nudAgcAttack = new NumericUpDown { Minimum = 0.01m, Maximum = 1m, Increment = 0.01m, DecimalPlaces = 2, Value = 0.1m, Dock = DockStyle.Fill };
        panel.Controls.Add(_nudAgcAttack, 1, 1);

        panel.Controls.Add(new Label { Text = "AGC Decay Coefficient:", AutoSize = true }, 0, 2);
        _nudAgcDecay = new NumericUpDown { Minimum = 0.001m, Maximum = 0.1m, Increment = 0.001m, DecimalPlaces = 4, Value = 0.002m, Dock = DockStyle.Fill };
        panel.Controls.Add(_nudAgcDecay, 1, 2);

        panel.Controls.Add(new Label { Text = "DC Blocker Coefficient:", AutoSize = true }, 0, 3);
        _nudDcBlocker = new NumericUpDown { Minimum = 0.9m, Maximum = 1m, Increment = 0.001m, DecimalPlaces = 3, Value = 0.996m, Dock = DockStyle.Fill };
        panel.Controls.Add(_nudDcBlocker, 1, 3);

        page.Controls.Add(panel);
        return page;
    }

    private Panel CreateMorseTab()
    {
        var page = new Panel();
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 4,
            Padding = new Padding(15),
        };
        panel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.AutoSize));
        panel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100f));
        panel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.AutoSize));
        panel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.AutoSize));
        panel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.AutoSize));
        panel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 100f));

        panel.Controls.Add(new Label { Text = "Energy Threshold:", AutoSize = true }, 0, 0);
        _nudMorseEnergyThreshold = new NumericUpDown { Minimum = 0.001m, Maximum = 1m, Increment = 0.001m, DecimalPlaces = 3, Value = 0.05m, Dock = DockStyle.Fill };
        panel.Controls.Add(_nudMorseEnergyThreshold, 1, 0);

        panel.Controls.Add(new Label { Text = "Min WPM:", AutoSize = true }, 0, 1);
        _nudMorseMinWpm = new NumericUpDown { Minimum = 1, Maximum = 100, Value = 5, Dock = DockStyle.Fill };
        panel.Controls.Add(_nudMorseMinWpm, 1, 1);

        panel.Controls.Add(new Label { Text = "Max WPM:", AutoSize = true }, 0, 2);
        _nudMorseMaxWpm = new NumericUpDown { Minimum = 1, Maximum = 200, Value = 60, Dock = DockStyle.Fill };
        panel.Controls.Add(_nudMorseMaxWpm, 1, 2);

        page.Controls.Add(panel);
        return page;
    }

    private Panel CreateDisplayTab()
    {
        var page = new Panel();
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 4,
            Padding = new Padding(15),
        };
        panel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.AutoSize));
        panel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100f));
        panel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.AutoSize));
        panel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.AutoSize));
        panel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.AutoSize));
        panel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 100f));

        panel.Controls.Add(new Label { Text = "Spectrum Refresh (FPS):", AutoSize = true }, 0, 0);
        _nudRefreshFps = new NumericUpDown { Minimum = 1, Maximum = 60, Value = 10, Dock = DockStyle.Fill };
        panel.Controls.Add(_nudRefreshFps, 1, 0);

        panel.Controls.Add(new Label { Text = "Max Log Lines:", AutoSize = true }, 0, 1);
        _nudLogMaxLines = new NumericUpDown { Minimum = 100, Maximum = 10000, Increment = 100, Value = 1000, Dock = DockStyle.Fill };
        panel.Controls.Add(_nudLogMaxLines, 1, 1);

        panel.Controls.Add(new Label { Text = "Show Spectrum Grid Lines:", AutoSize = true }, 0, 2);
        _chkShowGrid = new CheckBox { Dock = DockStyle.Fill };
        panel.Controls.Add(_chkShowGrid, 1, 2);

        page.Controls.Add(panel);
        return page;
    }

    private Panel CreateGeneralTab()
    {
        var page = new Panel();
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 5,
            Padding = new Padding(15),
        };
        panel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.AutoSize));
        panel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100f));
        panel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.AutoSize));
        panel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.AutoSize));
        panel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.AutoSize));
        panel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.AutoSize));
        panel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 100f));

        panel.Controls.Add(new Label { Text = "Test Signal Folder:", AutoSize = true }, 0, 0);
        _txtTestSignalFolder = new TextBox { Dock = DockStyle.Fill, ReadOnly = true };
        panel.Controls.Add(_txtTestSignalFolder, 1, 0);
        _btnBrowseTestSignal = CreateStyledButton("Browse...", 80);
        _btnBrowseTestSignal.Click += (s, e) => BrowseFolder(_txtTestSignalFolder!);
        panel.Controls.Add(_btnBrowseTestSignal, 1, 1);

        panel.Controls.Add(new Label { Text = "Default WAV Folder:", AutoSize = true }, 0, 2);
        _txtDefaultWavFolder = new TextBox { Dock = DockStyle.Fill, ReadOnly = true };
        panel.Controls.Add(_txtDefaultWavFolder, 1, 2);
        _btnBrowseDefaultWav = CreateStyledButton("Browse...", 80);
        _btnBrowseDefaultWav.Click += (s, e) => BrowseFolder(_txtDefaultWavFolder!);
        panel.Controls.Add(_btnBrowseDefaultWav, 1, 3);

        page.Controls.Add(panel);
        return page;
    }

    private void PopulateDevices()
    {
        try
        {
            var renderDevices = _enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
            _cmbRenderDevices!.Items.Clear();
            foreach (var dev in renderDevices)
                _cmbRenderDevices.Items.Add(dev.FriendlyName);

            var playbackDevices = _enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
            _cmbPlaybackDevices!.Items.Clear();
            foreach (var dev in playbackDevices)
                _cmbPlaybackDevices.Items.Add(dev.FriendlyName);

            // Select saved device or first available
            if (_cmbRenderDevices.Items.Count > 0)
            {
                var idx = _settings.SelectedRenderDeviceIndex >= 0 && _settings.SelectedRenderDeviceIndex < _cmbRenderDevices.Items.Count
                    ? _settings.SelectedRenderDeviceIndex : 0;
                _cmbRenderDevices.SelectedIndex = idx;
            }

            if (_cmbPlaybackDevices.Items.Count > 0)
            {
                var idx = 0;
                if (!string.IsNullOrEmpty(_settings.SelectedPlaybackDevice))
                {
                    idx = _cmbPlaybackDevices.Items.IndexOf(_settings.SelectedPlaybackDevice);
                    if (idx < 0) idx = 0;
                }
                _cmbPlaybackDevices.SelectedIndex = idx;
            }
        }
        catch
        {
            // Silent fail; devices will just be empty
        }
    }

    private void LoadSettingsIntoControls()
    {
        _nudOutputLatency!.Value = _settings.OutputLatencyMs;
        _chkAutoStartLive!.Checked = _settings.AutoStartLiveCapture;
        _nudSquelchThreshold!.Value = (decimal)_settings.SquelchThreshold;
        _nudAgcAttack!.Value = (decimal)_settings.AgcAttack;
        _nudAgcDecay!.Value = (decimal)_settings.AgcDecay;
        _nudDcBlocker!.Value = (decimal)_settings.DcBlockerCoeff;
        _nudMorseEnergyThreshold!.Value = (decimal)_settings.MorseEnergyThreshold;
        _nudMorseMinWpm!.Value = _settings.MorseMinWpm;
        _nudMorseMaxWpm!.Value = _settings.MorseMaxWpm;
        _nudRefreshFps!.Value = _settings.SpectrumRefreshFps;
        _nudLogMaxLines!.Value = _settings.LogMaxLines;
        _chkShowGrid!.Checked = _settings.ShowGridLines;
        _txtTestSignalFolder!.Text = _settings.TestSignalFolder;
        _txtDefaultWavFolder!.Text = _settings.DefaultWavFolder;
    }

    private void SaveSettings()
    {
        _settings.OutputLatencyMs = (int)_nudOutputLatency!.Value;
        _settings.AutoStartLiveCapture = _chkAutoStartLive!.Checked;
        _settings.SquelchThreshold = (float)_nudSquelchThreshold!.Value;
        _settings.AgcAttack = (float)_nudAgcAttack!.Value;
        _settings.AgcDecay = (float)_nudAgcDecay!.Value;
        _settings.DcBlockerCoeff = (float)_nudDcBlocker!.Value;
        _settings.MorseEnergyThreshold = (float)_nudMorseEnergyThreshold!.Value;
        _settings.MorseMinWpm = (int)_nudMorseMinWpm!.Value;
        _settings.MorseMaxWpm = (int)_nudMorseMaxWpm!.Value;
        _settings.SpectrumRefreshFps = (int)_nudRefreshFps!.Value;
        _settings.LogMaxLines = (int)_nudLogMaxLines!.Value;
        _settings.ShowGridLines = _chkShowGrid!.Checked;
        _settings.TestSignalFolder = _txtTestSignalFolder!.Text;
        _settings.DefaultWavFolder = _txtDefaultWavFolder!.Text;

        if (_cmbRenderDevices!.SelectedIndex >= 0)
        {
            _settings.SelectedRenderDeviceIndex = _cmbRenderDevices.SelectedIndex;
            _settings.SelectedRenderDevice = _cmbRenderDevices.SelectedItem?.ToString() ?? string.Empty;
        }

        if (_cmbPlaybackDevices!.SelectedIndex >= 0)
        {
            _settings.SelectedPlaybackDevice = _cmbPlaybackDevices.SelectedItem?.ToString() ?? string.Empty;
        }

        _settings.Save();
    }

    private void BrowseFolder(TextBox textBox)
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Select folder",
            SelectedPath = textBox.Text,
        };
        if (dialog.ShowDialog() == DialogResult.OK)
            textBox.Text = dialog.SelectedPath;
    }

    private static void StylePage(Control parent)
    {
        foreach (Control control in parent.Controls)
        {
            switch (control)
            {
                case Label label:
                    label.ForeColor = Color.FromArgb(190, 207, 220);
                    label.Margin = new Padding(3, 8, 18, 8);
                    break;
                case ComboBox combo:
                    combo.BackColor = Color.FromArgb(24, 28, 35);
                    combo.ForeColor = Color.WhiteSmoke;
                    combo.FlatStyle = FlatStyle.Flat;
                    combo.Margin = new Padding(3, 5, 3, 5);
                    break;
                case NumericUpDown numeric:
                    numeric.BackColor = Color.FromArgb(24, 28, 35);
                    numeric.ForeColor = Color.WhiteSmoke;
                    numeric.BorderStyle = BorderStyle.FixedSingle;
                    numeric.Margin = new Padding(3, 5, 3, 5);
                    break;
                case TextBox text:
                    text.BackColor = Color.FromArgb(24, 28, 35);
                    text.ForeColor = Color.WhiteSmoke;
                    text.BorderStyle = BorderStyle.FixedSingle;
                    text.Margin = new Padding(3, 5, 3, 5);
                    break;
                case CheckBox checkBox:
                    checkBox.ForeColor = Color.WhiteSmoke;
                    checkBox.Margin = new Padding(3, 5, 3, 5);
                    break;
            }
            if (control is Panel)
                StylePage(control);
        }
    }

    private Button CreateStyledButton(string text, int minWidth)
    {
        var btn = new Button
        {
            Text = text,
            AutoSize = true,
            FlatStyle = FlatStyle.Flat,
            Margin = new Padding(3, 2, 3, 2),
            Padding = new Padding(6, 0, 6, 0),
            Font = new System.Drawing.Font("Segoe UI", 9F, FontStyle.Regular),
            ForeColor = System.Drawing.Color.WhiteSmoke,
            BackColor = System.Drawing.Color.FromArgb(55, 66, 81),
            MinimumSize = new System.Drawing.Size(minWidth, 32),
            UseVisualStyleBackColor = false,
        };
        btn.FlatAppearance.BorderColor = System.Drawing.Color.FromArgb(83, 105, 125);
        btn.FlatAppearance.BorderSize = 1;
        btn.FlatAppearance.MouseOverBackColor = System.Drawing.Color.FromArgb(65, 92, 113);
        btn.FlatAppearance.MouseDownBackColor = System.Drawing.Color.FromArgb(100, 120, 140);
        return btn;
    }

    protected override void OnFormClosing(System.Windows.Forms.FormClosingEventArgs e)
    {
        _enumerator.Dispose();
        base.OnFormClosing(e);
    }
}