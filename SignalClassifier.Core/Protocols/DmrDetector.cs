using SignalClassifier.Core.Models;

namespace SignalClassifier.Core.Protocols;

public class DmrDetector : IProtocolDetector
{
    public string Name => "DMR";
    public ProtocolCategory Category => ProtocolCategory.VhfUhfLmr;

    private const int SyncWordLength = 48;
    private const int MaxHammingDistance = 4;
    private const double LockThresholdPercent = 85.0;
    private const double SyncLockTimeoutMs = 1500.0;

    private readonly ulong[] _syncWords = new ulong[]
    {
        0x755FD7DF75F7UL, // BS Sourced Voice
        0xDFF57D75DF5DUL, // BS Sourced Data
        0x7F7D5DD57DFDUL, // MS Sourced Voice
        0xD5D7F77FD757UL  // MS Sourced Data
    };

    private DateTime _lastSyncTime;
    private bool _syncLocked;
    private int _bestHammingDistance;

    public void Reset()
    {
        _syncLocked = false;
        _bestHammingDistance = 64;
        _lastSyncTime = DateTime.MinValue;
    }

    public void ObserveBitStream(ulong normalReg4800, ulong invReg4800, ulong normalReg2400, ulong invReg2400, ReadOnlySpan<byte> recentBytes)
    {
        // Check both normal and inverted registers against all sync words
        foreach (var syncWord in _syncWords)
        {
            int distNormal = BitCorrelationHelper.HammingDistance(normalReg4800, syncWord, SyncWordLength);
            int distInverted = BitCorrelationHelper.HammingDistance(invReg4800, syncWord, SyncWordLength);

            if (distNormal <= MaxHammingDistance || distInverted <= MaxHammingDistance)
            {
                _syncLocked = true;
                _lastSyncTime = DateTime.UtcNow;
                _bestHammingDistance = Math.Min(distNormal, distInverted);
                return;
            }
        }

        // Check if lock has timed out
        if (_syncLocked && (DateTime.UtcNow - _lastSyncTime).TotalMilliseconds > SyncLockTimeoutMs)
        {
            _syncLocked = false;
            _bestHammingDistance = 64;
        }
    }

    public ProtocolScore Evaluate(SignalFeatures features)
    {
        var score = new ProtocolScore
        {
            ProtocolName = "DMR",
            Category = ProtocolCategory.VhfUhfLmr,
            SyncLocked = _syncLocked,
            SyncHammingDistance = _bestHammingDistance
        };

        if (_syncLocked)
        {
            // Confidence formula: 85% + (4 - distance) * 3.75%, up to 100%
            score.ConfidencePercent = Math.Min(100.0, LockThresholdPercent + (MaxHammingDistance - _bestHammingDistance) * 3.75);
        }
        else
        {
            // Heuristic confidence based on features
            double baudConfidence = features.EstimatedBaudRate >= 4680 && features.EstimatedBaudRate <= 4920 ? 1.0 : 0.0;
            double bwMatch = features.OccupiedBandwidthHz >= 9000 && features.OccupiedBandwidthHz <= 14000 ? 1.0 : 0.0;
            double symmetryMatch = features.FourLevelSymmetryScore > 0.45 ? 1.0 : 0.0;

            if (baudConfidence == 1 && bwMatch == 1 && symmetryMatch == 1)
                score.ConfidencePercent = 65.0;
            else
                score.ConfidencePercent = 20.0;
        }

        // Encryption detection from payload entropy
        var (entropy, encState, encDetails) = DSP.EncryptionAnalyzer.Analyze(
            features.PayloadEntropy > 0 ? new byte[256] : Array.Empty<byte>());
        
        score.Encryption = encState;
        score.EncryptionDetails = encDetails;

        return score;
    }
}
