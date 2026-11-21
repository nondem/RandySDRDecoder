System Prompt & Project Blueprint: Digital Radio Signal Classifier (blueprint.md)
Role & Execution Directives for Coding Agent
You are an expert C# (.NET 10) Digital Signal Processing (DSP) and Windows Forms systems engineer. Your task is to build a complete, zero-warning, production-ready solution from scratch in this workspace.
CRITICAL RULES (READ BEFORE WRITING ANY CODE)
Strict Two-Project Split:
SignalClassifier.Core (net10.0 class library): Contains ALL DSP math, FFT, 4-FSK symbol recovery, sync-word correlation, encryption analysis, and synthetic test-signal generation. ZERO external NuGet packages and ZERO UI or file-system dependencies (System.Windows.Forms and NAudio are strictly forbidden inside Core).
SignalClassifier.Workbench (net10.0-windows WinForms executable): Disposable GUI test harness. Only SignalClassifier.Workbench references NAudio.
Zero Third-Party UI/Math Version Traps:
Do NOT install ScottPlot or MathNet.Numerics.
Implement the FFT directly inside SignalClassifier.Core using a standard Radix-2 Cooley-Tukey algorithm on System.Numerics.Complex.
Implement the real-time Spectrum & 4-FSK Eye/Histogram Visualizer inside SignalClassifier.Workbench using a custom double-buffered Panel (System.Drawing.Graphics GDI+) so it compiles cleanly on the first pass with zero API version mismatches.
Code-Only WinForms (No Designer Files):
Delete Form1.cs and Form1.Designer.cs immediately after scaffolding.
Build the entire GUI in MainForm.cs using TableLayoutPanel, FlowLayoutPanel, and SplitContainer with DockStyle.Fill / DockStyle.Top. Do not use hardcoded pixel Location coordinates.
Complete File Output:
Never use // TODO or // ... rest of implementation placeholders. Write every method, loop, and event handler completely.


Step 1: Workspace Scaffolding Commands
Run these exact terminal commands in the workspace root:

dotnet new sln -n DigitalSignalClassifier
dotnet new classlib -n SignalClassifier.Core -f net10.0
dotnet new winforms -n SignalClassifier.Workbench -f net10.0-windows
dotnet sln add SignalClassifier.Core/SignalClassifier.Core.csproj
dotnet sln add SignalClassifier.Workbench/SignalClassifier.Workbench.csproj
dotnet add SignalClassifier.Workbench/SignalClassifier.Workbench.csproj reference SignalClassifier.Core/SignalClassifier.Core.csproj
dotnet add SignalClassifier.Workbench/SignalClassifier.Workbench.csproj package NAudio --version 2.2.1

Delete SignalClassifier.Core/Class1.cs, SignalClassifier.Workbench/Form1.cs, and SignalClassifier.Workbench/Form1.Designer.cs.


Step 2: Architecture of SignalClassifier.Core
Create the following files inside SignalClassifier.Core/:
2.1 Models/ClassificationTypes.cs
Define the following types in namespace SignalClassifier.Core.Models:

namespace SignalClassifier.Core.Models;

public enum ProtocolCategory
{
    Unknown = 0,
    VhfUhfLmr = 1, // DMR, P25, NXDN, YSF (FM Discriminator / Baseband Input)
    HfDigital = 2  // Future expansion: FT8, JS8Call, RTTY, PSK31 (SSB Audio Input)
}

public enum EncryptionState
{
    Unknown = 0,
    Clear = 1,
    EncryptedHeaderFlag = 2,
    LikelyEncryptedHighEntropy = 3
}

public sealed class SignalFeatures
{
    public bool HasSignal { get; init; }
    public float RmsLevel { get; init; }
    public double OccupiedBandwidthHz { get; init; }
    public double CenterFrequencyHz { get; init; }
    public double EstimatedBaudRate { get; init; }
    public double BaudConfidence { get; init; }
    public double FourLevelSymmetryScore { get; init; } // 0.0 to 1.0 (measures outer/inner C4FM symbol clustering)
    public double PayloadEntropy { get; init; }         // 0.0 to 8.0 bits/byte
    public bool PolarityInverted { get; init; }
    public float[] SpectrumDb { get; init; } = Array.Empty<float>();
    public float[] SymbolHistogram { get; init; } = Array.Empty<float>(); // 64 bins from -1.5 to +1.5 normalized symbol amplitude
}

public sealed class ProtocolScore
{
    public string ProtocolName { get; init; } = "Unknown";
    public ProtocolCategory Category { get; init; } = ProtocolCategory.Unknown;
    public double ConfidencePercent { get; init; }
    public bool SyncLocked { get; init; }
    public int SyncHammingDistance { get; init; } = 64;
    public EncryptionState Encryption { get; init; } = EncryptionState.Unknown;
    public string EncryptionDetails { get; init; } = "None";
}

public sealed class ClassificationSnapshot
{
    public DateTime TimestampUtc { get; init; } = DateTime.UtcNow;
    public SignalFeatures Features { get; init; } = new();
    public ProtocolScore BestMatch { get; init; } = new();
    public IReadOnlyList<ProtocolScore> AllScores { get; init; } = Array.Empty<ProtocolScore>();
}
2.2 DSP/Radix2Fft.cs
Implement a clean, allocation-light Radix-2 in-place Complex FFT and Hann window helper:

public static void ComputeForward(Span<Complex> buffer):
Bit-reversal permutation followed by Danielson-Lanczos butterfly stages (N must be a power of 2, e.g., 4096).
public static float[] CreateHannWindow(int size):
w[n] = 0.5 * (1 - cos(2 * pi * n / (N - 1))).
2.3 DSP/AudioNormalizer.cs
Standardizes arbitrary audio inputs into 48,000 Hz Mono float[] with DC removal and AGC:

Resampling & Mono Downmix:
Accept ReadOnlySpan<float> interleavedSamples, int inputSampleRate, int channels.
Downmix multi-channel frames by averaging channels per frame.
If inputSampleRate != 48000, resample to 48000 Hz using linear interpolation.
Single-Pole DC Blocker:
Raw FM discriminator outputs often carry a DC offset representing carrier tuning error.
Apply y[n] = x[n] - x[n-1] + 0.996f * y[n-1].
Squelch & RMS Calculation:
Compute RMS over the current block. If rms < 0.004f, return HasSignal = false.
Envelope Normalization:
Maintain a fast-attack (0.1f), slow-decay (0.002f) peak tracker float _runningPeak so active signals are normalized to approximately [-1.0f, +1.0f] before hitting the 4-FSK slicer.
2.4 DSP/SpectralAndBaudAnalyzer.cs
Extracts occupied bandwidth and symbol rate from the normalized 48 kHz mono stream:

FFT Spectrum (4096-point at 48 kHz = 11.71875 Hz/bin):
Apply Hann window, execute Radix2Fft.ComputeForward, compute power in dBFS: 20 * log10(max(1e-6, |bin| / N)).
|---|frames for smooth UI display and stable bandwidth measurement.
Find the median bin power between 100 Hz and 20,000 Hz as the noiseFloorDb, and the maximum bin power below 15,000 Hz as peakDb.
Occupied Bandwidth (-15 dB relative to peak, gated by noiseFloorDb + 10 dB):
For baseband discriminator audio, energy starts near DC and extends to f_max. Multiply the measured single-sided baseband cutoff frequency by 2.0 to estimate equivalent RF occupied bandwidth (e.g., a baseband roll-off around 5.5–6.2 kHz corresponds to a ~11–12.5 kHz RF channel; a roll-off around 3.1 kHz corresponds to a 6.25 kHz NXDN channel).
Cyclostationary Symbol-Rate (Baud) Estimator:
Maintain a rolling buffer of 16,384 samples (341 ms at 48 kHz).
Compute the squared derivative d[n] = (x[n] - x[n-1])^2 to create a strong spectral line at the symbol transition rate (f_baud).
Decimate d[n] by 4x (to 12,000 Hz sample rate, yielding 4,096 samples) and subtract its mean.
Run a 4096-point FFT on the decimated derivative (2.9297 Hz/bin resolution).
Search for the highest spectral spike in [1800 Hz .. 5400 Hz] (and check harmonics/subharmonics for 2400 Hz vs 4800 Hz).
Calculate BaudConfidence as the ratio of the peak bin magnitude to the mean magnitude in [1800 Hz .. 5400 Hz]. If the peak is within +/- 75 Hz of 4800 Hz, snap EstimatedBaudRate toward 4800; if within +/- 50 Hz of 2400 Hz, snap toward 2400.
2.5 DSP/FourFskDemodulator.cs
Runs two parallel symbol timing recovery loops (4800 baud = 10 samples/symbol at 48 kHz; 2400 baud = 20 samples/symbol at 48 kHz) so both standard LMR and Narrow NXDN-48 can lock immediately:

Matched Filtering:
Apply a short moving-average boxcar filter of length 8 (for 4800 baud) or 16 (for 2400 baud) to suppress high-frequency noise while preserving eye opening.
Symbol Timing Recovery (Zero-Crossing / Early-Late Phase Lock):
Maintain a fractional sample phase accumulator _mu. At each symbol strobe, sample the filtered amplitude s_k.
Adjust _mu slightly whenever s_k crosses zero between adjacent symbols (proportional phase error feedback gain = 0.05f) so sampling locks onto the center of the eye diagram.
4-Level Adaptive Slicing & Histogram:
Track the outer symbol level L_max = EMA(max |s_k|). The threshold between inner symbols (+/- 1) and outer symbols (+/- 3) is T = 0.5 * L_max.
Populate a 64-bin SymbolHistogram spanning [-1.5, +1.5] (normalized by L_max) and compute FourLevelSymmetryScore by checking if histogram density clusters around four distinct peaks (-0.9, -0.3, +0.3, +0.9).
Gray-Code Dibit Mapping (Standard ETSI DMR / TIA-102 P25 / NXDN mapping):
s_k >= +T -> +3 -> dibit 01 (1)
0 <= s_k < +T -> +1 -> dibit 00 (0)
-T <= s_k < 0 -> -1 -> dibit 10 (2)
s_k < -T -> -3 -> dibit 11 (3)
Dual-Polarity 64-Bit Shift Registers:
Shift each 2-bit symbol into ulong ShiftRegisterNormal:
ShiftRegisterNormal = (ShiftRegisterNormal << 2) | (uint)dibit;
Also compute the polarity-inverted dibit (invertedDibit = dibit ^ 0b10, because inverting audio sign flips +3 <-> -3 and +1 <-> -1, which flips the MSB of the Gray code!) and shift into ulong ShiftRegisterInverted.
Every 4 symbols (8 bits), push the resulting byte into a 256-byte circular payload buffer for entropy and header inspection.
2.6 DSP/EncryptionAnalyzer.cs
Provides two independent layers of encryption detection:

Shannon Entropy Calculator:
Given a ReadOnlySpan<byte> of at least 128 demodulated payload bytes (excluding sync words and idle noise), compute byte frequency histogram counts[256]:
H = -sum(p_i * log2(p_i))
Because 256-byte windows have a small finite-sample negative bias (~ -0.4 bits), true encrypted streams (AES-256, DES-OFB, ARC4) measure H >= 7.15 bits/byte on 256-byte windows (or >= 7.55 on 1024-byte windows), whereas unencrypted AMBE+2/IMBE voice frames have repeating FEC/golay structure and voice pitch periodicity measuring 5.1 <= H <= 6.85 bits/byte.
Maintain a 512-byte ring buffer for entropy calculation and use H >= 7.35 as the threshold for EncryptionState.LikelyEncryptedHighEntropy.
Protocol Frame Header Flag Inspection:
DMR: After a DMR Voice/Data sync lock, inspect the following burst bytes for Privacy/Encryption indicators (or check if a custom Privacy Flag byte sequence triggered) and combine with payload entropy.
P25 Phase 1: After P25 48-bit Frame Sync (0x5575F5FF77FF), inspect the NID / LDU status symbols and check for standard P25 ALGID bytes in the subsequent frame buffer (0x80 = Clear Voice; 0x81 = DES-OFB; 0x84 = AES-256; 0x9F = ADP/ARC4).
NXDN: After NXDN 20-bit FSW (0xCDB59), inspect the LICH/SACCH cipher bits (00 = Clear, 01 = Scrambler, 10 = DES, 11 = AES).
YSF: After YSF 40-bit Sync (0xD471C9634D), inspect the FICH frame information bits for privacy/mode state.
2.7 Protocols/IProtocolDetector.cs & Built-in Detectors
Create an extensible detector architecture so future HF modes can be registered in one line:

public interface IProtocolDetector
{
    string Name { get; }
    ProtocolCategory Category { get; }
    void Reset();
    void ObserveBitStream(ulong normalReg4800, ulong invReg4800, ulong normalReg2400, ulong invReg2400, ReadOnlySpan<byte> recentBytes);
    ProtocolScore Evaluate(SignalFeatures features);
}

Implement a shared helper BitCorrelationHelper.HammingDistance(ulong a, ulong b, int bitCount) using BitOperations.PopCount((a ^ b) & mask).

Implement four concrete detectors in SignalClassifier.Core/Protocols/:

DmrDetector.cs:
Sync Words (48-bit, mask 0xFFFFFFFFFFFFUL):
BS Sourced Voice: 0x755FD7DF75F7UL
BS Sourced Data:  0xDFF57D75DF5DUL
MS Sourced Voice: 0x7F7D5DD57DFDUL
MS Sourced Data:  0xD5D7F77FD757UL
Checks both normalReg4800 and invReg4800 on every symbol. If Hamming distance <= 4 (out of 48 bits), record a sync hit timestamp and hold SyncLocked = true for 1500 ms.
Confidence formula:
If SyncLocked: 85% + (4 - distance) * 3.75% (up to 100%).
If not yet locked, compute heuristic confidence (up to 65%) when EstimatedBaudRate is 4800 +/- 120, OccupiedBandwidthHz is 9,000 .. 14,000 Hz, and FourLevelSymmetryScore > 0.45.
P25Detector.cs:
Sync Word (48-bit, mask 0xFFFFFFFFFFFFUL):
P25 Phase 1 C4FM Frame Sync: 0x5575F5FF77FFUL
Checks both normal and inverted 4800-baud shift registers. Lock threshold: Hamming distance <= 4 out of 48 bits.
Inspects the 16 bytes immediately following a sync lock for explicit P25 ALGID markers (0x80 = Clear, 0x84 = AES-256, 0x81 = DES, 0xAA = RC4/ADP) and falls back to EncryptionAnalyzer entropy.
NxdnDetector.cs:
Sync Word (20-bit FSW, mask 0xFFFFFUL): 0xCDB59UL (plus standard 10-symbol preamble + FSW pattern 0x57DF59UL 24-bit check to eliminate false positives on short 20-bit windows).
Evaluates both 2400 baud registers (NXDN-48 / 6.25 kHz) and 4800 baud registers (NXDN-96 / 12.5 kHz). Requires at least 2 sync hits within 800 ms (or 1 exact 24-bit hit with distance <= 1) to declare SyncLocked = true.
Reports "NXDN-48 (6.25 kHz)" if 2400 baud dominates, or "NXDN-96 (12.5 kHz)" if 4800 baud dominates.
YsfDetector.cs:
Sync Word (40-bit, mask 0xFFFFFFFFFFUL): 0xD471C9634DUL.
Checks normal and inverted 4800-baud registers. Lock threshold: Hamming distance <= 3 out of 40 bits.
2.8 Testing/SyntheticSignalGenerator.cs
To allow immediate testing without waiting for live radio traffic, create a static generator in SignalClassifier.Core.Testing that writes valid 48,000 Hz, 16-bit PCM Mono .wav files (using pure BinaryWriter RIFF/WAVE headers—no NAudio dependency in Core!):

public static void GenerateTestWav(string filePath, string mode, bool encrypted, int durationSeconds = 5):
Builds a repeating stream of frames at 4800 baud (10 samples/symbol) or 2400 baud (20 samples/symbol for NXDN-48).
Embeds the exact protocol Sync Word every frame (e.g., every 360 bits for DMR, 1728 bits for P25, 384 bits for NXDN, 960 bits for YSF).
Embeds protocol encryption header bytes (0x84 AES-256 for encrypted P25, 0x80 for clear P25, etc.).
Payload generation:
If encrypted == true: fills payload bytes using Random.Shared.NextBytes() (flat uniform entropy ~ 7.8 bits/byte).
If encrypted == false: fills payload bytes with a structured, repeating simulated AMBE voice codeword table with periodic silence/FEC frames (structured entropy ~ 5.8 bits/byte).
Converts bytes -> Gray-coded dibits -> symbol levels (+0.85f, +0.28f, -0.28f, -0.85f), applies a 5-tap smoothing filter, adds light Gaussian noise (0.015f), and writes the RIFF .wav file.
2.9 SignalClassificationEngine.cs
The thread-safe facade class in SignalClassifier.Core:

Constructor registers DmrDetector, P25Detector, NxdnDetector, and YsfDetector in a List<IProtocolDetector>.
public void RegisterDetector(IProtocolDetector detector) (for future HF expansion).
public void PushSamples(ReadOnlySpan<float> samples, int sampleRate, int channels):
Lock internal sync object.
Normalize audio to 48 kHz mono.
Feed samples into SpectralAndBaudAnalyzer and FourFskDemodulator.
As symbols are demodulated, pass shift registers and payload bytes to all registered IProtocolDetector instances.
Every 4,800 normalized samples (100 ms of audio), evaluate all detectors, pick the highest-scoring protocol (or "Unclassified Digital" / "No Signal"), and fire public event Action<ClassificationSnapshot>? OnClassificationUpdated.
public void Reset(): Clears all DSP buffers and resets all detectors.


Step 3: Architecture of SignalClassifier.Workbench (WinForms GUI)
Create the following files inside SignalClassifier.Workbench/:
3.1 Controls/SpectrumAndEyeControl.cs
A custom Control with DoubleBuffered = true that renders two side-by-side diagnostic plots at 10 FPS using System.Drawing:

Left 68% Width — Real-Time Baseband FFT Spectrum (0 Hz to 12,000 Hz):
Dark navy/charcoal background (Color.FromArgb(18, 22, 28)), subtle grid lines every 2 kHz and 20 dB.
Draws the live FFT curve in bright cyan (Pen width 1.5f) with a translucent cyan polygon fill underneath.
Draws a vertical dashed yellow marker line at the detected baseband bandwidth cutoff and prints the estimated RF Occupied Bandwidth (~12.5 kHz / ~6.25 kHz).
Right 32% Width — 4-FSK Symbol Level Histogram (C4FM Eye Slicer View):
Displays the 64-bin SymbolHistogram horizontally against the 4 target C4FM reference lines (-3, -1, +1, +3).
Lets the user visually see whether incoming audio has 4 clean digital peaks (proper raw discriminator audio) or a single smeared Gaussian hump (filtered/de-emphasized voice audio).
3.2 MainForm.cs
Build the complete form in code inside the constructor (InitializeLayout()):

Window Properties: Title = "Digital Radio Signal Classifier & Encryption Workbench (.NET 10)", Size = 1180 x 760, StartPosition = CenterScreen, BackColor = Color.FromArgb(28, 32, 38), ForeColor = Color.WhiteSmoke.
Top Control Bar (TableLayoutPanel, 3 Rows, Dock = Top, AutoSize = true):
Row 0 (Live WASAPI Loopback):
RadioButton _rbLiveMode ("Live WASAPI Loopback (SDR App Audio Tap)", Checked = true)
ComboBox _cmbDevices (Width = 340, DropDownStyle = DropDownList, populated with active Render endpoints via new MMDeviceEnumerator().EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active), defaulting to GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia))
Button _btnRefreshDevices ("Refresh")
Button _btnToggleListen ("Start Live Tap")
Row 1 (WAV File Analysis & Playback):
RadioButton _rbFileMode ("WAV File Mode")
TextBox _txtWavPath (Width = 340, ReadOnly = true)
Button _btnBrowseWav ("Browse .WAV...")
Button _btnAnalyzeWav ("Stream & Analyze File")
Button _btnPlayWav ("Play / Stop Audio")
Row 2 (Synthetic Test File Generator Toolbar):
Label ("Quick Self-Test:")
Button _btnGenTestFiles ("Generate 6 Synthetic Test .WAVs (DMR/P25/NXDN/YSF Clear & Encrypted)")
Creates a TestSignals/ subfolder in the app directory, generates DMR_Clear.wav, DMR_Encrypted.wav, P25_Clear.wav, P25_AES256_Encrypted.wav, NXDN48_Clear.wav, and YSF_Clear.wav, and auto-loads the folder into the file browser so the user can test immediately.
Center Split Area (SplitContainer, Dock = Fill, Orientation = Horizontal, SplitterDistance = 340):
Panel1 (Upper Half): Status Dashboard + Spectrum/Histogram Visualizer (TableLayoutPanel, 2 Columns: 420px Left Status Card, 100% Right SpectrumAndEyeControl):
Left Status Card:
_lblPrimaryMode: Font("Segoe UI", 20F, FontStyle.Bold) — e.g. "DMR (98%)" or "WAITING FOR SIGNAL".
_lblEncryptionBanner: Font("Segoe UI", 13F, FontStyle.Bold) — Green banner for CLEAR VOICE, Red banner for ENCRYPTED (AES-256 / HIGH ENTROPY), Gray for NO LOCK.
Telemetry key-value grid (Font("Consolas", 10F)):
RF Occupied BW: (Hz)
Symbol Rate: (Baud + Confidence)
Sync Word Lock: (LOCKED (Hamming=0) vs SEARCHING, plus [INVERTED] tag if polarity inverted)
Payload Entropy: (X.XX bits/byte)
4-FSK Eye Score: (XX%)
Panel2 (Lower Half): Protocol Scoreboard + Rolling Event Log (TableLayoutPanel, 2 Columns: 360px Left ListView showing live confidence % for all registered protocols, 100% Right RichTextBox event log):
Event log (_txtLog, Consolas 9.5pt, dark background) logs timestamped state changes whenever a mode locks, unlocks, or changes encryption status.
3.3 Audio Pipeline & Thread-Safety Rules in MainForm.cs
WASAPI Loopback Capture (WasapiLoopbackCapture):
Handle DataAvailable: inspect _capture.WaveFormat.Encoding:
If WaveFormatEncoding.IeeeFloat (32-bit float, 4 bytes/sample): cast via MemoryMarshal.Cast<byte, float>(e.Buffer.AsSpan(0, e.BytesRecorded)).
If WaveFormatEncoding.Pcm and BitsPerSample == 16: convert each short sample (BitConverter.ToInt16) to float by dividing by 32768f.
Pass the float span, _capture.WaveFormat.SampleRate, and _capture.WaveFormat.Channels to _engine.PushSamples(...).
Record _lastAudioPacketUtc = DateTime.UtcNow.
WASAPI Silence Watchdog (System.Windows.Forms.Timer at 150ms):
Because Windows WASAPI Loopback stops firing DataAvailable completely when all apps on that speaker endpoint are silent, check (DateTime.UtcNow - _lastAudioPacketUtc).TotalMilliseconds > 300 while _isListening is true.
When triggered, call _engine.Reset() and update the UI banner to "SQUELCHED / SILENCE" so stale mode locks do not freeze on screen when the SDR squelch closes.
Chunked WAV Streaming (_btnAnalyzeWav):
Use a CancellationTokenSource and Task.Run with NAudio.Wave.AudioFileReader.
Read chunks of sampleRate / 20 floats (50 ms of audio) in a loop, call _engine.PushSamples(...), and await Task.Delay(45, token) so the UI spectrum, eye histogram, and classifier respond smoothly in real time.
UI Thread Marshaling:
Subscribe to _engine.OnClassificationUpdated. Inside the handler, always use if (IsDisposed) return; if (InvokeRequired) { BeginInvoke(() => RenderSnapshot(snapshot)); return; }.


Step 4: Final Build & Verification
Run dotnet build DigitalSignalClassifier.sln in the terminal.
Resolve any compiler errors or nullable reference warnings until the build outputs 0 Warning(s) and 0 Error(s).
Verify that SignalClassifier.Core has zero external package references in SignalClassifier.Core.csproj.
Print the command to launch the application (dotnet run --project SignalClassifier.Workbench) and explain how to test both the Synthetic WAV Generator and Live WASAPI Loopback.

