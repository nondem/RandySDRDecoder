# Agent Workflow Guide for RandySDRDecoder

This guide helps LLM agents efficiently work with the RandySDRDecoder codebase.

## Quick Start for Agents

### 1. Understanding the Project Structure

```
RandySDRDecoder/
├── SignalClassifier.Core/          # Core signal processing library
│   ├── DSP/                        # Digital signal processing algorithms
│   │   ├── FourFskDemodulator.cs   # 4-FSK demodulation (DMR/P25/NXDN/YSF)
│   │   ├── MorseDecoder.cs         # CW/Morse code decoder
│   │   ├── EncryptionAnalyzer.cs   # Encryption detection
│   │   ├── SpectralAndBaudAnalyzer.cs
│   │   └── AudioNormalizer.cs
│   ├── Protocols/                  # Protocol detectors
│   │   ├── DmrDetector.cs
│   │   ├── P25Detector.cs
│   │   ├── NxdnDetector.cs
│   │   ├── YsfDetector.cs
│   │   └── MorseDetector.cs
│   ├── Models/                     # Data types and structures
│   └── Testing/                    # Synthetic signal generators
│
├── SignalClassifier.Workbench/     # Windows Forms UI application
│   ├── MainForm.cs                 # Main window logic
│   ├── SettingsForm.cs             # Configuration dialog
│   └── Controls/                   # Custom UI controls
│       ├── SignalMeterControl.cs
│       └── SpectrumAndEyeControl.cs
│
├── Start-App.ps1                   # Build and launch script
├── run-agent.bat                   # Quick start for agents (see below)
└── AGENT_WORKFLOW.md               # This file
```

### 2. Common Agent Tasks

#### Building the Project
```powershell
# From PowerShell or terminal
cd d:\00codeLab\RandySDRDecoder
dotnet build SignalClassifier.Workbench\SignalClassifier.Workbench.csproj -c Release
```

#### Running Tests (if available)
```powershell
dotnet test
```

#### Viewing Code Structure
- Use `view` tool to read files
- Use `grep` to search for patterns
- Use `semantic_search` for conceptual queries
- Use `list_powershell` to check active sessions

### 3. Debugging Workflow

1. **Identify the issue**: Check error messages and logs
2. **Locate relevant code**: Use grep/semantic search
3. **Make targeted changes**: Edit specific files
4. **Verify build**: Run `dotnet build`
5. **Test**: Run application or unit tests

### 4. Key Files to Understand First

| File | Purpose | When to Read |
|------|---------|--------------|
| `README.md` | Project overview and features | Starting any new task |
| `SignalClassificationEngine.cs` | Main signal processing pipeline | Understanding data flow |
| `MainForm.cs` | UI logic and event handlers | Making UI changes |
| `DSP/FourFskDemodulator.cs` | Core demodulation algorithm | Signal processing bugs |
| `DSP/MorseDecoder.cs` | Morse code decoding | CW decoding issues |

### 5. Agent Commands Reference

#### File Operations
```powershell
# View a file
view d:\00codeLab\RandySDRDecoder\SignalClassifier.Core\Protocols\DmrDetector.cs

# Search for patterns
grep -n "class.*Detector" SignalClassifier.Core/Protocols/

# Find files by pattern
glob "**/*.cs"
```

#### Build & Run
```powershell
# Build the project
dotnet build SignalClassifier.Workbench\SignalClassifier.Workbench.csproj

# Run tests
dotnet test

# Check for compilation errors
problems
```

#### Session Management
```powershell
# List active PowerShell sessions
list_powershell

# Read output from background session
read_powershell shellId "<shell-id>" delay 5

# Stop a running command
stop_powershell shellId "<shell-id>"
```

### 6. Best Practices for Agents

1. **Read before writing**: Always read the relevant code first
2. **Make surgical changes**: Edit only what's necessary
3. **Verify builds**: Always run `dotnet build` after changes
4. **Use existing patterns**: Follow established coding conventions
5. **Document changes**: Update comments and documentation as needed

### 7. Common Pitfalls to Avoid

- Don't modify core DSP algorithms without understanding the signal flow
- Don't change UI thread handling (use `Invoke`/`BeginInvoke` properly)
- Don't ignore nullability warnings - they indicate potential crashes
- Don't commit generated files (test signals, recordings, settings)

### 8. Quick Reference: Signal Processing Pipeline

```
Audio Input → Normalization → FFT Analysis → 4-FSK Demodulation
                                              ↓
                                    Shift Register Updates
                                              ↓
                                    Protocol Detection (Parallel)
                                    ├─ DMR Detector
                                    ├─ P25 Detector
                                    ├─ NXDN Detector
                                    ├─ YSF Detector
                                    └─ Morse Detector
                                              ↓
                                    Classification Output
```

### 9. Testing Your Changes

1. **Compile**: `dotnet build` must succeed with no errors
2. **Check warnings**: Review nullable reference warnings
3. **Run application**: Use `Start-App.ps1` or `run-agent.bat`
4. **Verify behavior**: Test specific functionality you changed

### 10. Getting Help

If you're stuck:
1. Check the error messages carefully
2. Search for similar patterns in existing code
3. Review the README.md for project context
4. Use `problems` tool to check for compilation errors

---

**Remember**: This is a signal processing application with real-time audio handling. Changes to DSP algorithms require careful testing and understanding of the underlying radio theory.
