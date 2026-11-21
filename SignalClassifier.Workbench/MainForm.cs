using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using SignalClassifier.Core;
using SignalClassifier.Core.Models;
using SignalClassifier.Workbench.Controls;

namespace SignalClassifier.Workbench;

public partial class MainForm : Form
{
    private readonly SignalClassificationEngine _engine;
    private NAudio.Wave.WasapiLoopbackCapture? _capture;
    
    // Recording capability
    private WaveFileWriter? _recordingWriter;
    private bool _isRecording = false;
    private DateTime _recordingStartTime = DateTime.MinValue;
    private int _totalRecordedSamples = 0;
    
    // COM initialization for WASAPI loopback capture (must remain initialized)
    [DllImport("ole32.dll")]
    private static extern uint CoInitializeEx(IntPtr pvReserved, uint dwCoInit);
    
    private const uint COINIT_MULTITHREADED = 0x0;
    private const uint S_OK = 0;
    private const uint S_FALSE = 1;
    
    // Track COM initialization state to prevent double-initialization
    private static bool _comInitialized = false;
    private AudioFileReader? _audioReader;
    private System.Windows.Forms.Timer? _silenceWatchdogTimer;
    private DateTime _lastAudioPacketUtc;
    private bool _isListening;
    private CancellationTokenSource? _analysisCts;
    
    // Signal meter state
    private DateTime _lastSignalUpdate = DateTime.MinValue;
    private System.Windows.Forms.Timer? _signalMeterTimer;
    
    // Debug counters
    private int _dataAvailableCount = 0;
    private int _totalSamplesCaptured = 0;
    private DateTime _captureStartTime = DateTime.MinValue;

    // UI Controls - Top Control Bar
    private RadioButton? _rbLiveMode;
    
    // Removed unused fields: _statusDashboardPanel, _signalBufferIndex
    private RadioButton? _rbFileMode;
    private ComboBox? _cmbDevices;
    private Button? _btnRefreshDevices;
    private Button? _btnToggleListen;
    private Button? _btnTestPlayback;
    private Button? _btnSetDefault;
    private Button? _btnScanSources;
    private Button? _btnSettings;
    private TextBox? _txtWavPath;
    private Button? _btnBrowseWav;
    private Button? _btnAnalyzeWav;
    private Button? _btnPlayWav;
    private Button? _btnGenTestFiles;
    
    // Audio playback state
    private WaveOutEvent? _waveOut;
    
    // Recording controls
    private Button? _btnStartRecord;
    private Button? _btnStopRecord;
    private Label? _lblRecordingStatus;
    private string? _lastRecordedFilePath;
    private Button? _btnPlayRecorded;

    // App settings
    private readonly AppSettings _settings = AppSettings.Load();

    // UI Controls - Status Dashboard
    private Label? _lblPrimaryMode;
    private Label? _lblEncryptionBanner;
    private Label? _lblMorseText;
    private Label? _lblCaptureDebug;
    private TextBox? _lblScanResults;
    private Label[]? _telemetryValues;
    private SignalMeterControl? _signalMeter;
    
    // ToolTip for device selection help text
    private ToolTip? _deviceToolTip;

    // UI Controls - Protocol Scoreboard
    private ListView? _lstProtocolScores;
    private RichTextBox? _txtLog;

    // Custom controls
    private SpectrumAndEyeControl? _spectrumAndEyeControl;

    public MainForm()
    {
        _engine = new SignalClassificationEngine();
        _engine.OnClassificationUpdated += OnClassificationUpdated;

        InitializeComponent();
        InitializeEngine();
        
        // Create ToolTip for device selection help text
        _deviceToolTip = new ToolTip();
        _deviceToolTip.SetToolTip(_cmbDevices!, "WASAPI Loopback Capture requires ACTIVE playback on the selected device.\nFor Realtek Digital Output (S/PDIF), ensure audio is actually playing through it.");
        
        // Create a timer for periodic signal meter updates
        _signalMeterTimer = new System.Windows.Forms.Timer();
        
        // Initialize COM once at startup (required by NAudio WASAPI)
        InitializeCOMOnce();
    }
    
    /// <summary>
    /// Initializes COM once at application startup. Required by NAudio WASAPI classes.
    /// Must NOT be called again or unitialized during the application lifetime.
    /// </summary>
    private void InitializeCOMOnce()
    {
        if (_comInitialized) return;
        
        var hr = CoInitializeEx(IntPtr.Zero, COINIT_MULTITHREADED);
        _comInitialized = (hr == S_OK || hr == S_FALSE);
        
        if (_comInitialized)
        {
            Log("COM initialized for WASAPI loopback capture (once at startup)");
        }
        else
        {
            Log("⚠️  WARNING: COM initialization failed!");
        }
    }

    private void SignalMeterTimer_Tick(object? sender, EventArgs e)
    {
        if (!_isListening || _signalMeter == null || _capture == null) return;
        
        // Signal meter is now updated in real-time from DataAvailable events
        // This timer just provides periodic diagnostics and warnings
        
        var now = DateTime.UtcNow;
        var timeSinceLast = (now - _lastAudioPacketUtc).TotalMilliseconds;
        
        // Update debug label with detailed stats every second
        if ((now - _lastSignalUpdate).TotalMilliseconds >= 1000)
        {
            Log($"[DEBUG] Signal Meter: {_signalMeter.CurrentLevel}% (time since last packet: {timeSinceLast:F0}ms, isListening: {_isListening})");
            
            // Update debug label with detailed stats
            _lblCaptureDebug?.Invoke(() => 
            {
                var elapsed = (now - _captureStartTime).TotalSeconds;
                var captureRate = _totalSamplesCaptured > 0 ? (_totalSamplesCaptured / elapsed).ToString("F0") : "N/A";
                _lblCaptureDebug.Text = $"CAPTURE DEBUG: Events={_dataAvailableCount}, Samples={_totalSamplesCaptured}, Rate={captureRate}/s, Signal={_signalMeter.CurrentLevel}%";
            });
            
            // If signal meter shows 0% for extended period, warn user about potential playback issue
            if (_signalMeter.CurrentLevel == 0 && timeSinceLast > 2000)
            {
                Log("⚠️  WARNING: Signal meter at 0% for >2 seconds!");
                Log("   Possible causes:");
                Log("   1. No audio playing through selected device");
                Log("   2. Device not set as default playback");
                Log("   3. Driver doesn't support loopback on this device");
                Log("   4. Digital output may need cable connected to activate");
                Log("   5. Windows muted the digital output");
                
                // Check if device is muted
                try
                {
                    var enumerator = new MMDeviceEnumerator();
                    var devices = enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
                    var selectedIndex = _cmbDevices?.SelectedIndex ?? -1;
                    if (selectedIndex >= 0 && selectedIndex < devices.Count)
                    {
                        var device = devices.ElementAt(selectedIndex);
                        bool isMuted = device.AudioEndpointVolume.Mute;
                        Log($"   Device Muted Status: {isMuted}");
                    }
                }
                catch (Exception ex)
                {
                    Log($"   Could not check mute status: {ex.Message}");
                }
            }
            
            _lastSignalUpdate = now;
        }
    }

    private void InitializeEngine()
    {
        _lastAudioPacketUtc = DateTime.UtcNow;
        Log("Signal Classification Engine initialized");
        
        // Reset signal meter to 0 on startup
        if (_signalMeter != null)
        {
            _signalMeter.CurrentLevel = 0;
        }
    }

    private void EnableLiveMode()
    {
        StopAudioPlayback();
        PopulateDeviceList();
        
        // Reset signal meter and timestamp when switching to live mode
        _lastAudioPacketUtc = DateTime.UtcNow;
        if (_signalMeter != null)
        {
            _signalMeter.CurrentLevel = 0;
        }
        
        Log("Switched to Live WASAPI Loopback mode");
    }

    private void BtnToggleListen_Click(object? sender, EventArgs e)
    {
        if (_rbLiveMode!.Checked && !_isListening)
        {
            StartLiveCapture();
        }
        else if (_isListening)
        {
            StopLiveCapture();
        }
    }

    private void BtnTestPlayback_Click(object? sender, EventArgs e)
    {
        Log("═══════════════════════════════════════════════════════════");
        Log("🔊 PLAYBACK TEST MODE");
        Log("═══════════════════════════════════════════════════════════");
        
        var deviceIndex = _cmbDevices!.SelectedIndex;
        if (deviceIndex < 0)
        {
            Log("ERROR: No audio device selected");
            return;
        }

        var enumerator = new MMDeviceEnumerator();
        var devices = enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
        var device = devices.ElementAt(deviceIndex);

        Log($"Testing playback on: {device.FriendlyName}");
        Log($"Device ID: {device.ID ?? "N/A"}");
        
        // Check if this is the default playback device
        var defaultPlayback = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        bool isDefault = device.ID == defaultPlayback.ID;
        Log($"Is Default Playback Device: {isDefault}");
        
        if (!isDefault)
        {
            Log("⚠️  WARNING: This is NOT the default playback device!");
            Log("   WASAPI Loopback may not capture audio unless this device is set as default.");
            Log("   To fix: Right-click speaker icon → Sound settings → Playback tab");
            Log("   Select this device → Set as Default");
        }
        
        // Check mute status
        try
        {
            bool isMuted = device.AudioEndpointVolume.Mute;
            Log($"Device Muted: {isMuted}");
            if (isMuted)
            {
                Log("⚠️  Device is muted! Unmute it to test playback.");
            }
        }
        catch (Exception ex)
        {
            Log($"Could not check mute status: {ex.Message}");
        }
        
        // Check active audio sessions
        var sessionCount = device.AudioSessionManager.Sessions.Count;
        Log($"Active Audio Sessions: {sessionCount}");
        
        if (sessionCount == 0)
        {
            Log("⚠️  No active audio sessions detected!");
            Log("   This means no application is currently playing audio through this device.");
            Log("   To test: Open Windows Media Player or any media player and play a sound");
            Log("   while this device is selected as default playback.");
        }
        
        // Check if digital output needs cable
        bool isDigital = device.FriendlyName.Contains("Digital", StringComparison.OrdinalIgnoreCase) ||
                        device.FriendlyName.Contains("SPDIF", StringComparison.OrdinalIgnoreCase);
        if (isDigital)
        {
            Log("⚠️  DIGITAL OUTPUT DETECTED:");
            Log("   Some Realtek S/PDIF outputs require a cable to be connected");
            Log("   to activate the output. Try connecting an optical cable.");
            Log("   Without a cable, the output may be disabled or silent.");
        }
        
        Log("═══════════════════════════════════════════════════════════");
        Log("NEXT STEPS:");
        Log("1. If not default: Set this device as Windows default playback");
        Log("2. Unmute the device if muted");
        Log("3. Play audio (music, system sounds) through this device");
        Log("4. Watch for 'Active Audio Sessions' to increase");
        Log("5. Then try 'Start Live Tap' again");
        Log("═══════════════════════════════════════════════════════════");
    }

    private void BtnSetDefault_Click(object? sender, EventArgs e)
    {
        var deviceIndex = _cmbDevices!.SelectedIndex;
        if (deviceIndex < 0)
        {
            Log("ERROR: No audio device selected");
            return;
        }

        var enumerator = new MMDeviceEnumerator();
        var devices = enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
        var device = devices.ElementAt(deviceIndex);

        try
        {
            // Note: SetDefaultAudioEndpoint requires admin privileges and may fail in some scenarios
            // We'll provide instructions instead of attempting the API call
            Log("ℹ️  MANUAL INSTRUCTION:");
            Log("   To set this device as default playback:");
            Log("   1. Right-click speaker icon in system tray");
            Log("   2. Select 'Sound settings' or 'Sounds'");
            Log("   3. Go to 'Playback' tab");
            Log("   4. Find and select '" + device.FriendlyName + "'");
            Log("   5. Click 'Set as Default'");
            Log("   6. Click OK");
            Log("");
            Log("After setting as default, play audio through this device.");
            Log("Then click 'Start Live Tap' to begin loopback capture.");
        }
        catch (Exception ex)
        {
            Log($"❌ Error setting default: {ex.Message}");
            Log("   This may require administrator privileges or the device may be in use.");
        }
    }

    private async void BtnScanSources_Click(object? sender, EventArgs e)
    {
        try
        {
            Log("═══════════════════════════════════════════════════════════");
            Log("🔍 AUDIO SOURCE SCANNER - ACTIVE SIGNAL DETECTION");
            Log("═══════════════════════════════════════════════════════════");
            
            _btnScanSources.Enabled = false;
            if (_lblScanResults != null)
            {
                _lblScanResults.Text = "SCANNING... Please wait...";
                _lblScanResults.Refresh();
            }
            
            // Run scan on background thread
            var scanResults = await Task.Run(() => ScanAllAudioSources());
            
            Log($"SCAN RESULTS LENGTH: {scanResults.Length} characters");
            Log($"First 200 chars:\n{scanResults.Substring(0, Math.Min(200, scanResults.Length))}");
            
            // Update UI on main thread
            if (_lblScanResults != null)
            {
                try
                {
                    if (_lblScanResults.InvokeRequired)
                    {
                        _lblScanResults.Invoke(new Action(() => 
                        {
                            _lblScanResults.Text = scanResults;
                            _lblScanResults.Refresh();
                            _btnScanSources.Enabled = true;
                        }));
                    }
                    else
                    {
                        _lblScanResults.Text = scanResults;
                        _lblScanResults.Refresh();
                        _btnScanSources.Enabled = true;
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Error updating UI: {ex.Message}\n\nType: {ex.GetType().Name}", "UI Update Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    _btnScanSources?.Invoke(() => { _btnScanSources.Enabled = true; });
                }
            }
            else
            {
                MessageBox.Show("Scan results TextBox not found!", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                _btnScanSources?.Invoke(() => { _btnScanSources.Enabled = true; });
            }
            
            Log("═══════════════════════════════════════════════════════════");
            Log("SCAN COMPLETE - Review results above");
            Log("═══════════════════════════════════════════════════════════");
        }
        catch (Exception ex)
        {
            Log($"❌ SCAN ERROR: {ex.Message}");
            Log($"Stack: {ex.StackTrace}");
            
            if (_lblScanResults != null)
            {
                if (_lblScanResults.InvokeRequired)
                {
                    _lblScanResults.Invoke(new Action(() => 
                    {
                        _lblScanResults.Text = $"ERROR: {ex.Message}\n\nClick '🔍 Scan Sources' again to retry.";
                        _btnScanSources.Enabled = true;
                    }));
                }
                else
                {
                    _lblScanResults.Text = $"ERROR: {ex.Message}\n\nClick '🔍 Scan Sources' again to retry.";
                    _btnScanSources.Enabled = true;
                }
            }
        }
    }

    private string ScanAllAudioSources()
    {
        try
        {
            var enumerator = new MMDeviceEnumerator();
            var renderDevices = enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
            var captureDevices = enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active);
            
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("═══════════════════════════════════════════════════════════");
            sb.AppendLine("🔍 AUDIO SOURCE SCAN RESULTS");
            sb.AppendLine("═══════════════════════════════════════════════════════════");
            sb.AppendLine($"Scan Time: {DateTime.Now:HH:mm:ss.fff}");
            sb.AppendLine("");
            
            // Scan RENDER (playback) devices - what's actually playing audio
            sb.AppendLine("📤 RENDER DEVICES (Playback Output):");
            sb.AppendLine("   These are speakers/headphones/digital outputs sending audio OUT:");
            sb.AppendLine("");
            
            int renderIndex = 0;
            foreach (var device in renderDevices)
            {
                renderIndex++;
                var volumeLevel = GetDeviceVolumeLevel(device);
                var sessionCount = device.AudioSessionManager.Sessions.Count;
                var isDefault = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia).ID == device.ID;
                var isMuted = device.AudioEndpointVolume.Mute;
                
                sb.AppendLine($"   [{renderIndex}] {device.FriendlyName}");
                sb.AppendLine($"       ID: {device.ID}");
                sb.AppendLine($"       Volume Level: {volumeLevel:F2}% (RMS)");
                sb.AppendLine($"       Active Sessions: {sessionCount}");
                sb.AppendLine($"       Is Default: {(isDefault ? "✅ YES" : "❌ NO")}");
                sb.AppendLine($"       Muted: {(isMuted ? "⚠️ YES" : "❌ NO")}");
                
                // Classify the device
                if (volumeLevel > 5.0)
                {
                    sb.AppendLine($"       ⭐⭐⭐ SIGNAL DETECTED! Strong audio activity.");
                }
                else if (volumeLevel > 1.0)
                {
                    sb.AppendLine($"       ⭐ Signal detected. Low-level audio activity.");
                }
                else if (sessionCount > 0)
                {
                    sb.AppendLine($"       ℹ️ No signal, but sessions active. Audio may be silent.");
                }
                else
                {
                    sb.AppendLine($"       ❌ NO SIGNAL - Device is idle or muted.");
                }
                
                // Special warnings for digital outputs
                if (device.FriendlyName.Contains("Digital", StringComparison.OrdinalIgnoreCase) ||
                    device.FriendlyName.Contains("SPDIF", StringComparison.OrdinalIgnoreCase))
                {
                    sb.AppendLine($"       ⚠️ DIGITAL OUTPUT: May require cable connected to activate.");
                }
                
                sb.AppendLine("");
            }
            
            if (renderIndex == 0)
            {
                sb.AppendLine("   No render devices found!");
                sb.AppendLine("");
            }
            
            // Scan CAPTURE (input) devices - what's receiving audio
            sb.AppendLine("📥 CAPTURE DEVICES (Input/Microphone):");
            sb.AppendLine("   These are microphones/recording inputs receiving audio IN:");
            sb.AppendLine("");
            
            int captureIndex = 0;
            foreach (var device in captureDevices)
            {
                captureIndex++;
                var volumeLevel = GetDeviceVolumeLevel(device);
                var sessionCount = device.AudioSessionManager.Sessions.Count;
                
                sb.AppendLine($"   [{captureIndex}] {device.FriendlyName}");
                sb.AppendLine($"       ID: {device.ID}");
                sb.AppendLine($"       Volume Level: {volumeLevel:F2}% (RMS)");
                sb.AppendLine($"       Active Sessions: {sessionCount}");
                
                if (volumeLevel > 5.0)
                {
                    sb.AppendLine($"       ⭐⭐⭐ SIGNAL DETECTED! Strong audio activity.");
                }
                else if (volumeLevel > 1.0)
                {
                    sb.AppendLine($"       ⭐ Signal detected. Low-level audio activity.");
                }
                else if (sessionCount > 0)
                {
                    sb.AppendLine($"       ℹ️ No signal, but sessions active.");
                }
                else
                {
                    sb.AppendLine($"       ❌ NO SIGNAL - Device is idle or muted.");
                }
                
                sb.AppendLine("");
            }
            
            if (captureIndex == 0)
            {
                sb.AppendLine("   No capture devices found!");
                sb.AppendLine("");
            }
            
            // Summary and recommendations
            sb.AppendLine("═══════════════════════════════════════════════════════════");
            sb.AppendLine("📊 SUMMARY & RECOMMENDATIONS:");
            sb.AppendLine("═══════════════════════════════════════════════════════════");
            sb.AppendLine("");
            
            var devicesWithSignal = renderDevices.Where(d => GetDeviceVolumeLevel(d) > 5.0).ToList();
            var defaultDevice = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            var defaultVolume = GetDeviceVolumeLevel(defaultDevice);
            
            if (devicesWithSignal.Count > 0)
            {
                sb.AppendLine("✅ DEVICES WITH ACTIVE SIGNAL:");
                foreach (var device in devicesWithSignal)
                {
                    sb.AppendLine($"   • {device.FriendlyName} ({GetDeviceVolumeLevel(device):F1}% volume)");
                }
                sb.AppendLine("");
            }
            
            if (defaultVolume > 5.0)
            {
                sb.AppendLine("✅ DEFAULT DEVICE HAS SIGNAL:");
                sb.AppendLine($"   • {defaultDevice.FriendlyName} ({defaultVolume:F1}% volume)");
                sb.AppendLine("   This device should work for loopback capture!");
                sb.AppendLine("");
            }
            
            if (defaultVolume < 1.0 && defaultVolumeLevel(enumerator, defaultDevice))
            {
                sb.AppendLine("⚠️  DEFAULT DEVICE IS SILENT:");
                sb.AppendLine($"   • {defaultDevice.FriendlyName}");
                sb.AppendLine("   No audio is playing through your default device.");
                sb.AppendLine("   Solutions:");
                sb.AppendLine("   1. Play music/system sounds to test");
                sb.AppendLine("   2. Check if device is muted");
                sb.AppendLine("   3. Try a different device with signal");
                sb.AppendLine("");
            }
            
            var digitalDevices = renderDevices.Where(d => 
                d.FriendlyName.Contains("Digital", StringComparison.OrdinalIgnoreCase) ||
                d.FriendlyName.Contains("SPDIF", StringComparison.OrdinalIgnoreCase)).ToList();
            
            if (digitalDevices.Count > 0 && devicesWithSignal.All(d => !d.FriendlyName.Contains("Digital")))
            {
                sb.AppendLine("⚠️  DIGITAL OUTPUTS DETECTED BUT NO SIGNAL:");
                foreach (var device in digitalDevices)
                {
                    sb.AppendLine($"   • {device.FriendlyName}");
                }
                sb.AppendLine("   Some Realtek S/PDIF outputs require a cable to activate.");
                sb.AppendLine("   Try connecting an optical cable and play audio again.");
                sb.AppendLine("");
            }
            
            if (devicesWithSignal.Count == 0)
            {
                sb.AppendLine("❌ NO DEVICES DETECTED WITH AUDIO SIGNAL:");
                sb.AppendLine("   Possible causes:");
                sb.AppendLine("   • No applications are playing audio");
                sb.AppendLine("   • All devices are muted");
                sb.AppendLine("   • System volume is at 0%");
                sb.AppendLine("");
                sb.AppendLine("   To test:");
                sb.AppendLine("   1. Open Windows Media Player or any media player");
                sb.AppendLine("   2. Play a music file or system sound");
                sb.AppendLine("   3. Click '🔍 Scan Sources' again");
                sb.AppendLine("");
            }
            
            sb.AppendLine("═══════════════════════════════════════════════════════════");
            
            return sb.ToString();
        }
        catch (Exception ex)
        {
            return $"SCAN ERROR: {ex.Message}\n\nStack trace:\n{ex.StackTrace}";
        }
    }

    private float GetDeviceVolumeLevel(MMDevice device)
    {
        try
        {
            // Method 1: Check master volume level from AudioEndpointVolume
            float masterVolume = device.AudioEndpointVolume.MasterVolumeLevelScalar;
            
            // Method 2: Check active session volumes
            var sessions = device.AudioSessionManager.Sessions;
            float totalSessionVolume = 0;
            int activeSessions = 0;
            
            for (int i = 0; i < sessions.Count; i++)
            {
                var session = sessions[i];
                // Skip muted sessions
                if (session.SimpleAudioVolume.Mute)
                    continue;
                
                float sessionVol = session.SimpleAudioVolume.Volume;
                if (sessionVol > 0.01f)
                {
                    totalSessionVolume += sessionVol;
                    activeSessions++;
                }
            }
            
            // Combine both measurements for better accuracy
            // Weight master volume at 40% and session volumes at 60%
            float sessionAvg = activeSessions > 0 ? (totalSessionVolume / activeSessions) : 0f;
            float combinedVolume = (masterVolume * 0.4f) + (sessionAvg * 0.6f);
            
            // Convert to percentage (0-100%)
            float result = Math.Min(100.0f, combinedVolume * 100.0f);
            return result;
        }
        catch (Exception ex)
        {
            Log($"[DEBUG] GetDeviceVolumeLevel error for {device.FriendlyName}: {ex.Message}");
            return 0.0f;
        }
    }

    private bool defaultVolumeLevel(MMDeviceEnumerator enumerator, MMDevice device)
    {
        try
        {
            float volume = GetDeviceVolumeLevel(device);
            return volume > 5.0f;
        }
        catch
        {
            return false;
        }
    }

    private void EnableFileMode()
    {
        StopLiveCapture();
        _txtWavPath!.Clear();
        Log("Switched to WAV File Analysis mode");
    }

    private void PopulateDeviceList()
    {
        try
        {
            var enumerator = new MMDeviceEnumerator();
            var devices = enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);

            _cmbDevices!.Items.Clear();
            foreach (var device in devices)
            {
                _cmbDevices!.Items.Add(device.FriendlyName);
            }

            if (_cmbDevices!.Items.Count > 0)
            {
                _cmbDevices!.SelectedIndex = 0;
            }

            Log($"Found {_cmbDevices!.Items.Count} audio render endpoints");
        }
        catch (Exception ex)
        {
            Log($"Error enumerating devices: {ex.Message}");
        }
    }

    private async void BtnRefreshDevices_Click(object? sender, EventArgs e)
    {
        _cmbDevices!.Enabled = false;
        await Task.Delay(100);
        PopulateDeviceList();
        _cmbDevices!.Enabled = true;
    }

    private void StartLiveCapture()
    {
        try
        {
            var deviceIndex = _cmbDevices!.SelectedIndex;
            if (deviceIndex < 0)
            {
                Log("No audio device selected");
                return;
            }

            // COM is already initialized at startup - no need to initialize again
            
            var enumerator = new MMDeviceEnumerator();
            var devices = enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
            var device = devices.ElementAt(deviceIndex);

            // COMPREHENSIVE DEVICE DEBUGGING
            Log("═══════════════════════════════════════════════════════════");
            Log("🔍 CAPTURE DIAGNOSTICS STARTING");
            Log("═══════════════════════════════════════════════════════════");
            Log($"Selected Device Index: {deviceIndex}");
            Log($"Device Friendly Name: {device.FriendlyName}");
            Log($"Device ID: {device.ID ?? "N/A"}");
            Log($"Device State: {device.State}");
            
            // Check if this is a digital output (needed for format configuration)
            bool isDigitalOutput = device.FriendlyName.Contains("Digital", StringComparison.OrdinalIgnoreCase) || 
                                   device.FriendlyName.Contains("SPDIF", StringComparison.OrdinalIgnoreCase) ||
                                   device.FriendlyName.Contains("S/PDIF", StringComparison.OrdinalIgnoreCase);
            Log($"Is Digital Output: {isDigitalOutput}");
            
            // Check default audio endpoint
            var defaultPlayback = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            Log($"Default Playback Device: {defaultPlayback.FriendlyName}");
            Log($"Selected device is default: {device.ID == defaultPlayback.ID}");
            
            // Check if device has active streams
            var sessionCount = device.AudioSessionManager.Sessions.Count;
            Log($"Device Audio Sessions Count: {sessionCount}");
            
            // Warn if no active audio sessions (loopback requires active audio)
            if (sessionCount == 0)
            {
                Log("⚠️  WARNING: No active audio sessions detected!");
                Log("   Loopback capture requires ACTIVE audio routing through this device.");
                Log("   To fix:");
                Log("   1. Open Windows Sound Settings");
                Log("   2. Select this device as default playback");
                Log("   3. Play any audio (music, video, system sounds)");
                Log("   4. Wait for sessions count to increase above 0");
            }
            
            // Create capture - NAudio 2.2.1 WasapiLoopbackCapture only supports 0-1 arg constructors
            _capture = new WasapiLoopbackCapture(device);
            
            // Explicitly set ShareMode (critical for digital outputs)
            _capture.ShareMode = AudioClientShareMode.Shared;
            
            Log($"Capture ShareMode: {_capture.ShareMode}");
            Log($"Capture Format: {_capture.WaveFormat.SampleRate}Hz, {_capture.WaveFormat.BitsPerSample}-bit, {_capture.WaveFormat.Encoding}");

            // Reset debug counters
            _dataAvailableCount = 0;
            _totalSamplesCaptured = 0;
            _captureStartTime = DateTime.UtcNow;
            
            // Set up data available handler - fires whenever audio data is received
            // IMPORTANT: Must subscribe BEFORE calling StartRecording()
            _capture!.DataAvailable += (s, e) =>
            {
                Interlocked.Increment(ref _dataAvailableCount);
                
                var bytesPerSample = _capture.WaveFormat.BitsPerSample / 8;
                var samplesInBuffer = e.Buffer.Length / bytesPerSample;
                Interlocked.Add(ref _totalSamplesCaptured, samplesInBuffer);
                
                // Update the timestamp when audio data arrives
                var now = DateTime.UtcNow;
                _lastAudioPacketUtc = now;
                
                // Calculate signal level from captured audio data
                float signalLevel = CalculateSignalLevel(e.Buffer, _capture.WaveFormat);
                
                // Update signal meter on UI thread
                if (_signalMeter != null)
                {
                    _signalMeter.Invoke(() => 
                    {
                        _signalMeter.CurrentLevel = (int)(signalLevel * 100);
                    });
                }
                
                // Log first few events and then periodically
                if (_dataAvailableCount <= 5 || _dataAvailableCount % 100 == 0)
                {
                    Log($"[DATA] DataAvailable #{_dataAvailableCount} at {now:HH:mm:ss.fff}, samples: {samplesInBuffer}, total: {_totalSamplesCaptured}, signal: {(signalLevel * 100):F0}%");
                }
                
                // Update debug label on UI thread
                if (_lblCaptureDebug != null)
                {
                    _lblCaptureDebug.Invoke(() => 
                    {
                        _lblCaptureDebug.Text = $"CAPTURE DEBUG: Events={_dataAvailableCount}, Samples={_totalSamplesCaptured}";
                        _lblCaptureDebug.ForeColor = Color.LimeGreen;
                    });
                }
                
                // Record audio data if recording is enabled
                if (_isRecording && _recordingWriter != null)
                {
                    try
                    {
                        _recordingWriter.Write(e.Buffer, 0, e.Buffer.Length);
                        Interlocked.Add(ref _totalRecordedSamples, samplesInBuffer);
                    }
                    catch (Exception recEx)
                    {
                        Log($"⚠️  Recording error: {recEx.Message}");
                        _isRecording = false;
                            _recordingWriter?.Close();
                            _recordingWriter?.Dispose();
                            _recordingWriter = null;
                    }
                }
            };

            Log($"Starting live capture on: {device.FriendlyName}");
            
            // IMPORTANT: WASAPI Loopback Capture requires active playback on the selected device.
            // If no audio is playing through this device, nothing will be captured.
            // For Realtek Digital Output (S/PDIF), ensure actual audio is being sent to it.
            Log("═══════════════════════════════════════════════════════════");
            Log("⚠️  WASAPI LOOPBACK REQUIREMENT:");
            Log($"   Device: {device.FriendlyName}");
            Log("   This device MUST have ACTIVE audio playback for loopback to work.");
            Log("   For Realtek Digital Output (S/PDIF):");
            Log("   - Set it as Windows default playback device");
            Log("   - Ensure audio is routing to this output (not speakers)");
            Log("   - Some systems require official Realtek drivers");
            Log("═══════════════════════════════════════════════════════════");
            
            // Add extra logging before StartRecording
            Log($"[DEBUG] About to call StartRecording() on {_capture.WaveFormat}");
            Log($"[DEBUG] Capture State before: {_capture.CaptureState}");
            
            try
            {
                _capture!.StartRecording();
                
                // Verify capture started successfully
                Log($"[DEBUG] Capture State after StartRecording: {_capture.CaptureState}");
                
                if (_capture.CaptureState == NAudio.CoreAudioApi.CaptureState.Starting)
                {
                    Log("✓ StartRecording() succeeded - capture thread is starting");
                }
                else
                {
                    Log($"⚠️  Unexpected capture state: {_capture.CaptureState}");
                }
            }
            catch (Exception startEx)
            {
                Log($"❌ ERROR in StartRecording(): {startEx.Message}");
                Log($"   Stack trace: {startEx.StackTrace}");
                
                // Check if it's a known issue
                if (startEx.Message.Contains("device") || startEx.Message.Contains("invalid"))
                {
                    Log("⚠️  This may be a device initialization error.");
                    Log("   Try setting the device as Windows default playback.");
                }
                
                throw; // Re-throw to let caller know it failed
            }
            
            Log($"Capture Started at: {_captureStartTime:HH:mm:ss.fff}");
            
            // Start the signal meter timer to periodically update the display
            _signalMeterTimer!.Start();
            _isListening = true;
            _silenceWatchdogTimer!.Start();
            _btnToggleListen!.Text = "Stop Live Tap";
            _btnToggleListen!.BackColor = Color.FromArgb(180, 50, 50);
            
            // Schedule a diagnostic check after 2 seconds
            Task.Delay(2000).ContinueWith(t => 
            {
                Log($"[DIAGNOSTIC] After 2s: DataAvailable events={_dataAvailableCount}, Total samples={_totalSamplesCaptured}");
                if (_dataAvailableCount == 0)
                {
                    Log("⚠️  WARNING: No data received after 2 seconds!");
                    Log("   Possible causes:");
                    Log("   1. No audio playing through selected device");
                    Log("   2. Device not set as default playback");
                    Log("   3. Driver doesn't support loopback on this device");
                    Log("   4. Digital output may need cable connected to activate");
                }
            });
        }
        catch (Exception ex)
        {
            Log($"Error starting live capture: {ex.Message}");
            Log($"Stack trace: {ex.StackTrace}");
        }
    }

    private void StopLiveCapture()
    {
        if (_capture != null)
        {
            _capture!.StopRecording();
            _capture!.Dispose();
            _capture = null;
        }

        // NOTE: COM is NOT unitialized here - it remains initialized for the app lifetime
        // This is required by NAudio WASAPI classes to prevent initialization issues
        
        // Stop the signal meter timer
        _signalMeterTimer?.Stop();
        
        // Reset signal meter to 0
        if (_signalMeter != null)
        {
            _signalMeter.CurrentLevel = 0;
        }
        
        _isListening = false;
        _silenceWatchdogTimer!.Stop();
        _btnToggleListen!.Text = "Start Live Tap";
        _btnToggleListen!.BackColor = Color.FromArgb(60, 120, 60);

        Log("Stopped live capture");
        
        // Stop recording if it was active
        StopRecording();
    }

    /// <summary>
    /// Starts recording the live audio stream to a WAV file.
    /// </summary>
    private void StartRecording()
    {
        try
        {
            // Generate filename with timestamp
            var timestamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");
            var fileName = $"Capture_{timestamp}.wav";
            var filePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Recordings", fileName);
            
            // Create recordings directory if it doesn't exist
            var recordingsDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Recordings");
            Directory.CreateDirectory(recordingsDir);
            
            // Initialize recording state
            _isRecording = true;
            _recordingStartTime = DateTime.UtcNow;
            _totalRecordedSamples = 0;
            
            // Create WAV file writer with the same format as capture
            if (_capture != null)
            {
                _recordingWriter = new WaveFileWriter(filePath, _capture.WaveFormat);
                _lastRecordedFilePath = filePath;
                Log($"🎤 Started recording to: {filePath}");
                Log($"   Format: {_capture.WaveFormat}");
                
                // Update UI
                if (_btnStartRecord != null) _btnStartRecord.Enabled = false;
                if (_btnStopRecord != null) _btnStopRecord.Enabled = true;
                if (_lblRecordingStatus != null) 
                {
                    _lblRecordingStatus.Text = "🔴 RECORDING...";
                    _lblRecordingStatus.ForeColor = Color.Red;
                }
            }
        }
        catch (Exception ex)
        {
            Log($"❌ Error starting recording: {ex.Message}");
            _isRecording = false;
            
            if (_btnStartRecord != null) _btnStartRecord.Enabled = true;
            if (_lblRecordingStatus != null) 
            {
                _lblRecordingStatus.Text = "Error";
                _lblRecordingStatus.ForeColor = Color.OrangeRed;
            }
        }
    }

    /// <summary>
    /// Stops recording and saves the WAV file.
    /// </summary>
    private void StopRecording()
    {
        if (!_isRecording) return;
        
        try
        {
            _isRecording = false;
            
            // Close the WAV file writer
            if (_recordingWriter != null)
            {
                var duration = (DateTime.UtcNow - _recordingStartTime).TotalSeconds;
                Log($"🎬 Recording stopped: {_totalRecordedSamples} samples recorded ({duration:F1} seconds)");
                
                _recordingWriter.Close();
                _recordingWriter.Dispose();
                _recordingWriter = null;
            }
            
            // Update UI
            if (_btnStartRecord != null) _btnStartRecord.Enabled = true;
            if (_btnStopRecord != null) _btnStopRecord.Enabled = false;
            if (_lblRecordingStatus != null) 
            {
                _lblRecordingStatus.Text = "Not Recording";
                _lblRecordingStatus.ForeColor = Color.WhiteSmoke;
            }
            
            // Show success message
            Log("✅ Recording saved successfully!");
        }
        catch (Exception ex)
        {
            Log($"❌ Error stopping recording: {ex.Message}");
        }
    }

    /// <summary>
    /// Handler for Start Record button.
    /// </summary>
    private void BtnStartRecord_Click(object? sender, EventArgs e)
    {
        if (!_isListening)
        {
            Log("⚠️  Cannot start recording: No live capture active");
            Log("   Please click 'Start Live Tap' first to begin capturing audio.");
            return;
        }
        
        StartRecording();
    }

    /// <summary>
    /// Handler for Stop Record button.
    /// </summary>
    private void BtnStopRecord_Click(object? sender, EventArgs e)
    {
        if (_isRecording)
        {
            Log("Stopping recording...");
            StopRecording();
        }
    }

    /// <summary>
    /// Handler for Play Last Recording button.
    /// </summary>
    private void BtnPlayRecorded_Click(object? sender, EventArgs e)
    {
        if (string.IsNullOrEmpty(_lastRecordedFilePath))
        {
            Log("⚠️  No recorded file to play back");
            Log("   Record some audio first using the '🎤 Record Stream' button.");
            return;
        }

        try
        {
            // Stop live capture if running
            if (_isListening)
            {
                StopLiveCapture();
            }

            // Play back the recorded file
            var reader = new AudioFileReader(_lastRecordedFilePath);
            
            Log($"▶ Playing back: {_lastRecordedFilePath}");
            Log($"   Duration: {(reader.TotalTime / TimeSpan.FromSeconds(1)):F1}s, Format: {reader.WaveFormat}");
            
            // Use WaveOut to play the file
            using var waveOut = new WaveOutEvent();
            waveOut.PlaybackStopped += (s, args) => 
            {
                Log("Playback complete");
                _lblRecordingStatus.Text = "Not Recording";
                _lblRecordingStatus.ForeColor = Color.WhiteSmoke;
            };
            
            waveOut.Init(reader);
            waveOut.Play();
            
            // Update status
            _lblRecordingStatus.Text = "▶ Playing...";
            _lblRecordingStatus.ForeColor = Color.LightBlue;
        }
        catch (Exception ex)
        {
            Log($"❌ Error playing recording: {ex.Message}");
        }
    }

    private void SilencWatchdogTimer_Tick(object? sender, EventArgs e)
    {
        if (!_isListening) return;

        var elapsed = (DateTime.UtcNow - _lastAudioPacketUtc).TotalMilliseconds;
        if (elapsed > 300)
        {
            _engine.Reset();
            RenderSnapshot(new ClassificationSnapshot());
            Log($"SQUELCHED / SILENCE (no audio for {elapsed:F0}ms)");
            
            // Update signal meter to show no signal on UI thread
            if (_signalMeter != null)
            {
                _signalMeter.Invoke(() => _signalMeter.CurrentLevel = 0);
            }
        }
    }

    /// <summary>
    /// Calculates the signal level from audio buffer (returns 0.0 to 1.0).
    /// Uses RMS (Root Mean Square) calculation for accurate level detection.
    /// </summary>
    private float CalculateSignalLevel(byte[] buffer, WaveFormat waveFormat)
    {
        if (buffer == null || buffer.Length == 0) return 0f;
        
        var bytesPerSample = waveFormat.BitsPerSample / 8;
        var numSamples = buffer.Length / bytesPerSample;
        
        if (numSamples == 0) return 0f;
        
        // Calculate RMS (Root Mean Square) - standard way to measure audio level
        double sumSquares = 0;
        
        for (int i = 0; i < buffer.Length; i += bytesPerSample)
        {
            double sample;
            
            // Handle different bit depths
            if (bytesPerSample == 2) // 16-bit
            {
                short value = BitConverter.ToInt16(buffer, i);
                sample = value / 32768.0; // Normalize to -1.0 to 1.0
            }
            else if (bytesPerSample == 3) // 24-bit
            {
                int value = (buffer[i + 2] << 16) | (buffer[i + 1] << 8) | buffer[i];
                if (value >= 0x800000) value -= 0x1000000; // Sign extend
                sample = value / 8388608.0; // Normalize to -1.0 to 1.0
            }
            else if (bytesPerSample == 4) // 32-bit
            {
                int value = BitConverter.ToInt32(buffer, i);
                sample = value / 2147483648.0; // Normalize to -1.0 to 1.0
            }
            else
            {
                // Fallback for unknown format
                sample = buffer[i] / 128.0;
            }
            
            sumSquares += sample * sample;
        }
        
        double rms = Math.Sqrt(sumSquares / numSamples);
        
        // Convert RMS to percentage (0.0 to 1.0)
        return (float)rms;
    }

    /// <summary>
    /// Updates the signal meter with the current audio level (0-100).
    /// </summary>
    private void UpdateSignalMeter(float normalizedLevel)
    {
        if (_signalMeter == null) return;

        // Convert normalized level (0.0 to 1.0) to percentage (0 to 100)
        int level = (int)(normalizedLevel * 100);
        
        _signalMeter.CurrentLevel = level;
    }

    private void BtnBrowseWav_Click(object? sender, EventArgs e)
    {
        using var dialog = new OpenFileDialog
        {
            Filter = "WAV Audio Files (*.wav)|*.wav|All Files (*.*)|*.*",
            Title = "Select WAV File to Analyze"
        };

        if (dialog.ShowDialog() == DialogResult.OK)
        {
            _txtWavPath!.Text = dialog.FileName;
        }
    }

    private async void BtnAnalyzeWav_Click(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_txtWavPath!.Text))
        {
            Log("No WAV file selected");
            return;
        }

        StopLiveCapture();
        StopAudioPlayback();

        try
        {
            _analysisCts = new CancellationTokenSource();
            var token = _analysisCts.Token;

            _btnAnalyzeWav!.Enabled = false;
            Log($"Starting analysis of: {_txtWavPath!.Text}");

            await Task.Run(() => StreamAndAnalyzeWav(_txtWavPath.Text, token));

            if (!token.IsCancellationRequested)
            {
                Log("Analysis complete");
            }
        }
        catch (OperationCanceledException)
        {
            Log("Analysis cancelled");
        }
        catch (Exception ex)
        {
            Log($"Error analyzing WAV: {ex.Message}");
        }
        finally
        {
            _btnAnalyzeWav!.Enabled = true;
        }
    }

    private void StreamAndAnalyzeWav(string wavPath, CancellationToken token)
    {
        using var reader = new AudioFileReader(wavPath);
        Log($"WAV format: {reader.WaveFormat.SampleRate} Hz, {reader.WaveFormat.Channels} channels");

        var buffer = new float[reader.WaveFormat.SampleRate / 20]; // 50ms chunks

        while (token.IsCancellationRequested == false)
        {
            int bytesRead = reader.Read(buffer, 0, buffer.Length);
            if (bytesRead == 0) break;

            _engine.PushSamples(buffer.AsSpan(0, bytesRead), reader.WaveFormat.SampleRate, reader.WaveFormat.Channels);

            // Update signal meter with audio level using RMS
            float rmsLevel = CalculateRmsFromSamples(buffer.AsSpan(0, bytesRead));
            UpdateSignalMeter(rmsLevel);

            // Allow UI to update
            Application.DoEvents();
        }
    }

    /// <summary>
    /// Calculates the RMS (Root Mean Square) level from samples.
    /// Returns value between 0.0 and 1.0.
    /// </summary>
    private float CalculateRmsFromSamples(ReadOnlySpan<float> samples)
    {
        if (samples.Length == 0) return 0f;

        double sumSquares = 0;
        foreach (var sample in samples)
        {
            sumSquares += sample * sample;
        }

        double rms = Math.Sqrt(sumSquares / samples.Length);
        // Normalize: typical audio RMS is around 0.1-0.3 for normal levels
        // Scale to 0-1 range with some smoothing
        return (float)Math.Min(1.0, rms * 3.0);
    }

    /// <summary>
    /// Calculates the RMS (Root Mean Square) level from a byte buffer.
    /// Returns value between 0.0 and 1.0.
    /// </summary>
    private float CalculateRmsLevel(byte[] buffer, int offset, int length)
    {
        if (buffer == null || length <= 0) return 0f;

        double sumSquares = 0;
        int count = Math.Min(length / sizeof(float), buffer.Length - offset);
        
        for (int i = 0; i < count; i++)
        {
            // Convert byte to float (-1.0 to 1.0 range)
            float sample = BitConverter.ToSingle(buffer, offset + i * sizeof(float));
            sumSquares += sample * sample;
        }

        double rms = Math.Sqrt(sumSquares / count);
        return (float)rms;
    }

    private void BtnPlayWav_Click(object? sender, EventArgs e)
    {
        if (_audioReader == null)
        {
            StartAudioPlayback();
        }
        else
        {
            StopAudioPlayback();
        }
    }

    private void StartAudioPlayback()
    {
        if (string.IsNullOrWhiteSpace(_txtWavPath!.Text)) return;

        try
        {
            _audioReader = new AudioFileReader(_txtWavPath!.Text);
            _waveOut = new WaveOutEvent();
            _waveOut.Init(_audioReader);
            _waveOut.Play();

            Log($"Started playback: {_txtWavPath!.Text}");
            _btnPlayWav!.Text = "Stop Playback";
        }
        catch (Exception ex)
        {
            Log($"Error starting playback: {ex.Message}");
        }
    }

    private void StopAudioPlayback()
    {
        if (_waveOut != null)
        {
            _waveOut.Stop();
            _waveOut.Dispose();
            _waveOut = null;
        }
        
        if (_audioReader != null)
        {
            _audioReader.Dispose();
            _audioReader = null;
        }
        
        _btnPlayWav!.Text = "Play / Stop Audio";
        Log("Stopped playback");
    }

    private async void BtnGenTestFiles_Click(object? sender, EventArgs e)
    {
        _btnGenTestFiles!.Enabled = false;
        Log("Generating synthetic test files...");

        try
        {
            await Task.Run(() => GenerateAllTestFiles());
            Log("Generated 6 test files in TestSignals/ folder");
        }
        catch (Exception ex)
        {
            Log($"Error generating test files: {ex.Message}");
        }
        finally
        {
            _btnGenTestFiles.Enabled = true;
        }
    }

    private void GenerateAllTestFiles()
    {
        var modes = new[] { "DMR", "P25", "NXDN48", "YSF" };
        var encryptedStates = new[] { false, true };

        int fileCount = 0;
        foreach (var mode in modes)
        {
            foreach (var encrypted in encryptedStates)
            {
                string fileName = $"{mode}_{(encrypted ? "Encrypted" : "Clear")}.wav";
                Core.Testing.SyntheticSignalGenerator.GenerateTestWav(fileName, mode, encrypted, durationSeconds: 5);
                fileCount++;
            }
        }

        Log($"Generated {fileCount} test files");
    }

    private void OnClassificationUpdated(ClassificationSnapshot snapshot)
    {
        if (InvokeRequired)
        {
            BeginInvoke(() => RenderSnapshot(snapshot));
            return;
        }

        RenderSnapshot(snapshot);
    }

    private void RenderSnapshot(ClassificationSnapshot snapshot)
    {
        var features = snapshot.Features;
        var bestMatch = snapshot.BestMatch;

        // Update primary mode label
        if (features.HasSignal && bestMatch.ConfidencePercent > 50)
        {
            _lblPrimaryMode!.Text = $"{bestMatch.ProtocolName} ({bestMatch.ConfidencePercent:F0}%)";
            _lblPrimaryMode!.ForeColor = Color.White;
        }
        else if (!features.HasSignal)
        {
            _lblPrimaryMode!.Text = "WAITING FOR SIGNAL";
            _lblPrimaryMode!.ForeColor = Color.FromArgb(200, 200, 200);
        }
        else
        {
            _lblPrimaryMode!.Text = "SEARCHING...";
            _lblPrimaryMode!.ForeColor = Color.Yellow;
        }

        // Update encryption banner
        switch (bestMatch.Encryption)
        {
            case EncryptionState.Clear:
                _lblEncryptionBanner!.Text = "CLEAR VOICE";
                _lblEncryptionBanner!.ForeColor = Color.FromArgb(60, 200, 60);
                break;
            case EncryptionState.EncryptedHeaderFlag:
            case EncryptionState.LikelyEncryptedHighEntropy:
                _lblEncryptionBanner!.Text = $"ENCRYPTED ({bestMatch.EncryptionDetails})";
                _lblEncryptionBanner!.ForeColor = Color.FromArgb(220, 50, 50);
                break;
            default:
                _lblEncryptionBanner!.Text = "NO LOCK";
                _lblEncryptionBanner!.ForeColor = Color.Gray;
                break;
        }

        // Update Morse decoded text
        if (!string.IsNullOrEmpty(bestMatch.DecodedText) && bestMatch.Category == ProtocolCategory.HfDigital)
        {
            _lblMorseText!.Text = $"Morse: {bestMatch.DecodedText}";
            _lblMorseText!.ForeColor = Color.FromArgb(100, 220, 100);
        }
        else if (!features.HasSignal)
        {
            _lblMorseText!.Text = "Morse: --";
            _lblMorseText!.ForeColor = Color.Gray;
        }

        // Update telemetry grid
        var labels = new[] { "RF Occupied BW:", "Symbol Rate:", "Sync Word Lock:", "Payload Entropy:", "4-FSK Eye Score:" };
        var values = _telemetryValues ?? new Label[5];

        values[0].Text = $"{features.OccupiedBandwidthHz:F0} Hz";
        values[1].Text = $"{features.EstimatedBaudRate:F0} baud ({features.BaudConfidence * 100:F0}%)";
        values[2].Text = bestMatch.SyncLocked ? $"LOCKED (Hamming={bestMatch.SyncHammingDistance})" : "SEARCHING";
        if (features.PolarityInverted) values[2].Text += " [INVERTED]";
        values[3].Text = $"{features.PayloadEntropy:F2} bits/byte";
        values[4].Text = $"{features.FourLevelSymmetryScore * 100:F0}%";

        // Update protocol scoreboard
        _lstProtocolScores!.Items.Clear();
        foreach (var score in snapshot.AllScores)
        {
            var item = new ListViewItem(score.ProtocolName);
            item.SubItems.Add($"{score.ConfidencePercent:F0}%");
            item.SubItems.Add(bestMatch.SyncLocked ? "LOCKED" : "SEARCHING");
            item.SubItems.Add(score.Encryption.ToString());

            if (score.ConfidencePercent >= bestMatch.ConfidencePercent)
                item.BackColor = Color.FromArgb(50, 60, 80);

            _lstProtocolScores.Items.Add(item);
        }

        // Update spectrum and eye control
        _spectrumAndEyeControl!.UpdateDisplay(features.SpectrumDb, features.SymbolHistogram, features.OccupiedBandwidthHz);
    }

    private void Log(string message)
    {
        if (InvokeRequired)
        {
            BeginInvoke(() => Log(message));
            return;
        }

        var timestamp = DateTime.Now.ToString("HH:mm:ss.fff");
        _txtLog!.AppendText($"[{timestamp}] {message}{Environment.NewLine}");
        _txtLog!.SelectionStart = _txtLog!.TextLength;
        _txtLog!.ScrollToCaret();

        // Keep log size manageable
        if (_txtLog!.Lines.Length > 1000)
        {
            _txtLog!.Clear();
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        StopLiveCapture();
        StopAudioPlayback();
        _engine.Dispose();
        base.OnFormClosing(e);
    }
}
