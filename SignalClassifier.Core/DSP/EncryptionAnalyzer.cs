using SignalClassifier.Core.Models;

namespace SignalClassifier.Core.DSP;

public static class EncryptionAnalyzer
{
    private const int EntropyWindowBytes = 256;
    private const int RingBufferSize = 512;
    private const double EncryptedEntropyThreshold = 7.35;
    private const double ClearVoiceEntropyMax = 6.85;

    private static readonly byte[] _entropyRingBuffer = new byte[RingBufferSize];
    private static int _ringWriteIdx = 0;

    public static (double EntropyBitsPerByte, EncryptionState State, string Details) Analyze(ReadOnlySpan<byte> payloadBytes)
    {
        if (payloadBytes.Length < EntropyWindowBytes)
            return (0.0, EncryptionState.Unknown, "Insufficient data");

        // Update ring buffer
        for (int i = 0; i < payloadBytes.Length && i < RingBufferSize; i++)
        {
            _entropyRingBuffer[_ringWriteIdx] = payloadBytes[i];
            _ringWriteIdx = (_ringWriteIdx + 1) % RingBufferSize;
        }

        // Compute Shannon entropy over recent window
        double entropy = ComputeShannonEntropy(_entropyRingBuffer, EntropyWindowBytes);

        // Protocol-specific header inspection
        var (headerState, details) = InspectProtocolHeaders(payloadBytes);

        EncryptionState state;
        if (entropy >= EncryptedEntropyThreshold)
            state = EncryptionState.LikelyEncryptedHighEntropy;
        else if (headerState == EncryptionState.EncryptedHeaderFlag)
            state = EncryptionState.EncryptedHeaderFlag;
        else if (entropy <= ClearVoiceEntropyMax)
            state = EncryptionState.Clear;
        else
            state = headerState;

        return (entropy, state, details);
    }

    private static double ComputeShannonEntropy(ReadOnlySpan<byte> buffer, int windowSize)
    {
        var histogram = new int[256];
        for (int i = 0; i < windowSize && i < buffer.Length; i++)
        {
            histogram[buffer[i]]++;
        }

        double entropy = 0.0;
        double log2Base = Math.Log(2);
        int validSymbols = 0;

        for (int i = 0; i < 256; i++)
        {
            if (histogram[i] > 0)
            {
                double p = histogram[i] / (double)windowSize;
                entropy -= p * Math.Log(p) / log2Base;
                validSymbols++;
            }
        }

        // Finite-sample correction bias (~ -0.4 bits for 256-byte windows)
        if (validSymbols < 256)
            entropy += (256.0 - validSymbols) / (256.0 * Math.Log(2));

        return entropy;
    }

    private static (EncryptionState State, string Details) InspectProtocolHeaders(ReadOnlySpan<byte> payloadBytes)
    {
        // P25 ALGID inspection (bytes following 48-bit Frame Sync 0x5575F5FF77FF)
        if (payloadBytes.Length >= 16)
        {
            for (int i = 0; i < Math.Min(16, payloadBytes.Length - 1); i++)
            {
                byte algid = payloadBytes[i];
                switch (algid)
                {
                    case 0x80: return (EncryptionState.Clear, "P25 Clear Voice");
                    case 0x81: return (EncryptionState.EncryptedHeaderFlag, "P25 DES-OFB");
                    case 0x84: return (EncryptionState.EncryptedHeaderFlag, "P25 AES-256");
                    case 0xAA: return (EncryptionState.EncryptedHeaderFlag, "P25 RC4/ADP");
                }
            }
        }

        // NXDN LICH/SACCH cipher bits inspection
        if (payloadBytes.Length >= 3 && payloadBytes[0] == 0xCD && payloadBytes[1] == 0xDB && payloadBytes[2] == 0x59)
        {
            if (payloadBytes.Length >= 4)
            {
                byte cipherBits = (byte)((payloadBytes[3] >> 6) & 0x03);
                switch (cipherBits)
                {
                    case 0x00: return (EncryptionState.Clear, "NXDN Clear");
                    case 0x01: return (EncryptionState.EncryptedHeaderFlag, "NXDN Scrambler");
                    case 0x02: return (EncryptionState.EncryptedHeaderFlag, "NXDN DES");
                    case 0x03: return (EncryptionState.EncryptedHeaderFlag, "NXDN AES");
                }
            }
        }

        // DMR Privacy flag inspection (simplified - would need full frame parsing)
        // Check for repeated patterns indicative of unencrypted AMBE+2/IMBE voice frames
        if (HasRepeatingStructure(payloadBytes))
            return (EncryptionState.Clear, "AMBE+2/IMBE Voice Structure");

        return (EncryptionState.Unknown, "No header markers detected");
    }

    private static bool HasRepeatingStructure(ReadOnlySpan<byte> data)
    {
        // Look for FEC/Golay structure and voice pitch periodicity
        const int CheckWindow = 64;
        if (data.Length < CheckWindow * 2) return false;

        int matches = 0;
        for (int i = 0; i < data.Length - CheckWindow; i++)
        {
            for (int j = 0; j < CheckWindow && i + j + CheckWindow < data.Length; j++)
            {
                if (data[i + j] == data[i + j + CheckWindow])
                    matches++;
            }
        }

        return matches > CheckWindow * 0.7; // 70% match threshold
    }
}
