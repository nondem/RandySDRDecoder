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
    public bool HasSignal { get; set; }
    public float RmsLevel { get; set; }
    public double OccupiedBandwidthHz { get; set; }
    public double CenterFrequencyHz { get; set; }
    public double EstimatedBaudRate { get; set; }
    public double BaudConfidence { get; set; }
    public double FourLevelSymmetryScore { get; set; } // 0.0 to 1.0 (measures outer/inner C4FM symbol clustering)
    public double PayloadEntropy { get; set; }         // 0.0 to 8.0 bits/byte
    public bool PolarityInverted { get; set; }
    public float[] SpectrumDb { get; set; } = Array.Empty<float>();
    public float[] SymbolHistogram { get; set; } = Array.Empty<float>(); // 64 bins from -1.5 to +1.5 normalized symbol amplitude
}

public sealed class ProtocolScore
{
    public string ProtocolName { get; set; } = "Unknown";
    public ProtocolCategory Category { get; set; } = ProtocolCategory.Unknown;
    public double ConfidencePercent { get; set; }
    public bool SyncLocked { get; set; }
    public int SyncHammingDistance { get; set; } = 64;
    public EncryptionState Encryption { get; set; } = EncryptionState.Unknown;
    public string EncryptionDetails { get; set; } = "None";
    public string DecodedText { get; set; } = string.Empty; // Decoded message text (Morse, etc.)
}

public sealed class ClassificationSnapshot
{
    public DateTime TimestampUtc { get; init; } = DateTime.UtcNow;
    public SignalFeatures Features { get; init; } = new();
    public ProtocolScore BestMatch { get; init; } = new();
    public IReadOnlyList<ProtocolScore> AllScores { get; init; } = Array.Empty<ProtocolScore>();
}
