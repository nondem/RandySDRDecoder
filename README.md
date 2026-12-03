# RandySDRDecoder - SDR Audio and Digital Voice Decoder

<div align="center">

![.NET](https://img.shields.io/badge/.NET-10.0-purple)
![Platform](https://img.shields.io/badge/Platform-Windows-lightgrey)

**Windows audio decoding workbench for DMR, P25, NXDN, Yaesu System Fusion, and Morse code.**

</div>

## Overview

RandySDRDecoder receives audio from an SDR application's Windows playback
endpoint or an existing WAV recording. Its guided workflow is **source ->
protocol -> output -> start/stop**.

Digital voice and frame/data decoding use the external **DSD-FME** backend.
Morse text decoding is implemented in C#. The application does not use machine
learning and does not present heuristic sync scores as proof of a decoded call.

### Current implementation and validation

- Digital decoding uses the official DSD-FME portable runtime, pinned to release
  **20260715**. It must be installed separately; Morse works without it.
- The application preserves native capture audio and uses continuous,
  anti-aliased conversion for decoder input.
- The latest verification passed a Release build and **13 regression checks**.
  The optional official-backend suite passed **14 checks total**, including
  startup and offline EOF handling for all seven digital mode selections.
- These backend checks use silence, not valid RF voice fixtures. **Intelligible
  voice and correct call identifiers have not been independently verified for
  every protocol.** The repository's synthetic `TestSignals` are not conformance
  fixtures.
- The desktop layout was inspected, but full GUI WAV/CW workflow validation
  remains incomplete after an automation timeout.

## Key Features

### 🎯 Decoding workflows
- **Live SDR Audio**: WASAPI loopback input with live clear-voice playback
- **WAV Recordings**: Offline decoding; optional voice playback after processing
- **Protocol Selection**: Auto covers DMR/P25; select NXDN variants and YSF explicitly
- **Results**: Decoded voice WAV, actual backend frame/data logs, or a CW transcript

### 📡 Protocol modes

The following are integrated backend capabilities, not an end-to-end RF
certification matrix.

| Protocol | Implementation | Input / limitations |
|----------|----------------|---------------------|
| **Auto (DMR / P25)** | DSD-FME `-ft` | UI auto workflow covers DMR/P25; select NXDN and YSF explicitly |
| **DMR** | DSD-FME `-fs`, AMBE voice and frame/data parsing | BS/MS; two voice slots; optional inversion |
| **P25 Phase 1** | DSD-FME `-f1`, IMBE voice and frame/data parsing | Clean discriminator input; simulcast/QPSK quality depends on source |
| **P25 Phase 2** | DSD-FME `-f2 -m2`, AMBE voice and TDMA parsing | May require WACN/system ID/NAC for standalone traffic |
| **NXDN-48** | DSD-FME `-fi`, AMBE voice and frame/data parsing | 2400 symbols/s; 6.25 kHz; select explicitly; optional inversion |
| **NXDN-96** | DSD-FME `-fn`, AMBE voice and frame/data parsing | 4800 symbols/s; 12.5 kHz; select explicitly; optional inversion |
| **YSF** | DSD-FME `-fy`, System Fusion voice and frame/data parsing | Select explicitly |
| **Morse (CW)** | Streaming C# envelope/timing decoder | Clean keyed tone; configured 5-60 WPM; ITU letters/numbers/punctuation |

Encrypted voice is not decrypted. The app does not tune radios, follow trunking
grants, recover missing RF information, or implement an I/Q demodulator.

### 🔍 Decoder feedback
- **Audio Level Meter**: Input RMS level, not calibrated RF signal strength
- **Backend Evidence**: Real protocol/frame messages, including identifiers and
  encryption indications when reported by the backend; no entropy-based guesses

### 🎛️ User Interface
- **Dual Mode Operation**: Switch between live SDR audio and WAV recordings
- **Guided Controls**: Source, protocol, voice output, and one start/stop action
- **Contextual Options**: NXDN/DMR inversion, P25 Phase 2 parameters, and CW speed
- **Decoder Output**: Real backend messages; no prototype confidence scoreboard,
  placeholder spectrum/eye diagram, or guessed encryption status

### 🎙️ Audio Recording & Playback
- **Built-in Recorder**: Capture live audio streams to WAV files
- **Playback Control**: Preview the source WAV separately from decoded voice
- **Loopback Capture**: Select the playback endpoint receiving the SDR signal;
  no microphone capture or direct SDR hardware control

## Architecture

```
RandySDRDecoder
├── SignalClassifier.Workbench
│   ├── MainForm / MainForm.Layout  # Guided UI and session lifecycle
│   ├── CaptureAudioPipeline        # Native recording and queued analysis
│   ├── DsdDecoderSession           # Backend process, local transport, results
│   ├── DecoderMode                 # Protocol names and backend switches
│   └── SettingsForm                # Backend and results-folder settings
├── SignalClassifier.Core
│   ├── DSP
│   │   ├── DecoderAudioConverter   # Downmix and continuous 48 kHz conversion
│   │   ├── StreamingResampler      # Anti-aliased stream resampling
│   │   └── MorseDecoder            # Streaming CW text extraction
│   ├── Protocols                   # Legacy prototypes; not used by the UI
│   └── Testing                     # Synthetic generators; not RF fixtures
├── tools
│   ├── AudioPipelineChecks         # Console regression-check runner
│   └── dsd-fme                     # Locally installed, git-ignored runtime
├── Install-Decoder.ps1             # Pinned, SHA-256-verified backend installer
└── Start-App.ps1                   # Restore, Release build, and launch
```

## Getting Started

### Prerequisites
- **Windows 10/11** (64-bit)
- **.NET 10.0 SDK** for the documented build/run workflow
- A Windows playback endpoint supporting WASAPI loopback for live capture
- Official DSD-FME Windows portable runtime for digital voice/data decoding

### Installation & Running

1. **Clone the repository**:
   ```powershell
   git clone https://github.com/nondem/RandySDRDecoder.git
   cd RandySDRDecoder
   ```

2. **Install the digital decoder and run the application**:
   ```powershell
   .\Install-Decoder.ps1
   .\Start-App.ps1
   ```

   `Install-Decoder.ps1` downloads the official portable archive, verifies its
   pinned SHA-256 digest, and extracts it into `tools\dsd-fme`. Internet access
   is needed for installation and any missing NuGet packages.

   `Start-App.ps1` checks the SDK, restores dependencies, builds the workbench
   in Release mode, and launches it. For CW-only use, skip the decoder installer;
   the launcher's missing-backend warning does not prevent Morse decoding.

   Keep the backend executable and its portable DLLs together. If using an
   existing installation elsewhere, select `dsd-fme.exe` in **Settings**.

3. **Manual build** (alternative):
   ```powershell
   dotnet restore .\SignalClassifier.Workbench\SignalClassifier.Workbench.csproj
   dotnet build SignalClassifier.Workbench\SignalClassifier.Workbench.csproj --configuration Release
   dotnet run --project SignalClassifier.Workbench\SignalClassifier.Workbench.csproj --configuration Release --no-build
   ```

## Usage Guide

### Live SDR audio
1. Select **Live SDR audio** and the endpoint receiving your SDR's discriminator audio.
2. Select the protocol. **Auto (DMR / P25)** does not include NXDN or YSF.
3. For digital modes, choose the voice output device or uncheck **Play decoded
   voice**. With playback enabled, the output must differ from the captured
   endpoint to prevent audio feedback.
4. Click **Start decoding**. Read actual protocol/frame messages in Decoder output.
5. Click **Stop decoding** when finished. Stopping a live session saves partial results.

### File Mode Analysis
1. Select **WAV recording**, then **Browse...**.
2. Select the protocol and click **Start decoding**.
3. Voice plays after decoding if **Play decoded voice** is checked.
4. **Open results** opens the session folder after decoding stops. A session
   without decoded voice is reported as such, not as a successfully decoded call.

### Morse (CW)
1. Choose a live source or WAV containing a clean keyed CW tone.
2. Select **Morse (CW)** and set **CW sending speed** to the signal's speed
   (**5-60 WPM**, default 20).
3. Click **Start decoding**. Text is accumulated across audio packets and saved
   as `morse.txt` when the session ends.

CW does not synthesize voice. Live CW hides the output row. In WAV mode,
**Preview output** applies only to **Play source**, which previews the original
recording rather than the decoded text.

### Recording Audio
1. Select **Live SDR audio**, choose its playback endpoint, and start decoding.
2. Click **Record source** while decoding live audio.
3. Click **Stop recording** to finalize the original source WAV.
4. After stopping decoding, **Use last recording** selects it for offline decoding.
5. **Play source** previews the input, not synthesized digital voice.

Recordings preserve the capture endpoint's native sample rate, channels, bit depth,
and PCM/IEEE-float format. Only valid, complete frames from each WASAPI packet are
written, without gain adjustment, resampling, or timing-based sample removal.
Recording duration is calculated from captured frames, not elapsed wall-clock time.
WASAPI loopback may deliver no packets while the endpoint is idle; those intervals
are not filled with synthetic silence. Capture/analysis errors are reported rather
than silently discarding packets.

### Saved files

By default, paths are relative to the application's executable directory, not
the repository root:

| Location | Contents |
|----------|----------|
| `Recordings\Capture_<timestamp>.wav` | Original live source audio, when recording is enabled |
| `Decoded\<timestamp>_<session-id>\decoded-voice.wav` | Digital voice result; an empty completed result can indicate no voice decoded |
| `Decoded\<timestamp>_<session-id>\decoder-output.txt` | Complete backend frame/data messages |
| `Decoded\<timestamp>_<session-id>\morse.txt` | CW transcript |
| `settings.json` | Saved backend/results settings, audio endpoints, and CW speed |

The default Release executable directory is
`SignalClassifier.Workbench\bin\Release\net10.0-windows`.
**Settings** can override the decoded-results root, but not the source-recording
folder. **Open results** opens the most recent session folder.

Offline decoding temporarily creates `decoder-input.wav`. A successful backend
run finalizes `backend-voice.wav`, which becomes `decoded-voice.wav`; the
temporary input is removed during shutdown. Interrupted offline decoding may
leave an incomplete `backend-voice.wav`, and does not present it as a finalized
voice result. Stopping live decoding saves a partial session.

## Audio source requirements and fidelity

For digital decoding, route the SDR's **unfiltered discriminator/baseband audio**
to the selected endpoint, preferably at **48 kHz** or higher. Disable voice
enhancements, noise suppression, de-emphasis, squelch chopping, spatial effects,
and lossy codecs upstream; avoid clipping and unrelated system sounds. Both stereo
channels are retained in the recording, but analysis averages them to mono, so use
matching channels (not stereo I/Q or opposite-polarity signals). Ordinary decoded
speech does not contain the original DMR/P25/NXDN/YSF symbols.

Live processing runs on a bounded background queue, independently of UI updates.
Backend input uses a continuous, anti-aliased mono resampler to 48 kHz (64 taps,
32 input frames of delay when resampling), then signed 16-bit PCM. No app-side AGC
or DC blocker changes the symbols. Input outside PCM headroom stops decoding with
an explicit error instead of silently clipping.
The original WAV is unaffected. A faithful capture is necessary but does not
certify protocol decoding or recover samples already lost upstream.

## Technical Details

### Signal Processing Pipeline
1. WASAPI packet capture or WAV reading, retaining valid complete source frames.
2. Stream-local downmix/resampling; silence is retained for CW character/word gaps.
3. Digital: DSD-FME receives 48 kHz mono PCM over loopback TCP (live) or a temporary
   WAV (offline). CW: the native streaming decoder receives 48 kHz mono floats.
4. Live digital voice returns as 8 kHz signed PCM over loopback UDP, using the
   selected mode's mono/stereo format. Managed writers save voice and frame/data
   logs. Offline voice uses the backend's finalized WAV, not UDP preview packets,
   to avoid packet loss during accelerated file processing. CW saves `morse.txt`.
5. Live playback uses the explicitly selected Windows output. Offline playback
   starts after decoding, avoiding accelerated-file buffer overflows.

Only local loopback sockets are used. The portable Cygwin backend can fail to
terminate at TCP EOF; live Stop explicitly terminates the app-owned process and
finalizes the managed WAV. Offline success requires a normal zero-code exit.

### Protocol engineering audit

The original C# DMR/P25/NXDN/YSF classes only matched sync words. They had no frame
assembly, FEC/CRC validation, real payload parser, or voice vocoder. P25 Phase 2
was absent. The shared demodulator sampled one rate for both register sets and
checked sync only at block ends; the spectral analyzer did not call an FFT, and
synthetic files did not contain conformant protocol frames. Those paths are
retained as legacy experimental code, **not used for application decoding**.
The UI no longer shows their scores, placeholder spectrum/eye diagram, or
fabricated payload/encryption telemetry.

Morse's incorrect mappings and per-block character flushing were replaced with
continuous envelope windows, mark/gap state, 3-unit character and 7-unit word
spacing, and an explicit EOF flush.

Backend support is documented by upstream, and mode selection/process/audio
contracts are tested locally. This is **not certification of every real-world
protocol variant**. There are no independent valid RF voice recordings for all
modes in this repository; the old `TestSignals` are not conformance fixtures.
Confirm actual call identifiers and intelligible voice using known clear-signal
captures for each mode before claiming end-to-end RF validation.

References: [DSD-FME usage](https://github.com/lwvmobile/dsd-fme/blob/audio_work/examples/Example_Usage.md),
[Windows release 20260715](https://github.com/lwvmobile/dsd-fme/releases/tag/20260715),
[upstream copyright/license notices](https://github.com/lwvmobile/dsd-fme/blob/audio_work/COPYRIGHT).

## Configuration

Access the **Settings** dialog to customize:
- DSD-FME executable location (blank enables discovery in `tools\dsd-fme`)
- Results output folder

The main window contains audio source/output selection and contextual protocol
options:

- **Invert input**: DMR and NXDN only.
- **P25 P2 WACN / SYS / NAC**: Optional 11 hexadecimal digits, combining WACN
  (5), system ID (3), and NAC (3), for example `BEE00ABC123`.
- **CW sending speed**: Morse only.

Backend/results settings are saved from the settings dialog. Audio endpoints and
CW speed are saved when decoding starts. The app initially selects live input
and Auto; protocol, inversion, and P25 parameters are not persisted.
Older serialized DSP/debug settings remain for compatibility, but the digital
workflow does not apply those unwired controls.

## Troubleshooting

### Common Issues

**No audio devices detected:**
- Check that Windows has an active playback endpoint and click **Refresh devices**.
- Route the SDR output to that same endpoint; the app lists playback devices,
  not microphones or recording-device inputs.
- Inspect Decoder output for device-enumeration or capture errors.

**DSD-FME is missing or will not start:**
- Run `.\Install-Decoder.ps1`, or select an existing executable in **Settings**.
- Keep all portable runtime DLLs beside the executable.
- If the installer reports an incomplete installation, inspect that directory
  before retrying; it deliberately does not overwrite it.
- Read the session's `decoder-output.txt` and the displayed error.

**No decoded voice:**
- Check the backend log for real frame sync, CRC errors, and encryption indications.
- Select NXDN-48/NXDN-96 or YSF explicitly; Auto is DMR/P25 only.
- Confirm clean, unclipped discriminator audio and correct signal polarity.
- For P25 Phase 2 standalone traffic, supply the correct WACN/system ID/NAC.
- A carrier, ordinary speech, a toy test file, or a sync-like pattern is not proof
  of a valid clear digital voice transmission.

**Clipped input, queue overflow, or playback problems:**
- Reduce upstream SDR/source gain when decoder input exceeds PCM headroom.
- Disable upstream audio enhancements and unrelated sounds on the captured endpoint.
- A queue overflow stops processing explicitly rather than silently losing
  samples. Check that the backend and storage can keep up with live input.
- Choose a separate output endpoint or disable **Play decoded voice** if the
  application reports a feedback risk.

**Incorrect or missing CW text:**
- Match **CW sending speed** to the signal and use a clean keyed tone with
  distinct silence between marks. The current decoder is an envelope/timing
  decoder, not an adaptive noisy-RF CW receiver.

**Application won't start:**
- Verify .NET 10.0 SDK is installed: `dotnet --version`
- Check that all NuGet packages are restored
- Review the log output for specific errors

## Development

### Audio pipeline regression checks

The repository uses a console check runner, not a `dotnet test` suite:

```powershell
dotnet run --project tools\AudioPipelineChecks\AudioPipelineChecks.csproj --configuration Release
# Also exercise the installed official backend's mode startup and offline EOF:
dotnet run --project tools\AudioPipelineChecks\AudioPipelineChecks.csproj --configuration Release -- --backend tools\dsd-fme\dsd-fme-portable\dsd-fme\dsd-fme.exe
```

Checks cover byte-identical native WAV payloads under irregular packet timing,
valid-byte boundaries, stereo frame alignment, PCM/float formats, recording-stop
races, explicit queue overflow and analysis failures, stream reset, and continuous
resampling, ITU Morse text at 5/20/60 WPM, backend argument validation, simulated
PCM/UDP voice and metadata transport, and nonzero exit handling.
Official-backend checks use silence and validate mode selection/EOF, not actual
RF voice decoding. Resampling checks require alias and 5 kHz reconstruction error below
-60 dBFS. These are deterministic checks; a new end-to-end recording on the actual
SDR/audio device is still required to assess upstream quality.

To create a known 20 WPM CW WAV for a manual GUI check:

```powershell
dotnet run --project tools\AudioPipelineChecks\AudioPipelineChecks.csproj --configuration Release -- --cw-fixture .\cw-validation.wav
```

Open it in WAV mode, select Morse at 20 WPM, and expect `SOS PW A4.?/@-`.
This generated CW fixture is not a digital-voice protocol fixture.

### Building from Source
```powershell
# Restore dependencies
dotnet restore .\SignalClassifier.Workbench\SignalClassifier.Workbench.csproj

# Build in Release mode
dotnet build SignalClassifier.Workbench\SignalClassifier.Workbench.csproj -c Release

# Run the console regression checks
dotnet run --project tools\AudioPipelineChecks\AudioPipelineChecks.csproj -c Release
```

### Project Structure
- **SignalClassifier.Core**: Platform-independent signal processing library
- **SignalClassifier.Workbench**: Windows Forms UI application
- **tools\AudioPipelineChecks**: Deterministic audio/CW/backend transport checks
- **Install-Decoder.ps1**: Official portable backend installer
- **Start-App.ps1**: Automated build and launch script

## License

The project's existing license designation is MIT, but the repository currently
does not include a standalone `LICENSE` file. Confirm application licensing
before redistributing its code.

DSD-FME and its portable dependencies are separate third-party software, not
covered by this project's license. The installer pins release 20260715 and
verifies its published SHA-256 digest. The runtime is installed locally and is
git-ignored, not redistributed in this repository. Review upstream's mixed
ISC/GPL and dependency licenses before packaging or redistributing it; retain
all required notices and provide corresponding source where applicable.

## Contributing

Contributions are welcome! Please feel free to submit a Pull Request.

## Acknowledgments

- Built with **.NET 10.0** and **Windows Forms**
- Audio capture powered by **NAudio** library
- Digital voice and frame/data decoding provided by **DSD-FME** and its dependencies
- Inspired by the digital radio communication community

## LLM Agent Support

This repository also includes agent guides and historical architecture notes.
Some describe the earlier native-classifier UI; use this README and the current
source as the authority for the backend-driven application:

- **[LLM_AGENT_README.md](LLM_AGENT_README.md)** - Primary guide for agent onboarding
- **[AGENT_QUICKSTART.md](AGENT_QUICKSTART.md)** - Quick reference for daily tasks
- **[AGENT_WORKFLOW.md](AGENT_WORKFLOW.md)** - Detailed workflow procedures
- **[CODEBASE_OVERVIEW.md](CODEBASE_OVERVIEW.md)** - Architecture and patterns
- **[AGENT_IMPROVEMENTS_SUMMARY.md](AGENT_IMPROVEMENTS_SUMMARY.md)** - Summary of agent improvements

See [LLM_AGENT_README.md](LLM_AGENT_README.md) for how to use these resources when making code changes.

## Support

For issues, questions, or suggestions, please [open an issue](https://github.com/nondem/RandySDRDecoder/issues) on GitHub.
Include the selected protocol, input format, relevant decoder log, and whether
the input is discriminator audio or already-decoded speech. Share captures only
when you are authorized to do so.

---

<div align="center">

**Happy Monitoring! 📻**

*Made with ❤️ for the digital radio enthusiast community*

</div>
