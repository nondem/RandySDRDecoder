namespace SignalClassifier.Core.DSP;

public static class FourFskDemodulator
{
    private const int SamplesPerSymbol4800 = 10; // 48000 / 4800
    private const int SamplesPerSymbol2400 = 20; // 48000 / 2400
    private const float PhaseLockGain = 0.05f;
    private const float AttackCoeff = 0.1f;
    private const float DecayCoeff = 0.9f;

    private class DemodState
    {
        public double Mu { get; set; } = 0.0;
        public ulong ShiftRegisterNormal4800 { get; set; }
        public ulong ShiftRegisterInverted4800 { get; set; }
        public ulong ShiftRegisterNormal2400 { get; set; }
        public ulong ShiftRegisterInverted2400 { get; set; }
        public byte[] PayloadBuffer { get; set; } = new byte[256];
        public int PayloadWriteIdx { get; set; }
        public float Lmax { get; set; } = 1.0f;
        public float PreviousSample { get; set; }
    }

    private static readonly Dictionary<int, DemodState> _stateCache = new();

    public static (ulong normalReg4800, ulong invReg4800, ulong normalReg2400, ulong invReg2400, float symmetryScore, float[] histogram) Demodulate(
        ReadOnlySpan<float> samples, 
        double estimatedBaudRate,
        bool polarityInverted)
    {
        int samplesPerSymbol = estimatedBaudRate >= 3600 ? SamplesPerSymbol4800 : SamplesPerSymbol2400;
        int symbolCount = samples.Length / samplesPerSymbol;

        // Boxcar matched filter
        var filtered = new float[samples.Length];
        int boxcarLen = estimatedBaudRate >= 3600 ? 8 : 16;
        for (int i = 0; i < samples.Length; i++)
        {
            double sum = 0.0;
            for (int j = 0; j < boxcarLen && i - j >= 0; j++)
            {
                sum += samples[i - j];
            }
            filtered[i] = (float)(sum / Math.Min(boxcarLen, i + 1));
        }

        // Symbol timing recovery and slicing
        var stateKey = estimatedBaudRate.GetHashCode();
        if (!_stateCache.ContainsKey(stateKey))
            _stateCache[stateKey] = new DemodState();

        var state = _stateCache[stateKey];
        float[] symbolLevels = new float[symbolCount];
        int symbolIdx = 0;
        double prevMu = 0.0;

        for (int sym = 0; sym < symbolCount && symbolIdx + samplesPerSymbol <= filtered.Length; sym++)
        {
            int sampleIdx = (int)(sym * samplesPerSymbol + state.Mu);
            if (sampleIdx + 1 >= filtered.Length) break;

            float s0 = filtered[sampleIdx];
            float s1 = filtered[Math.Min(sampleIdx + 1, filtered.Length - 1)];

            // Zero-crossing timing error detection
            double phaseError = 0.0;
            if ((s0 >= 0 && s1 < 0) || (s0 < 0 && s1 >= 0))
            {
                phaseError = (s1 - s0) / (Math.Abs(s0) + Math.Abs(s1) + 1e-6);
            }

            state.Mu = Math.Max(0.0, Math.Min(samplesPerSymbol - 1, state.Mu + PhaseLockGain * phaseError));
            prevMu = state.Mu;

            // Sample at center of eye
            int centerIdx = (int)(sym * samplesPerSymbol + state.Mu);
            symbolLevels[sym] = filtered[Math.Min(centerIdx, filtered.Length - 1)];

            // Adaptive Lmax tracking
            float absVal = Math.Abs(symbolLevels[sym]);
            if (absVal > state.Lmax)
                state.Lmax = AttackCoeff * absVal + (1 - AttackCoeff) * state.Lmax;
            else
                state.Lmax = DecayCoeff * absVal + (1 - DecayCoeff) * state.Lmax;

            symbolIdx++;
        }

        // 4-level adaptive slicing and histogram
        float threshold = 0.5f * state.Lmax;
        var histogram = new float[64];
        int[] dibitsNormal = new int[symbolLevels.Length];
        int[] dibitsInverted = new int[symbolLevels.Length];

        for (int i = 0; i < symbolLevels.Length; i++)
        {
            float normalized = symbolLevels[i] / (state.Lmax > 1e-6f ? state.Lmax : 1f);
            int binIdx = ((int)((normalized + 1.5) * 32.0)) & 63;
            histogram[binIdx]++;

            int dibit;
            if (symbolLevels[i] >= threshold)
                dibit = 1; // +3 -> 01
            else if (symbolLevels[i] >= 0)
                dibit = 0; // +1 -> 00
            else if (symbolLevels[i] >= -threshold)
                dibit = 2; // -1 -> 10
            else
                dibit = 3; // -3 -> 11

            dibitsNormal[i] = dibit;
            dibitsInverted[i] = dibit ^ 0b10; // Flip MSB for inverted polarity
        }

        // Update shift registers and payload buffer
        for (int i = 0; i < symbolLevels.Length; i++)
        {
            int normalDibit = dibitsNormal[i];
            int invertedDibit = dibitsInverted[i];

            state.ShiftRegisterNormal4800 = (state.ShiftRegisterNormal4800 << 2) | (uint)normalDibit;
            state.ShiftRegisterInverted4800 = (state.ShiftRegisterInverted4800 << 2) | (uint)invertedDibit;
            state.ShiftRegisterNormal2400 = (state.ShiftRegisterNormal2400 << 2) | (uint)normalDibit;
            state.ShiftRegisterInverted2400 = (state.ShiftRegisterInverted2400 << 2) | (uint)invertedDibit;

            // Push byte to payload buffer every 4 symbols
            if ((i + 1) % 4 == 0)
            {
                int byteIdx = i / 4;
                // Each byte is composed of 4 dibits (2 bits each), packed in order
                int byteOffset = byteIdx % 64; // 64 bytes per 256-byte buffer cycle
                int currentByte = state.PayloadBuffer[state.PayloadWriteIdx + byteOffset];
                
                // Clear the 2-bit position and insert new dibit
                int clearMask = ~(0x03 << ((3 - (byteIdx % 4)) * 2));
                int newByte = (currentByte & clearMask) | (normalDibit << ((3 - (byteIdx % 4)) * 2));
                state.PayloadBuffer[state.PayloadWriteIdx + byteOffset] = (byte)newByte;
                
                // Move write index forward every 64 symbols (16 bytes)
                if ((i + 1) % 256 == 0)
                {
                    state.PayloadWriteIdx = (state.PayloadWriteIdx + 1) % 256;
                }
            }
        }

        // Four-level symmetry score
        double symmetryScore = ComputeSymmetryScore(histogram);

        return (state.ShiftRegisterNormal4800, state.ShiftRegisterInverted4800, 
                state.ShiftRegisterNormal2400, state.ShiftRegisterInverted2400, 
                (float)symmetryScore, histogram);
    }

    private static double ComputeSymmetryScore(float[] histogram)
    {
        // Check for clustering around four peaks at -0.9, -0.3, +0.3, +0.9
        int[] peakBins = { 12, 28, 44, 60 }; // Approximate bin indices for the four levels
        double totalDensity = 0.0;
        double peakDensity = 0.0;

        foreach (var bin in peakBins)
        {
            if (bin >= 0 && bin < histogram.Length)
                peakDensity += histogram[bin];
            totalDensity += histogram[bin];
        }

        return totalDensity > 0 ? peakDensity / totalDensity : 0.0;
    }
}
