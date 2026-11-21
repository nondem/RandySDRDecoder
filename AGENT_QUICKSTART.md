# Agent Quick Start Guide

## 🚀 Getting Started as an LLM Agent

This guide helps you quickly understand and work with the RandySDRDecoder codebase.

### First Steps

1. **Read the main README** to understand the project:
   ```markdown
   File: d:\00codeLab\RandySDRDecoder\README.md
   ```

2. **Understand the structure**:
   - `SignalClassifier.Core/` - Signal processing algorithms
   - `SignalClassifier.Workbench/` - Windows Forms UI
   - `DSP/` - Digital signal processing (FFT, demodulation, decoding)
   - `Protocols/` - Protocol detectors (DMR, P25, NXDN, YSF, Morse)

3. **Build the project**:
   ```powershell
   cd d:\00codeLab\RandySDRDecoder
   dotnet build SignalClassifier.Workbench\SignalClassifier.Workbench.csproj -c Release
   ```

### Common Agent Tasks

#### 🔍 Finding Code
```powershell
# Search for a class or pattern
grep -n "class.*Detector" SignalClassifier.Core/Protocols/

# Find files matching a pattern
glob "**/*.cs"

# Semantic search for concepts
semantic_search "signal classification pipeline"
```

#### 🛠️ Making Changes
1. **Read first**: Always read the relevant code before editing
2. **Be surgical**: Make minimal, targeted changes
3. **Verify**: Run `dotnet build` after every change
4. **Test**: Check for errors with `problems` tool

#### 🐛 Debugging
```powershell
# Check for compilation errors
problems

# View error details in build output
grep -n "error CS" <build_output>
```

### Key Files to Know

| File | Purpose | When to Read |
|------|---------|--------------|
| `README.md` | Project overview | Starting any task |
| `SignalClassificationEngine.cs` | Main processing pipeline | Understanding data flow |
| `MainForm.cs` | UI logic | Making UI changes |
| `DSP/FourFskDemodulator.cs` | Core demodulation | Signal processing bugs |
| `DSP/MorseDecoder.cs` | Morse decoding | CW issues |

### Useful Commands

```powershell
# Build the project
dotnet build SignalClassifier.Workbench\SignalClassifier.Workbench.csproj -c Release

# Run tests (if available)
dotnet test

# Check for errors
problems

# List active sessions
list_powershell

# Read background output
read_powershell shellId "<id>" delay 5
```

### Code Patterns to Follow

#### Protocol Detectors
All protocol detectors follow the same pattern:
```csharp
public class MyDetector : IProtocolDetector
{
    public string Name => "MyProtocol";
    public ProtocolCategory Category => ProtocolCategory.VhfUhfLmr;
    
    public void Reset() { /* reset state */ }
    
    public void ObserveBitStream(...) { /* update from demodulator */ }
    
    public ProtocolScore Evaluate(SignalFeatures features) { /* return score */ }
}
```

#### UI Thread Safety
Always use `Invoke` for UI updates from background threads:
```csharp
if (control.InvokeRequired)
{
    control.Invoke(new Action(() => {
        control.Text = "New value";
    }));
}
else
{
    control.Text = "New value";
}
```

#### DSP Algorithms
DSP algorithms are static classes:
```csharp
public static class MyAlgorithm
{
    public static (ResultType, Confidence) Process(ReadOnlySpan<float> samples)
    {
        // Your algorithm here
    }
}
```

### Best Practices

✅ **DO:**
- Read code before making changes
- Make surgical, targeted edits
- Verify builds after every change
- Follow existing patterns
- Address nullable warnings

❌ **DON'T:**
- Modify core DSP without understanding signal flow
- Ignore threading model in UI code
- Commit generated files (test signals, recordings)
- Make large, untested refactors
- Skip build verification

### Quick Reference: Signal Pipeline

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

### Need Help?

If you're stuck:
1. Check error messages carefully
2. Search for similar patterns in existing code
3. Review README.md for context
4. Use `problems` tool to check compilation errors

---

**Remember**: This is a real-time signal processing application. Changes to DSP algorithms require careful testing and understanding of radio theory concepts.
