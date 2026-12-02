# RandySDRDecoder - Digital Radio Signal Classifier & Decoder

<div align="center">

![License](https://img.shields.io/badge/License-MIT-blue.svg)
![.NET](https://img.shields.io/badge/.NET-10.0-purple)
![Platform](https://img.shields.io/badge/Platform-Windows-lightgrey)

**Real-time digital radio protocol classifier and decoder for DMR, P25, NXDN, YSF, and Morse code signals.**

</div>

## Overview

RandySDRDecoder is a Windows desktop application designed for **real-time analysis and decoding of digital radio signals**. It serves as a powerful tool for radio enthusiasts, engineers, and researchers who need to identify, classify, and decode various digital modulation protocols used in modern two-way radio communications.

The application combines advanced signal processing algorithms with machine learning-based classification to automatically detect and decode multiple digital radio standards from live audio streams or recorded files.

## Key Features

### 🎯 Real-Time Signal Classification
- **Live Audio Capture**: Analyze signals in real-time using WASAPI loopback capture
- **File-Based Analysis**: Load and analyze WAV files for offline examination
- **Automatic Protocol Detection**: Identifies digital radio protocols without manual configuration

### 📡 Supported Digital Protocols
| Protocol | Description | Use Case |
|----------|-------------|----------|
| **DMR** (Digital Mobile Radio) | ETSI standard for professional mobile radio | Public safety, commercial two-way radio |
| **P25** (Project 25) | North American digital radio standard | Emergency services, government |
| **NXDN** | Digital radio protocol by Icom & Kenwood | Commercial applications |
| **YSF** (Yaesu System Fusion) | Digital mode for amateur radio | Ham radio operators |
| **Morse Code (CW)** | Continuous Wave telegraphy | Amateur radio, historical signals |

### 🔍 Advanced Signal Analysis
- **Signal Meter**: Real-time signal strength visualization
- **Spectrum Analysis**: Visual frequency domain representation
- **Encryption Detection**: Identifies encrypted transmissions
- **Telemetry Dashboard**: Displays bandwidth, baud rate, confidence scores, and more

### 🎛️ User Interface
- **Dual Mode Operation**: Switch between Live and File analysis modes
- **Protocol Scoreboard**: Real-time confidence scores for all detected protocols
- **Status Dashboard**: Comprehensive signal metrics at a glance
- **Logging System**: Detailed event logging for troubleshooting

### 🎙️ Audio Recording & Playback
- **Built-in Recorder**: Capture live audio streams to WAV files
- **Playback Control**: Play back recorded or test signals
- **Loopback Capture**: Use Windows loopback for system audio analysis

## Architecture

```
RandySDRDecoder
├── SignalClassifier.Workbench      # Main Windows Forms application
│   ├── MainForm                    # Primary UI and control logic
│   ├── SettingsForm                # Configuration dialog
│   └── Controls                    # Custom UI components (SignalMeter, etc.)
│
└── SignalClassifier.Core           # Signal processing engine
    ├── DSP                         # Digital signal processing algorithms
    │   ├── Radix2Fft.cs            # Fast Fourier Transform implementation
    │   ├── AudioNormalizer.cs      # Signal normalization
    │   ├── EncryptionAnalyzer.cs   # Encryption detection
    │   └── MorseDecoder.cs         # CW text extraction
    │
    ├── Protocols                   # Protocol-specific detectors
    │   ├── DmrDetector.cs          # DMR signal detection
    │   ├── P25Detector.cs          # P25 Phase 1/2 detection
    │   ├── NxdnDetector.cs         # NXDN protocol analysis
    │   ├── YsfDetector.cs          # Yaesu System Fusion decoder
    │   └── MorseDetector.cs        # CW signal identification
    │
    ├── Models                      # Data structures and types
    └── Testing                     # Synthetic signal generators
```

## Getting Started

### Prerequisites
- **Windows 10/11** (64-bit)
- **.NET 10.0 SDK** or later
- Audio device with loopback capture support (WASAPI)

### Installation & Running

1. **Clone the repository**:
   ```bash
   git clone https://github.com/yourusername/RandySDRDecoder.git
   cd RandySDRDecoder
   ```

2. **Run the application**:
   ```powershell
   .\Start-App.ps1
   ```

   This script will:
   - Verify .NET SDK installation
   - Restore NuGet packages
   - Build the solution in Release mode
   - Launch the application

3. **Manual build** (alternative):
   ```bash
   dotnet restore
   dotnet build SignalClassifier.Workbench\SignalClassifier.Workbench.csproj --configuration Release
   dotnet run --project SignalClassifier.Workbench\SignalClassifier.Workbench.csproj --configuration Release
   ```

## Usage Guide

### Live Mode Analysis
1. Select **Live** mode from the radio buttons
2. Choose your audio device from the dropdown
3. Click **🔍 Scan Sources** to detect available signals
4. Monitor the Protocol Scoreboard for real-time classifications
5. View decoded text in the Morse and primary mode displays

### File Mode Analysis
1. Select **WAV** mode
2. Browse to select a WAV file containing recorded signals
3. Click **Analyze WAV** to process the file
4. Review classification results and telemetry data

### Recording Audio
1. Enable Live mode with your capture device
2. Click **Start Recording** when ready
3. The recording status indicator will show 🔴 RECORDING...
4. Click **Stop Recording** to save the file
5. Playback recorded files using the playback controls

Recordings preserve the capture endpoint's native sample rate, channels, bit depth,
and PCM/IEEE-float format. Only valid, complete frames from each WASAPI packet are
written, without gain adjustment, resampling, or timing-based sample removal.
Recording duration is calculated from captured frames, not elapsed wall-clock time.
WASAPI loopback may deliver no packets while the endpoint is idle; those intervals
are not filled with synthetic silence. Capture/analysis errors are reported rather
than silently discarding packets.

For digital decoding, route the SDR's **unfiltered discriminator/baseband audio**
to the selected endpoint, preferably at **48 kHz** or higher. Disable voice
enhancements, noise suppression, de-emphasis, squelch chopping, spatial effects,
and lossy codecs upstream; avoid clipping and unrelated system sounds. Both stereo
channels are retained in the recording, but analysis averages them to mono, so use
matching channels (not stereo I/Q or opposite-polarity signals). Ordinary decoded
speech does not contain the original DMR/P25/NXDN/YSF symbols.

Live analysis runs on a bounded background queue, independently of UI updates.
Decoder-only preprocessing uses stream-local DC blocking/AGC and a continuous,
anti-aliased resampler to 48 kHz (64 taps, 32 input frames of delay when resampling).
The original WAV is unaffected. A faithful capture is necessary but does not
certify protocol decoding or recover samples already lost upstream.

## Technical Details

### Signal Processing Pipeline
1. **Audio Capture**: WASAPI loopback or file input
2. **Preprocessing**: Normalization, DC blocking, AGC
3. **Feature Extraction**: FFT, spectral analysis, baud rate estimation
4. **Protocol Detection**: Parallel detection across all supported protocols
5. **Classification**: Confidence scoring and protocol selection
6. **Decoding**: Text extraction for Morse code signals

### Key Algorithms
- **Radix-2 FFT**: Efficient frequency domain analysis
- **Hamming Distance Matching**: Sync pattern detection
- **Energy Thresholding**: Signal presence detection
- **Four-Level Symmetry Scoring**: 4-FSK modulation identification

## Configuration

Access the **Settings** dialog to customize:
- Squelch threshold for signal detection
- AGC (Automatic Gain Control) parameters
- Spectrum refresh rate
- Log line retention limit
- Default folders for test signals and WAV files

## Troubleshooting

### Common Issues

**No audio devices detected:**
- Ensure your audio device supports WASAPI loopback capture
- Try running as Administrator
- Check Windows sound settings for recording devices

**Poor classification accuracy:**
- Adjust the squelch threshold in Settings
- Ensure adequate signal strength (check Signal Meter)
- Verify sample rate matches expected protocol parameters

**Application won't start:**
- Verify .NET 10.0 SDK is installed: `dotnet --version`
- Check that all NuGet packages are restored
- Review the log output for specific errors

## Development

### Audio pipeline regression checks

```powershell
dotnet run --project tools\AudioPipelineChecks\AudioPipelineChecks.csproj --configuration Release
```

Checks cover byte-identical native WAV payloads under irregular packet timing,
valid-byte boundaries, stereo frame alignment, PCM/float formats, recording-stop
races, explicit queue overflow and analysis failures, stream reset, and continuous
resampling. Resampling checks require alias and 5 kHz reconstruction error below
-60 dBFS. These are deterministic checks; a new end-to-end recording on the actual
SDR/audio device is still required to assess upstream quality.

### Building from Source
```bash
# Restore dependencies
dotnet restore

# Build in Release mode
dotnet build SignalClassifier.Workbench\SignalClassifier.Workbench.csproj -c Release

# Run tests (if available)
dotnet test
```

### Project Structure
- **SignalClassifier.Core**: Platform-independent signal processing library
- **SignalClassifier.Workbench**: Windows Forms UI application
- **Start-App.ps1**: Automated build and launch script

## License

This project is licensed under the MIT License - see the [LICENSE](LICENSE) file for details.

## Contributing

Contributions are welcome! Please feel free to submit a Pull Request.

## Acknowledgments

- Built with **.NET 10.0** and **Windows Forms**
- Audio capture powered by **NAudio** library
- Inspired by the digital radio communication community

## LLM Agent Support

This repository includes comprehensive documentation for LLM agents:

- **[LLM_AGENT_README.md](LLM_AGENT_README.md)** - Primary guide for agent onboarding
- **[AGENT_QUICKSTART.md](AGENT_QUICKSTART.md)** - Quick reference for daily tasks
- **[AGENT_WORKFLOW.md](AGENT_WORKFLOW.md)** - Detailed workflow procedures
- **[CODEBASE_OVERVIEW.md](CODEBASE_OVERVIEW.md)** - Architecture and patterns
- **[AGENT_IMPROVEMENTS_SUMMARY.md](AGENT_IMPROVEMENTS_SUMMARY.md)** - Summary of agent improvements

See [LLM_AGENT_README.md](LLM_AGENT_README.md) for how to use these resources when making code changes.

## Support

For issues, questions, or suggestions, please [open an issue](https://github.com/yourusername/RandySDRDecoder/issues) on GitHub.

---

<div align="center">

**Happy Monitoring! 📻**

*Made with ❤️ for the digital radio enthusiast community*

</div>
