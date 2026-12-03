using System.Text;

namespace SignalClassifier.Core.DSP;

public static class MorseDecoder
{
    private const int WindowSamples = 480;
    private static readonly IReadOnlyDictionary<string, string> Table = new Dictionary<string, string>
    {
        ["12"] = "A", ["2111"] = "B", ["2121"] = "C", ["211"] = "D", ["1"] = "E",
        ["1121"] = "F", ["221"] = "G", ["1111"] = "H", ["11"] = "I", ["1222"] = "J",
        ["212"] = "K", ["1211"] = "L", ["22"] = "M", ["21"] = "N", ["222"] = "O",
        ["1221"] = "P", ["2212"] = "Q", ["121"] = "R", ["111"] = "S", ["2"] = "T",
        ["112"] = "U", ["1112"] = "V", ["122"] = "W", ["2112"] = "X", ["2122"] = "Y",
        ["2221"] = "Z",
        ["12222"] = "1", ["11222"] = "2", ["11122"] = "3", ["11112"] = "4", ["11111"] = "5",
        ["21111"] = "6", ["22111"] = "7", ["22211"] = "8", ["22221"] = "9", ["22222"] = "0",
        ["121212"] = ".", ["221122"] = ",", ["112211"] = "?", ["21121"] = "/",
        ["21221"] = "(", ["212212"] = ")", ["122221"] = "'", ["212122"] = "!",
        ["222111"] = ":", ["212121"] = ";", ["21112"] = "=", ["12121"] = "+",
        ["211112"] = "-", ["112212"] = "_", ["121121"] = "\"", ["1112112"] = "$",
        ["122121"] = "@", ["111212"] = "<SK>"
    };

    public static string DecodeBlock(ReadOnlySpan<float> samples, ref MorseDecoderState state)
    {
        var output = new StringBuilder();
        foreach (var sample in samples)
        {
            if (!float.IsFinite(sample)) throw new ArgumentException("Morse audio must be finite.", nameof(samples));
            state.WindowEnergy += sample * sample;
            if (++state.WindowCount == WindowSamples)
            {
                ObserveWindow(Math.Sqrt(state.WindowEnergy / WindowSamples) >= state.EnergyThreshold, state, output);
                state.WindowEnergy = 0;
                state.WindowCount = 0;
            }
        }
        state.SamplesProcessed += samples.Length;
        state.LastDecodedText = output.ToString();
        return state.LastDecodedText;
    }

    public static string Flush(ref MorseDecoderState state)
    {
        var output = new StringBuilder();
        if (state.WindowCount > 0)
        {
            ObserveWindow(Math.Sqrt(state.WindowEnergy / state.WindowCount) >= state.EnergyThreshold, state, output);
            state.WindowCount = 0;
            state.WindowEnergy = 0;
        }
        if (state.RunOn) FinishMark(state);
        EmitCharacter(state, output);
        state.RunOn = false;
        state.RunLength = 0;
        state.LastDecodedText = output.ToString();
        return state.LastDecodedText;
    }

    private static void ObserveWindow(bool on, MorseDecoderState state, StringBuilder output)
    {
        if (state.RunLength > 0 && state.RunOn != on)
        {
            if (state.RunOn) FinishMark(state);
            state.RunLength = 0;
            state.LetterEmitted = false;
            state.SpaceEmitted = false;
        }
        state.RunOn = on;
        state.RunLength++;
        var unit = state.LastDotUnit > 0 ? state.LastDotUnit : 120.0 / state.WordsPerMinute;
        if (!on && state.RunLength >= 2.5 * unit && !state.LetterEmitted)
        {
            EmitCharacter(state, output);
            state.LetterEmitted = true;
        }
        if (!on && state.RunLength >= 6.5 * unit && state.HasText && !state.SpaceEmitted)
        {
            output.Append(' ');
            state.SpaceEmitted = true;
        }
    }

    private static void FinishMark(MorseDecoderState state)
    {
        var unit = state.LastDotUnit > 0 ? state.LastDotUnit : 120.0 / state.WordsPerMinute;
        if (state.RunLength >= 0.5 * unit)
            state.Symbols.Append(state.RunLength >= 2 * unit ? '2' : '1');
    }

    private static void EmitCharacter(MorseDecoderState state, StringBuilder output)
    {
        if (state.Symbols.Length == 0) return;
        output.Append(Table.TryGetValue(state.Symbols.ToString(), out var letter) ? letter : "?");
        state.Symbols.Clear();
        state.HasText = true;
    }
}

public sealed class MorseDecoderState
{
    private int _wordsPerMinute = 20;
    public int WordsPerMinute
    {
        get => _wordsPerMinute;
        set
        {
            if (value is < 5 or > 60) throw new ArgumentOutOfRangeException(nameof(value), "Morse speed must be 5 to 60 WPM.");
            _wordsPerMinute = value;
        }
    }
    public float EnergyThreshold { get; set; } = 0.05f;
    public int LastDotUnit { get; set; }
    public string LastDecodedText { get; set; } = string.Empty;
    public long SamplesProcessed { get; set; }
    internal double WindowEnergy;
    internal int WindowCount;
    internal bool RunOn;
    internal int RunLength;
    internal bool LetterEmitted;
    internal bool SpaceEmitted;
    internal bool HasText;
    internal StringBuilder Symbols { get; } = new();
}
