using System.Collections.Generic;
using System.Text;

namespace SignalClassifier.Core.DSP;

/// <summary>
/// Decodes CW (Continuous Wave / Morse code) audio into text.
/// Uses energy envelope detection to segment on/off periods,
/// classifies dots vs dashes by duration, and maps to ITU characters.
/// </summary>
public static class MorseDecoder
{
    private const int SampleRate = 48000;
    private const int EnvelopeWindowMs = 10;
    private const int EnvelopeWindowSamples = SampleRate * EnvelopeWindowMs / 1000;

    private static readonly Dictionary<string, string> CompleteTable;

    static MorseDecoder()
    {
        CompleteTable = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "12", "A" }, { "2111", "B" }, { "2121", "C" }, { "211", "D" }, { "1", "E" },
            { "1121", "F" }, { "221", "G" }, { "1111", "H" }, { "11", "I" }, { "1222", "J" },
            { "212", "K" }, { "1211", "L" }, { "22", "M" }, { "21", "N" }, { "222", "O" },
            { "122", "P" }, { "2212", "Q" }, { "121", "R" }, { "111", "S" }, { "2", "T" },
            { "112", "U" }, { "1112", "V" }, { "1221", "W" }, { "2112", "X" }, { "2122", "Y" },
            { "2221", "Z" },
            { "12222", "1" }, { "11222", "2" }, { "11122", "3" }, { "11112", "4" }, { "11111", "5" },
            { "21111", "6" }, { "22111", "7" }, { "22211", "8" }, { "22221", "9" }, { "22222", "0" },
            { "122121", "." }, { "221122", "," }, { "121212", "?" }, { "212212", "/" },
            { "21121", "(" }, { "211212", ")" }, { "12211", "'" }, { "22122", "!" },
            { "21212", ":" }, { "21112", ";" }, { "121221", "=" }, { "12212", "+" },
            { "11112", "-" }, { "21221", "_" }, { "21122", "\"" }, { "12221", "$" },
            { "212121", "@" },
            { "12121", "<SK>" },
            { "222", "<SEP>" },
        };
    }
    /// <summary>
    /// Decodes a block of 48 kHz mono audio into Morse text.
    /// Call repeatedly with successive audio blocks; the decoder maintains state between calls.
    /// </summary>
    public static string DecodeBlock(ReadOnlySpan<float> samples, ref MorseDecoderState state)
    {
        if (samples.IsEmpty)
            return string.Empty;

        var sb = new StringBuilder();

        int windowCount = samples.Length / EnvelopeWindowSamples;
        if (windowCount == 0)
            return string.Empty;

        var envelope = new bool[windowCount];
        for (int i = 0; i < windowCount; i++)
        {
            float sumSq = 0f;
            int baseIdx = i * EnvelopeWindowSamples;
            int end = Math.Min(baseIdx + EnvelopeWindowSamples, samples.Length);
            for (int j = baseIdx; j < end; j++)
                sumSq += samples[j] * samples[j];
            float rms = MathF.Sqrt(sumSq / (end - baseIdx));
            envelope[i] = rms > state.EnergyThreshold;
        }

        var runs = SegmentRuns(envelope);
        int dotUnit = EstimateDotUnit(runs, ref state);

        if (dotUnit <= 0)
            return string.Empty;

        StringBuilder currentChar = new StringBuilder();
        bool inChar = false;
        int gapSinceLastSymbol = 0;

        foreach (var run in runs)
        {
            int units = (int)Math.Round((double)run.Length / dotUnit);
            if (units < 1) units = 1;

            if (run.IsOn)
            {
                // Start or continue a symbol (dot=1 unit, dash=2+ units)
                string symbol = units >= 2 ? "2" : "1";
                currentChar.Append(symbol);
                inChar = true;
                gapSinceLastSymbol = 0;
            }
            else
            {
                // Off period - could be intra-character gap or inter-character gap
                if (inChar && currentChar.Length > 0)
                {
                    if (units >= 7)
                    {
                        // Inter-character gap: output the complete character
                        if (CompleteTable.TryGetValue(currentChar.ToString(), out string? ch))
                            sb.Append(ch ?? "?");
                        else
                            sb.Append('?');
                        sb.Append(' ');
                        currentChar.Clear();
                        inChar = false;
                        gapSinceLastSymbol = 0;
                    }
                    else if (units >= 3)
                    {
                        // Intra-character gap: continue building the character
                        gapSinceLastSymbol += units;
                    }
                    else
                    {
                        // Short gap within a symbol, just accumulate
                        gapSinceLastSymbol += units;
                    }
                }
                else
                {
                    // Not in a character yet, accumulate gap time
                    gapSinceLastSymbol += units;
                }
            }
        }

        // Flush any remaining character at end of block
        if (inChar && currentChar.Length > 0)
        {
            if (CompleteTable.TryGetValue(currentChar.ToString(), out string? ch))
                sb.Append(ch ?? "?");
            else
                sb.Append('?');
        }

        state.LastDecodedText = sb.ToString();
        state.SamplesProcessed += samples.Length;
        return state.LastDecodedText;
    }

    private static List<MorseRun> SegmentRuns(bool[] envelope)
    {
        var runs = new List<MorseRun>();
        int start = 0;
        bool current = envelope[0];

        for (int i = 1; i < envelope.Length; i++)
        {
            if (envelope[i] != current)
            {
                runs.Add(new MorseRun(current, start, i - start));
                start = i;
                current = envelope[i];
            }
        }
        runs.Add(new MorseRun(current, start, envelope.Length - start));
        return runs;
    }

    private static int EstimateDotUnit(List<MorseRun> runs, ref MorseDecoderState state)
    {
        var onLengths = new List<int>();
        foreach (var run in runs)
        {
            if (run.IsOn && run.Length >= 2 && run.Length <= 50)
                onLengths.Add(run.Length);
        }

        if (onLengths.Count == 0)
            return state.LastDotUnit > 0 ? state.LastDotUnit : 0;

        onLengths.Sort();
        int candidate = onLengths[Math.Min(onLengths.Count / 2, onLengths.Count - 1)];

        if (state.LastDotUnit > 0)
            candidate = (state.LastDotUnit + candidate) / 2;

        state.LastDotUnit = candidate;
        return candidate;
    }

    private readonly struct MorseRun
    {
        public bool IsOn { get; }
        public int Start { get; }
        public int Length { get; }

        public MorseRun(bool isOn, int start, int length)
        {
            IsOn = isOn;
            Start = start;
            Length = length;
        }
    }
}

/// <summary>
/// Persistent state for Morse decoding across audio blocks.
/// </summary>
public sealed class MorseDecoderState
{
    public float EnergyThreshold { get; set; } = 0.05f;
    public int LastDotUnit { get; set; }
    public string LastDecodedText { get; set; } = string.Empty;
    public int SamplesProcessed { get; set; }
}