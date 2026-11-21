namespace SignalClassifier.Core.Testing;

public static class SyntheticSignalGenerator
{
    private const int SampleRate = 48000;
    private const float SymbolLevelOuter = 0.85f;
    private const float SymbolLevelInner = 0.28f;
    private const float NoiseStdDev = 0.015f;

    public static void GenerateTestWav(string filePath, string mode, bool encrypted, int durationSeconds = 5)
    {
        var directory = Path.Combine(Path.GetDirectoryName(filePath) ?? ".", "TestSignals");
        Directory.CreateDirectory(directory);
        filePath = Path.Combine(directory, Path.GetFileName(filePath));

        int totalSamples = SampleRate * durationSeconds;
        float[] samples = new float[totalSamples];
        byte[] payloadBytes = GeneratePayloadBytes(encrypted);

        // Determine baud rate and sync word based on mode
        int baudRate = mode switch
        {
            "NXDN48" => 2400,
            _ => 4800
        };

        ulong syncWord = mode switch
        {
            "DMR" => 0x755FD7DF75F7UL, // BS Sourced Voice
            "P25" => 0x5575F5FF77FFUL,
            "NXDN48" => 0xCDB59UL,
            "YSF" => 0xD471C9634DUL,
            _ => 0x755FD7DF75F7UL
        };

        int symbolsPerFrame = mode switch
        {
            "DMR" => 360 / 2, // 48-bit sync + payload
            "P25" => 1728 / 2,
            "NXDN48" => 384 / 2,
            "YSF" => 960 / 2,
            _ => 360 / 2
        };

        int samplesPerSymbol = SampleRate / baudRate;
        int samplesPerFrame = symbolsPerFrame * samplesPerSymbol;

        // Build repeating frame structure
        for (int frame = 0; frame < totalSamples / samplesPerFrame; frame++)
        {
            int frameOffset = frame * samplesPerFrame;

            // Embed sync word as C4FM symbols
            var syncSymbols = GrayCodeToSymbolLevels(syncWord, 48);
            for (int sym = 0; sym < syncSymbols.Length && frameOffset + sym * samplesPerSymbol < totalSamples; sym++)
            {
                int sampleStart = frameOffset + sym * samplesPerSymbol;
                for (int s = 0; s < samplesPerSymbol && sampleStart + s < totalSamples; s++)
                {
                    samples[sampleStart + s] = ApplySmoothing(syncSymbols[sym], s, samplesPerSymbol);
                }
            }

            // Embed encryption header bytes if encrypted
            if (encrypted && mode == "P25")
            {
                byte encHeader = 0x84; // AES-256
                var encSymbols = GrayCodeToSymbolLevels((ulong)encHeader, 8);
                int headerOffset = frameOffset + symbolsPerFrame * samplesPerSymbol / 2;
                for (int sym = 0; sym < encSymbols.Length && headerOffset + sym * samplesPerSymbol < totalSamples; sym++)
                {
                    int sampleStart = headerOffset + sym * samplesPerSymbol;
                    for (int s = 0; s < samplesPerSymbol && sampleStart + s < totalSamples; s++)
                    {
                        samples[sampleStart + s] = ApplySmoothing(encSymbols[sym], s, samplesPerSymbol);
                    }
                }
            }

            // Embed payload bytes as C4FM symbols
            int payloadOffset = frameOffset + symbolsPerFrame * samplesPerSymbol;
            for (int byteIdx = 0; byteIdx < Math.Min(payloadBytes.Length, totalSamples / samplesPerSymbol - symbolsPerFrame); byteIdx++)
            {
                ulong payloadWord = ExpandByteToWord(payloadBytes[byteIdx]);
                var payloadSymbols = GrayCodeToSymbolLevels(payloadWord, 8);
                for (int sym = 0; sym < payloadSymbols.Length && payloadOffset + sym * samplesPerSymbol < totalSamples; sym++)
                {
                    int sampleStart = payloadOffset + sym * samplesPerSymbol;
                    for (int s = 0; s < samplesPerSymbol && sampleStart + s < totalSamples; s++)
                    {
                        samples[sampleStart + s] = ApplySmoothing(payloadSymbols[sym], s, samplesPerSymbol);
                    }
                }

                payloadOffset += samplesPerSymbol * samplesPerSymbol;
            }
        }

        // Add Gaussian noise
        for (int i = 0; i < samples.Length; i++)
        {
            samples[i] += (float)(Random.Shared.NextGaussian() * NoiseStdDev);
        }

        // Write RIFF WAV file
        WriteWavFile(filePath, SampleRate, samples);
    }

    private static byte[] GeneratePayloadBytes(bool encrypted)
    {
        var payload = new byte[256];

        if (encrypted)
        {
            // Flat uniform entropy ~7.8 bits/byte
            Random.Shared.NextBytes(payload);
        }
        else
        {
            // Structured repeating simulated AMBE voice codeword table
            var ambeTable = new byte[]
            {
                0x5A, 0xA5, 0x6B, 0xB6, 0x3C, 0xC3, 0x9F, 0xF9,
                0x2D, 0xD2, 0x7E, 0xE7, 0x4F, 0xF4, 0x18, 0x81,
                0x5A, 0xA5, 0x6B, 0xB6, 0x3C, 0xC3, 0x9F, 0xF9,
                // Repeat with periodic silence/FEC frames
            };

            for (int i = 0; i < payload.Length; i++)
            {
                payload[i] = ambeTable[i % ambeTable.Length];
            }

            // Insert periodic silence frames
            for (int i = 256 - 32; i < 256; i += 32)
            {
                payload[i] = 0x00;
                payload[i + 1] = 0x00;
                payload[i + 2] = 0x00;
                payload[i + 3] = 0x00;
            }
        }

        return payload;
    }

    private static ulong ExpandByteToWord(byte b)
    {
        // Expand single byte to 8-bit word for symbol generation
        return (ulong)(b & 0xFF);
    }

    private static float[] GrayCodeToSymbolLevels(ulong word, int bitCount)
    {
        var levels = new float[bitCount / 2]; // Each dibit maps to one symbol level

        for (int i = 0; i < levels.Length && i * 2 < bitCount; i++)
        {
            int shift = (levels.Length - 1 - i) * 2;
            uint dibit = (uint)((word >> shift) & 0x03);

            // Gray-code to symbol level mapping
            float level = dibit switch
            {
                0b01 => SymbolLevelOuter,   // +3 -> 01
                0b00 => SymbolLevelInner,   // +1 -> 00
                0b10 => -SymbolLevelInner,  // -1 -> 10
                0b11 => -SymbolLevelOuter,  // -3 -> 11
                _ => 0f
            };

            levels[i] = level;
        }

        return levels;
    }

    private static float ApplySmoothing(float symbolLevel, int sampleIdx, int samplesPerSymbol)
    {
        // 5-tap smoothing filter (raised-cosine pulse shaping approximation)
        float[] tapWeights = new float[] { 0.1f, 0.3f, 0.4f, 0.3f, 0.1f };
        float smoothed = 0f;

        for (int t = 0; t < tapWeights.Length; t++)
        {
            int relativePos = sampleIdx - 2 + t;
            if (relativePos >= 0 && relativePos < samplesPerSymbol)
            {
                smoothed += symbolLevel * tapWeights[t];
            }
        }

        return smoothed;
    }

    private static void WriteWavFile(string filePath, int sampleRate, float[] samples)
    {
        using var fs = new FileStream(filePath, FileMode.Create);
        using var bw = new BinaryWriter(fs);

        int numChannels = 1;
        int bitsPerSample = 32;
        int byteRate = sampleRate * numChannels * bitsPerSample / 8;
        int blockAlign = numChannels * bitsPerSample / 8;
        int dataSize = samples.Length * blockAlign;
        int fileSize = 36 + dataSize;

        // RIFF header
        bw.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
        bw.Write(fileSize);
        bw.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));

        // fmt subchunk
        bw.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));
        bw.Write(16); // Subchunk1Size
        bw.Write((short)3); // AudioFormat (3 = IEEE float)
        bw.Write((short)numChannels);
        bw.Write(sampleRate);
        bw.Write(byteRate);
        bw.Write((short)blockAlign);
        bw.Write((short)bitsPerSample);

        // data subchunk
        bw.Write(System.Text.Encoding.ASCII.GetBytes("data"));
        bw.Write(dataSize);

        foreach (var sample in samples)
        {
            bw.Write(sample);
        }
    }
}

// Extension for Gaussian random numbers (available in .NET 8+)
public static class RandomExtensions
{
    public static double NextGaussian(this Random random)
    {
        u1 = (double)(random.Next() + 1.0) / 2147483648.0;
        u2 = (double)(random.Next() + 1.0) / 2147483648.0;
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
    }

    private static double u1, u2;
}
