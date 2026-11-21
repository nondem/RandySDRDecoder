namespace SignalClassifier.Core.DSP;

public static class AudioNormalizer
{
    private const int TargetSampleRate = 48000;
    private const float AgcAttack = 0.1f;
    private const float AgcDecay = 0.002f;
    private const float DcBlockerCoeff = 0.996f;
    private const float SquelchThreshold = 0.004f;

    private class NormalizationState
    {
        public float PreviousInput { get; set; }
        public float PreviousOutput { get; set; }
        public float RunningPeak { get; set; }
    }

    private static readonly Dictionary<int, NormalizationState> _stateCache = new();

    public static (bool HasSignal, float[] NormalizedSamples) Normalize(
        ReadOnlySpan<float> interleavedSamples, 
        int inputSampleRate, 
        int channels)
    {
        if (interleavedSamples.Length == 0)
            return (false, Array.Empty<float>());

        // Mono downmix
        var monoBuffer = new float[interleavedSamples.Length / channels];
        for (int i = 0; i < monoBuffer.Length; i++)
        {
            float sum = 0f;
            for (int c = 0; c < channels; c++)
            {
                sum += interleavedSamples[i * channels + c];
            }
            monoBuffer[i] = sum / channels;
        }

        // Resample if needed
        float[] resampled;
        if (inputSampleRate != TargetSampleRate)
        {
            resampled = LinearResample(monoBuffer, inputSampleRate, TargetSampleRate);
        }
        else
        {
            resampled = monoBuffer;
        }

        // DC blocker and AGC
        var stateKey = inputSampleRate * 1000 + channels;
        if (!_stateCache.ContainsKey(stateKey))
            _stateCache[stateKey] = new NormalizationState();

        var state = _stateCache[stateKey];
        var outputBuffer = new float[resampled.Length];
        float rmsSum = 0f;

        for (int i = 0; i < resampled.Length; i++)
        {
            float x = resampled[i];
            
            // DC blocker: y[n] = x[n] - x[n-1] + 0.996 * y[n-1]
            float dcOutput = x - state.PreviousInput + DcBlockerCoeff * state.PreviousOutput;
            state.PreviousInput = x;
            state.PreviousOutput = dcOutput;

            // AGC peak tracker
            if (Math.Abs(dcOutput) > state.RunningPeak)
                state.RunningPeak = AgcAttack * Math.Abs(dcOutput) + (1 - AgcAttack) * state.RunningPeak;
            else
                state.RunningPeak = AgcDecay * Math.Abs(dcOutput) + (1 - AgcDecay) * state.RunningPeak;

            // Normalize to [-1, 1] range
            float normalized = dcOutput / (state.RunningPeak > 1e-6f ? state.RunningPeak : 1f);
            outputBuffer[i] = normalized;
            rmsSum += normalized * normalized;
        }

        float rms = (float)Math.Sqrt(rmsSum / outputBuffer.Length);
        bool hasSignal = rms >= SquelchThreshold;

        return (hasSignal, outputBuffer);
    }

    private static float[] LinearResample(ReadOnlySpan<float> input, int inputRate, int outputRate)
    {
        double ratio = (double)inputRate / outputRate;
        int outputLength = (int)Math.Ceiling(input.Length / ratio);
        var output = new float[outputLength];

        for (int i = 0; i < outputLength; i++)
        {
            double inputPos = i * ratio;
            int idx0 = (int)inputPos;
            int idx1 = Math.Min(idx0 + 1, input.Length - 1);
            double frac = inputPos - idx0;

            output[i] = (float)((1 - frac) * input[idx0] + frac * input[idx1]);
        }

        return output;
    }
}
