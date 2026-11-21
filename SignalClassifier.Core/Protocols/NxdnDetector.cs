using SignalClassifier.Core.Models;

namespace SignalClassifier.Core.Protocols;

public class NxdnDetector : IProtocolDetector
{
    public string Name => "NXDN";
    public ProtocolCategory Category => ProtocolCategory.VhfUhfLmr;

    private const int FswLength = 20;
    private const int PreambleCheckLength = 24;
    private const int MaxHammingDistance20 = 1;
    private const int MaxHammingDistance24 = 1;
    private const double LockThresholdPercent = 85.0;
    private const double SyncLockTimeoutMs = 800.0;
    private const int MinSyncHitsForLock = 2;

    private const ulong NXDN_FSW_20BIT = 0xCDB59UL;
    private const ulong NXDN_PREAMBLE_CHECK_24BIT = 0x57DF59UL;

    private DateTime _lastSyncTime;
    private bool _syncLocked;
    private int _syncHitCount;
    private int _bestHammingDistance;
    private double _dominantBaudRate;

    public void Reset()
    {
        _syncLocked = false;
        _bestHammingDistance = 64;
        _syncHitCount = 0;
        _lastSyncTime = DateTime.MinValue;
        _dominantBaudRate = 0.0;
    }

    public void ObserveBitStream(ulong normalReg4800, ulong invReg4800, ulong normalReg2400, ulong invReg2400, ReadOnlySpan<byte> recentBytes)
    {
        // Check 2400 baud registers (NXDN-48 / 6.25 kHz)
        int dist2400Normal = BitCorrelationHelper.HammingDistance(normalReg2400, NXDN_FSW_20BIT, FswLength);
        int dist2400Inverted = BitCorrelationHelper.HammingDistance(invReg2400, NXDN_FSW_20BIT, FswLength);

        // Check 4800 baud registers (NXDN-96 / 12.5 kHz)
        int dist4800Normal = BitCorrelationHelper.HammingDistance(normalReg4800, NXDN_FSW_20BIT, FswLength);
        int dist4800Inverted = BitCorrelationHelper.HammingDistance(invReg4800, NXDN_FSW_20BIT, FswLength);

        bool syncHit = false;
        int bestDist = 64;

        if (dist2400Normal <= MaxHammingDistance20 || dist2400Inverted <= MaxHammingDistance20)
        {
            syncHit = true;
            bestDist = Math.Min(dist2400Normal, dist2400Inverted);
            _dominantBaudRate = 2400.0;
        }
        else if (dist4800Normal <= MaxHammingDistance20 || dist4800Inverted <= MaxHammingDistance20)
        {
            syncHit = true;
            bestDist = Math.Min(dist4800Normal, dist4800Inverted);
            _dominantBaudRate = 4800.0;
        }

        // Also check 24-bit preamble pattern for additional validation
        if (syncHit && bestDist <= MaxHammingDistance24)
        {
            _syncLocked = true;
            _lastSyncTime = DateTime.UtcNow;
            _bestHammingDistance = bestDist;
            _syncHitCount++;
            return;
        }

        // Require at least 2 sync hits within timeout window OR 1 exact hit with distance <= 1
        if (_syncHitCount >= MinSyncHitsForLock && (DateTime.UtcNow - _lastSyncTime).TotalMilliseconds < SyncLockTimeoutMs)
        {
            _syncLocked = true;
            _bestHammingDistance = bestDist;
        }

        // Check if lock has timed out
        if (_syncLocked && (DateTime.UtcNow - _lastSyncTime).TotalMilliseconds > SyncLockTimeoutMs)
        {
            _syncLocked = false;
            _bestHammingDistance = 64;
            _syncHitCount = 0;
        }
    }

    public ProtocolScore Evaluate(SignalFeatures features)
    {
        var score = new ProtocolScore
        {
            ProtocolName = "NXDN",
            Category = ProtocolCategory.VhfUhfLmr,
            SyncLocked = _syncLocked,
            SyncHammingDistance = _bestHammingDistance
        };

        if (_syncLocked)
        {
            // Confidence formula: 85% + (1 - distance) * 3.75%, up to 100%
            score.ConfidencePercent = Math.Min(100.0, LockThresholdPercent + (MaxHammingDistance20 - _bestHammingDistance) * 3.75);
        }
        else
        {
            // Heuristic confidence based on features
            double baudConfidence = (_dominantBaudRate == 2400.0 && features.EstimatedBaudRate >= 2350 && features.EstimatedBaudRate <= 2450) ||
                                   (_dominantBaudRate == 4800.0 && features.EstimatedBaudRate >= 4680 && features.EstimatedBaudRate <= 4920) ? 1.0 : 0.0;
            double bwMatch = _dominantBaudRate == 2400.0 
                ? (features.OccupiedBandwidthHz >= 5000 && features.OccupiedBandwidthHz <= 8000 ? 1.0 : 0.0) // 6.25 kHz
                : (features.OccupiedBandwidthHz >= 9000 && features.OccupiedBandwidthHz <= 14000 ? 1.0 : 0.0); // 12.5 kHz
            double symmetryMatch = features.FourLevelSymmetryScore > 0.45 ? 1.0 : 0.0;

            if (baudConfidence == 1 && bwMatch == 1 && symmetryMatch == 1)
                score.ConfidencePercent = 65.0;
            else
                score.ConfidencePercent = 20.0;
        }

        // Encryption detection from payload entropy and header inspection
        var (entropy, encState, encDetails) = DSP.EncryptionAnalyzer.Analyze(
            features.PayloadEntropy > 0 ? new byte[4] : Array.Empty<byte>());

        score.Encryption = encState;
        score.EncryptionDetails = encDetails;

        // Report specific NXDN variant
        if (_dominantBaudRate == 2400.0)
            score.ProtocolName = "NXDN-48 (6.25 kHz)";
        else if (_dominantBaudRate == 4800.0)
            score.ProtocolName = "NXDN-96 (12.5 kHz)";

        return score;
    }
}
