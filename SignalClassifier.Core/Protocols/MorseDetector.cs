using SignalClassifier.Core.DSP;
using SignalClassifier.Core.Models;

namespace SignalClassifier.Core.Protocols;

/// <summary>
/// Detects and decodes Morse code (CW) from audio.
/// Unlike the VHF/UHF digital modes, Morse is an on/off keyed tone
/// with variable-length dot/dash symbols. It is detected via energy
/// envelope analysis rather than sync-word correlation.
/// </summary>
public class MorseDetector : IProtocolDetector
{
    public string Name => "Morse (CW)";
    public ProtocolCategory Category => ProtocolCategory.HfDigital;

    private const double SyncLockTimeoutMs = 3000.0;
    private const double MinConfidence = 30.0;
    private const double MaxConfidence = 95.0;

    private MorseDecoderState _decoderState = new();
    private DateTime _lastToneTime;
    private bool _toneActive;
    private double _confidence;

    public void Reset()
    {
        _decoderState = new MorseDecoderState();
        _toneActive = false;
        _lastToneTime = DateTime.MinValue;
        _confidence = 0.0;
    }

    public void ObserveBitStream(ulong normalReg4800, ulong invReg4800, ulong normalReg2400, ulong invReg2400, ReadOnlySpan<byte> recentBytes)
    {
        // Morse detection does not use shift registers; the engine feeds audio
        // directly to the MorseDecoder via a separate path (see PushSamples).
        // This method is kept for interface compatibility.

        // Track tone activity based on recent RMS (approximated from register non-zero)
        bool hasTone = normalReg4800 != 0 || invReg4800 != 0 || normalReg2400 != 0 || invReg2400 != 0;

        if (hasTone)
        {
            _toneActive = true;
            _lastToneTime = DateTime.UtcNow;
            _confidence = Math.Min(MaxConfidence, _confidence + 2.0);
        }
        else
        {
            if (_toneActive && (DateTime.UtcNow - _lastToneTime).TotalMilliseconds > SyncLockTimeoutMs)
            {
                _toneActive = false;
                _confidence = Math.Max(MinConfidence, _confidence - 5.0);
            }
        }
    }

    /// <summary>
    /// Feeds raw audio samples directly to the Morse decoder.
    /// Called by SignalClassificationEngine.PushSamples for each audio block.
    /// </summary>
    public string? ProcessAudio(ReadOnlySpan<float> samples)
    {
        if (samples.IsEmpty)
            return null;

        var decoded = MorseDecoder.DecodeBlock(samples, ref _decoderState);

        if (!string.IsNullOrWhiteSpace(decoded))
        {
            _toneActive = true;
            _lastToneTime = DateTime.UtcNow;
            _confidence = Math.Min(MaxConfidence, _confidence + 5.0);
        }

        return decoded;
    }

    public ProtocolScore Evaluate(SignalFeatures features)
    {
        var score = new ProtocolScore
        {
            ProtocolName = Name,
            Category = Category,
            SyncLocked = _toneActive,
            SyncHammingDistance = _toneActive ? 0 : 64,
            ConfidencePercent = _toneActive ? _confidence : MinConfidence,
            DecodedText = _decoderState.LastDecodedText,
        };

        // Heuristic: CW tends to have narrow occupied bandwidth (< 1 kHz)
        // and low 4-FSK symmetry (since it's not 4-FSK at all)
        if (!features.HasSignal)
        {
            score.ConfidencePercent = 0.0;
            score.DecodedText = string.Empty;
        }
        else if (features.OccupiedBandwidthHz > 0 && features.OccupiedBandwidthHz < 1500
                 && features.FourLevelSymmetryScore < 0.3)
        {
            score.ConfidencePercent = Math.Min(MaxConfidence, score.ConfidencePercent + 10.0);
        }

        score.Encryption = EncryptionState.Clear;
        score.EncryptionDetails = "Morse code (unencrypted)";

        return score;
    }
}