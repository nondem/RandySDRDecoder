# Codebase Overview for LLM Agents

This document provides a structured overview of the RandySDRDecoder codebase to help agents understand the architecture and make informed changes.

## 📁 Project Structure

```
RandySDRDecoder/
├── SignalClassifier.Core/                    # Core signal processing library
│   ├── DSP/                                  # Digital signal processing algorithms
│   │   ├── FourFskDemodulator.cs            # 4-FSK demodulation (DMR/P25/NXDN/YSF)
│   │   ├── MorseDecoder.cs                  # CW/Morse code decoder
│   │   ├── EncryptionAnalyzer.cs            # Encryption detection
│   │   ├── SpectralAndBaudAnalyzer.cs       # FFT and baud rate analysis
│   │   ├── AudioNormalizer.cs               # Signal normalization & AGC
│   │   └── Radix2Fft.cs                     # FFT implementation
│   │
│   ├── Protocols/                            # Protocol-specific detectors
│   │   ├── DmrDetector.cs                   # DMR protocol detector
│   │   ├── P25Detector.cs                   # P25 Phase 1 detector
│   │   ├── NxdnDetector.cs                  # NXDN protocol detector
│   │   ├── YsfDetector.cs                   # Yaesu System Fusion detector
│   │   ├── MorseDetector.cs                 # CW signal detector
│   │   └── IProtocolDetector.cs             # Interface definition
│   │
│   ├── Models/                               # Data structures
│   │   └── ClassificationTypes.cs            # Types for classification
│   │
│   ├── Testing/                              # Synthetic signal generators
│   │   └── SyntheticSignalGenerator.cs       # Test file generation
│   │
│   └── SignalClassificationEngine.cs         # Main orchestration engine
│
├── SignalClassifier.Workbench/               # Windows Forms UI application
│   ├── MainForm.cs                           # Main window logic (600+ lines)
│   ├── MainForm.Layout.cs                    # UI layout definitions
│   ├── SettingsForm.cs                       # Configuration dialog
│   ├── Settings.cs                           # Settings persistence
│   ├── Program.cs                            # Application entry point
│   └── Controls/                             # Custom UI controls
│       ├── SignalMeterControl.cs             # Audio level meter
│       └── SpectrumAndEyeControl.cs          # Spectrum & histogram display
│
├── Start-App.ps1                             # PowerShell launcher script
├── run-agent.bat                             # Quick start for agents
├── README.md                                 # Project documentation
├── AGENT_WORKFLOW.md                         # Agent workflow guide
├── AGENT_QUICKSTART.md                       # Quick start guide
└── CODEBASE_OVERVIEW.md                      # This file
```

## 🧠 Architecture Overview

### Signal Processing Pipeline

```
┌─────────────┐     ┌──────────────┐     ┌──────────────┐
│  Audio      │────▶│  Normalizer  │────▶│  FFT Analyzer│
│  Input      │     │              │     │              │
└─────────────┘     └──────────────┘     └──────────────┘
                                              │
                                              ▼
                                    ┌──────────────────┐
                                    │ 4-FSK Demodulator│
                                    │                  │
                                    │ - Symbol timing  │
                                    │ - Level slicing  │
                                    │ - Shift registers│
                                    └──────────────────┘
                                              │
                    ┌─────────────────────────┼─────────────────────────┐
                    ▼                         ▼                         ▼
            ┌──────────────┐         ┌──────────────┐         ┌──────────────┐
            │  DMR Detector│         │  P25 Detector│         │  NXDN Detector│
            └──────────────┘         └──────────────┘         └──────────────┘
                    ▲                         ▲                         ▲
                    └─────────────────────────┼─────────────────────────┘
                                              │
                                    ┌──────────────────┐
                                    │  YSF Detector   │
                                    └──────────────────┘
                                              │
                                    ┌──────────────────┐
                                    │ Morse Detector  │
                                    └──────────────────┘
                                              │
                                              ▼
                                    ┌──────────────────┐
                                    │ Classification   │
                                    │ Output           │
                                    └──────────────────┘
```

### Key Components

#### 1. SignalClassificationEngine (Orchestration)
- **Location**: `SignalClassifier.Core/SignalClassificationEngine.cs`
- **Purpose**: Main pipeline coordinator
- **Responsibilities**:
  - Manages detector instances
  - Coordinates audio processing flow
  - Fires classification events
  - Handles threading and synchronization

#### 2. FourFskDemodulator (Core Demodulation)
- **Location**: `SignalClassifier.Core/DSP/FourFskDemodulator.cs`
- **Purpose**: Extract digital symbols from analog signal
- **Key Features**:
  - Symbol timing recovery
  - Adaptive level slicing
  - Shift register updates for sync detection
  - Polarity inversion handling

#### 3. Protocol Detectors (Parallel Detection)
- **Location**: `SignalClassifier.Core/Protocols/`
- **Pattern**: All implement `IProtocolDetector` interface
- **Common Methods**:
  ```csharp
  void Reset()                           // Reset detector state
  void ObserveBitStream(...)             // Update from demodulator
  ProtocolScore Evaluate(SignalFeatures) // Return confidence score
  ```

#### 4. UI Components (Windows Forms)
- **MainForm.cs**: Main window logic (~1200 lines)
- **Controls/**: Custom drawing controls
  - `SignalMeterControl`: Real-time audio level visualization
  - `SpectrumAndEyeControl`: FFT spectrum and symbol histogram

## 🔑 Key Design Patterns

### Pattern 1: Detector Interface
All protocol detectors follow the same interface:
```csharp
public interface IProtocolDetector
{
    string Name { get; }
    ProtocolCategory Category { get; }
    void Reset();
    void ObserveBitStream(ulong normalReg4800, ulong invReg4800, 
                         ulong normalReg2400, ulong invReg2400, 
                         ReadOnlySpan<byte> recentBytes);
    ProtocolScore Evaluate(SignalFeatures features);
}
```

### Pattern 2: DSP Static Classes
All signal processing algorithms are static classes:
```csharp
public static class MyAlgorithm
{
    public static (ResultType, Confidence) Process(ReadOnlySpan<float> samples)
    {
        // Pure function - no side effects
    }
}
```

### Pattern 3: Event-Driven UI
UI updates use event handlers:
```csharp
_engine.OnClassificationUpdated += OnClassificationUpdated;

private void OnClassificationUpdated(ClassificationSnapshot snapshot)
{
    if (InvokeRequired)
    {
        BeginInvoke(() => RenderSnapshot(snapshot));
        return;
    }
    RenderSnapshot(snapshot);
}
```

## 📊 Data Flow

### Audio Processing Flow
1. **Capture**: WASAPI loopback or file input
2. **Normalize**: DC blocking, AGC, resampling to 48kHz
3. **Analyze**: FFT for spectral features, baud rate estimation
4. **Demodulate**: Extract symbols from analog waveform
5. **Detect**: Parallel protocol detection using shift registers
6. **Classify**: Select best matching protocol

### UI Update Flow
1. **Engine** fires `OnClassificationUpdated` event
2. **MainForm** receives snapshot on background thread
3. **Invoke** to marshal to UI thread if needed
4. **Render** updates all controls and displays

## 🛠️ Common Agent Tasks

### Task 1: Add New Protocol Detector
1. Create new class in `Protocols/` folder
2. Implement `IProtocolDetector` interface
3. Register in `SignalClassificationEngine` constructor
4. Test with synthetic signals

### Task 2: Fix DSP Bug
1. Locate relevant algorithm file
2. Understand signal flow and data types
3. Make surgical fix
4. Verify with build and tests

### Task 3: Modify UI
1. Identify control in `MainForm.cs` or `Controls/`
2. Use `Invoke` for thread-safe updates
3. Test visual changes
4. Check for null reference issues

## ⚠️ Important Considerations

### Threading Model
- **UI Thread**: All Windows Forms controls must be accessed on UI thread
- **Background Thread**: Signal processing runs on background threads
- **Synchronization**: Use `Invoke`/`BeginInvoke` for cross-thread UI updates

### Null Safety
- Project uses nullable reference types
- Address all CS8602 warnings to prevent crashes
- Use null-conditional operators (`?.`) and null-coalescing (`??`)

### Signal Processing Accuracy
- DSP algorithms are mathematically sensitive
- Small changes can have large effects on detection accuracy
- Test thoroughly with real-world signals

## 📚 Related Documentation

- `README.md` - Project overview and usage
- `AGENT_WORKFLOW.md` - Detailed agent workflow guide
- `AGENT_QUICKSTART.md` - Quick start for agents
- `blueprint.md` - High-level architecture design

---

**Last Updated**: 2026-11-21
**Maintained For**: LLM Agents working with RandySDRDecoder
