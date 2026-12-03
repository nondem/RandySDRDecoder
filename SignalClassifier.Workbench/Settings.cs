using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SignalClassifier.Workbench;

/// <summary>
/// Application settings persisted to settings.json in the working directory.
/// </summary>
public sealed class AppSettings
{
    private static readonly string SettingsPath = Path.Combine(
        AppContext.BaseDirectory, "settings.json");

    // Audio settings
    public string SelectedRenderDevice { get; set; } = string.Empty;
    public int SelectedRenderDeviceIndex { get; set; } = 0;
    public string SelectedPlaybackDevice { get; set; } = string.Empty;
    public int OutputLatencyMs { get; set; } = 100;
    public bool AutoStartLiveCapture { get; set; } = false;

    // DSP / Signal processing settings
    public float SquelchThreshold { get; set; } = 0.004f;
    public float AgcAttack { get; set; } = 0.1f;
    public float AgcDecay { get; set; } = 0.002f;
    public float DcBlockerCoeff { get; set; } = 0.996f;
    public int FftSize { get; set; } = 4096;

    // Morse code settings
    public float MorseEnergyThreshold { get; set; } = 0.05f;
    public int MorseMinWpm { get; set; } = 5;
    public int MorseMaxWpm { get; set; } = 60;

    // Display settings
    public int SpectrumRefreshFps { get; set; } = 10;
    public int LogMaxLines { get; set; } = 1000;
    public bool ShowGridLines { get; set; } = true;

    // File paths
    public string TestSignalFolder { get; set; } = "TestSignals";
    public string DefaultWavFolder { get; set; } = string.Empty;
    public string DecoderExecutablePath { get; set; } = string.Empty;
    public string DecodedOutputFolder { get; set; } = string.Empty;
    public int MorseWordsPerMinute { get; set; } = 20;

    public void Save()
    {
        var options = new JsonSerializerOptions { WriteIndented = true };
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(this, options));
    }

    public static AppSettings Load(out string? error)
    {
        error = null;
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                var settings = JsonSerializer.Deserialize<AppSettings>(json);
                if (settings != null)
                    return settings;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            error = $"Settings could not be loaded; defaults are in use: {ex.Message}";
        }
        return new AppSettings();
    }
}