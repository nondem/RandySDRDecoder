# LLM Agent README - RandySDRDecoder

Welcome! This repository has been optimized for LLM agents to work with efficiently.

## 🚀 Quick Start

### For First-Time Agents

1. **Read this file** (`LLM_AGENT_README.md`)
2. **Review the codebase structure**:
   ```powershell
   .\tools\analyze-codebase.ps1 summary
   ```
3. **Understand the architecture**: Read `CODEBASE_OVERVIEW.md`
4. **Start working**: Use patterns from existing code

### Essential Commands

```powershell
# Analyze codebase structure
.\tools\analyze-codebase.ps1 summary

# List all C# files
.\tools\analyze-codebase.ps1 files

# Show directory structure
.\tools\analyze-codebase.ps1 structure

# Build the project
dotnet build SignalClassifier.Workbench\SignalClassifier.Workbench.csproj -c Release

# Run tests (if available)
dotnet test

# Check for compilation errors
problems
```

## 📚 Documentation Hierarchy

| File | Purpose | When to Read |
|------|---------|--------------|
| **LLM_AGENT_README.md** | This file - agent onboarding | First time |
| **AGENT_QUICKSTART.md** | Quick reference for common tasks | Daily use |
| **AGENT_WORKFLOW.md** | Detailed workflow guide | Complex tasks |
| **CODEBASE_OVERVIEW.md** | Architecture and patterns | Understanding structure |
| **README.md** | Project overview and usage | Context |

## 🏗️ Codebase Structure

```
RandySDRDecoder/
├── SignalClassifier.Core/              # Core signal processing library
│   ├── DSP/                            # Digital signal processing
│   │   ├── FourFskDemodulator.cs      # 4-FSK demodulation (CRITICAL)
│   │   ├── MorseDecoder.cs            # CW/Morse decoding (CRITICAL)
│   │   ├── EncryptionAnalyzer.cs      # Encryption detection
│   │   ├── SpectralAndBaudAnalyzer.cs # FFT & baud analysis
│   │   └── AudioNormalizer.cs         # Signal normalization
│   │
│   ├── Protocols/                      # Protocol detectors
│   │   ├── DmrDetector.cs             # DMR protocol
│   │   ├── P25Detector.cs             # P25 protocol
│   │   ├── NxdnDetector.cs            # NXDN protocol
│   │   ├── YsfDetector.cs             # YSF protocol
│   │   └── MorseDetector.cs           # CW detection
│   │
│   ├── Models/                         # Data types
│   └── SignalClassificationEngine.cs   # Main orchestrator
│
├── SignalClassifier.Workbench/         # Windows Forms UI
│   ├── MainForm.cs                     # Main window (~1200 lines)
│   ├── SettingsForm.cs                 # Configuration dialog
│   └── Controls/                       # Custom controls
│       ├── SignalMeterControl.cs      # Audio level meter
│       └── SpectrumAndEyeControl.cs   # Spectrum display
│
├── tools/                              # Agent utilities
│   └── analyze-codebase.ps1           # Codebase analysis script
│
├── Start-App.ps1                       # Build & launch script
├── run-agent.bat                       # Quick start for agents
├── agent-config.json                   # Agent configuration
└── .github/extensions/                 # Extension configs
    └── agent-tools.json                # Tool definitions
```

## 🎯 Common Agent Tasks

### Task 1: Understand the Codebase

```powershell
# Get overview of project structure
.\tools\analyze-codebase.ps1 summary

# Read key documentation
view CODEBASE_OVERVIEW.md
view AGENT_QUICKSTART.md
```

### Task 2: Fix a Bug

1. **Locate relevant code**:
   ```powershell
   grep -n "error pattern" SignalClassifier.Core/
   ```

2. **Read the file**:
   ```markdown
   File: d:\00codeLab\RandySDRDecoder\SignalClassifier.Core\DSP\FourFskDemodulator.cs
   ```

3. **Make surgical changes** using `edit` tool

4. **Verify build**:
   ```powershell
   dotnet build SignalClassifier.Workbench\SignalClassifier.Workbench.csproj -c Release
   ```

5. **Check for errors**:
   ```markdown
   Tool: problems
   ```

### Task 3: Add New Feature

1. **Study existing patterns** in similar code
2. **Follow established conventions**:
   - Protocol detectors implement `IProtocolDetector`
   - DSP algorithms are static classes
   - UI updates use `Invoke`/`BeginInvoke`
3. **Test changes** with build and runtime testing

## 🔑 Key Patterns to Follow

### Pattern 1: Protocol Detector Implementation

```csharp
public class MyDetector : IProtocolDetector
{
    public string Name => "MyProtocol";
    public ProtocolCategory Category => ProtocolCategory.VhfUhfLmr;
    
    private bool _syncLocked;
    
    public void Reset()
    {
        _syncLocked = false;
    }
    
    public void ObserveBitStream(ulong normalReg4800, ulong invReg4800, 
                                ulong normalReg2400, ulong invReg2400, 
                                ReadOnlySpan<byte> recentBytes)
    {
        // Update detector state from demodulator
    }
    
    public ProtocolScore Evaluate(SignalFeatures features)
    {
        return new ProtocolScore
        {
            ProtocolName = Name,
            ConfidencePercent = _syncLocked ? 85.0 : 20.0,
            SyncLocked = _syncLocked
        };
    }
}
```

### Pattern 2: DSP Algorithm

```csharp
public static class MyAlgorithm
{
    public static (double result, double confidence) Process(ReadOnlySpan<float> samples)
    {
        // Pure function - no side effects
        // Input: audio samples
        // Output: processed result and confidence
        
        double sum = 0;
        foreach (var sample in samples)
        {
            sum += sample * sample;
        }
        
        return (Math.Sqrt(sum / samples.Length), 1.0);
    }
}
```

### Pattern 3: UI Thread Safety

```csharp
private void UpdateUiFromBackgroundThread()
{
    if (_control.InvokeRequired)
    {
        _control.Invoke(new Action(() => {
            _control.Text = "Updated value";
        }));
    }
    else
    {
        _control.Text = "Updated value";
    }
}
```

## ⚠️ Important Warnings

### Threading Model
- **UI Thread**: All Windows Forms controls must be accessed on UI thread
- **Background Thread**: Signal processing runs on background threads
- **Always use** `Invoke`/`BeginInvoke` for cross-thread UI updates

### Null Safety
- Project uses nullable reference types
- Address all CS8602 warnings to prevent crashes
- Use null-conditional operators (`?.`) and null-coalescing (`??`)

### Signal Processing Accuracy
- DSP algorithms are mathematically sensitive
- Small changes can have large effects on detection accuracy
- Test thoroughly with real-world signals

### Generated Files
- Don't commit generated files (test signals, recordings, settings)
- These are in `.gitignore` - respect this

## 🛠️ Agent Tools Available

### PowerShell Scripts
- `tools\analyze-codebase.ps1` - Codebase analysis
- `Start-App.ps1` - Build and launch
- `run-agent.bat` - Quick start for agents

### MCP Tools
- `view` - Read files
- `grep` - Search code patterns
- `semantic_search` - Conceptual search
- `problems` - Check compilation errors
- `list_powershell` - View active sessions

### Configuration Files
- `agent-config.json` - Agent configuration
- `.github/extensions/agent-tools.json` - Tool definitions

## 📖 Learning Path for Agents

### Level 1: Beginner
1. Read `LLM_AGENT_README.md` (this file)
2. Run `.\tools\analyze-codebase.ps1 summary`
3. Understand basic project structure

### Level 2: Intermediate
1. Read `CODEBASE_OVERVIEW.md`
2. Study existing protocol detectors
3. Learn the signal processing pipeline

### Level 3: Advanced
1. Read `AGENT_WORKFLOW.md`
2. Understand DSP algorithms in depth
3. Make complex changes to core functionality

## 🆘 Getting Help

If you're stuck:

1. **Check error messages** carefully
2. **Search for patterns** using grep/semantic_search
3. **Review documentation** files
4. **Use tools**: `problems`, `list_powershell`
5. **Look at similar code** for patterns

## 📝 Best Practices

✅ **DO:**
- Read code before making changes
- Make surgical, targeted edits
- Verify builds after every change
- Follow existing patterns
- Address nullable warnings
- Test changes thoroughly

❌ **DON'T:**
- Modify core DSP without understanding signal flow
- Ignore threading model in UI code
- Commit generated files
- Make large, untested refactors
- Skip build verification
- Break existing functionality

## 🎓 Understanding the Signal Pipeline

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

## 🔄 Recent Improvements for Agents

This repository has been enhanced with:

1. **Agent Documentation**: Comprehensive guides for LLM agents
2. **Analysis Tools**: PowerShell scripts for codebase exploration
3. **Configuration Files**: Agent-friendly settings and tools
4. **Quick Start Scripts**: Easy build and launch options
5. **Clear Patterns**: Documented coding conventions
6. **Bug Fixes**: Critical issues in DSP algorithms resolved

## 📞 Support

For questions or issues:
1. Review the documentation hierarchy
2. Check existing patterns in code
3. Use analysis tools to understand structure
4. Consult `AGENT_WORKFLOW.md` for detailed guidance

---

**Happy Coding!** 🚀

This repository is optimized for LLM agents to work efficiently and effectively. Follow the patterns, respect the threading model, and test your changes carefully.
