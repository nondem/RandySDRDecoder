namespace SignalClassifier.Core.DSP;

public sealed class AudioNormalizer
{
    private const int TargetSampleRate = 48000;
    private const float AgcAttack = 0.1f;
    private const float AgcDecay = 0.002f;
    private const float DcBlockerCoeff = 0.996f;
    private const float SquelchThreshold = 0.004f;
    private float _previousInput;
    private float _previousOutput;
    private float _runningPeak;
    private int _inputRate;
    private int _channels;
    private StreamingResampler? _resampler;

    public void Reset()
    {
        _previousInput = 0;
        _previousOutput = 0;
        _runningPeak = 0;
        _inputRate = 0;
        _channels = 0;
        _resampler = null;
    }

    public (bool HasSignal, float[] NormalizedSamples) Normalize(
        ReadOnlySpan<float> interleavedSamples, int inputSampleRate, int channels)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(inputSampleRate);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(channels);
        if (interleavedSamples.Length % channels != 0)
            throw new ArgumentException("Audio must contain complete interleaved frames.", nameof(interleavedSamples));
        if (interleavedSamples.Length == 0)
            return (false, Array.Empty<float>());
        if (_inputRate != inputSampleRate || _channels != channels)
        {
            Reset();
            _inputRate = inputSampleRate;
            _channels = channels;
            if (inputSampleRate != TargetSampleRate)
                _resampler = new StreamingResampler(inputSampleRate, TargetSampleRate);
        }

        var mono = new float[interleavedSamples.Length / channels];
        for (var i = 0; i < mono.Length; i++)
        {
            double sum = 0;
            for (var c = 0; c < channels; c++)
            {
                var sample = interleavedSamples[i * channels + c];
                if (!float.IsFinite(sample))
                    throw new ArgumentException("Audio contains a non-finite sample.", nameof(interleavedSamples));
                sum += sample;
            }
            mono[i] = (float)(sum / channels);
        }
        var resampled = _resampler?.Process(mono) ?? mono;
        double rmsSum = 0;
        for (var i = 0; i < resampled.Length; i++)
        {
            var x = resampled[i];
            var dcOutput = x - _previousInput + DcBlockerCoeff * _previousOutput;
            _previousInput = x;
            _previousOutput = dcOutput;
            var coefficient = Math.Abs(dcOutput) > _runningPeak ? AgcAttack : AgcDecay;
            _runningPeak = coefficient * Math.Abs(dcOutput) + (1 - coefficient) * _runningPeak;
            rmsSum += dcOutput * dcOutput;
            resampled[i] = dcOutput / (_runningPeak > 1e-6f ? _runningPeak : 1f);
        }
        // Gate on input level, not AGC-amplified noise.
        var hasSignal = resampled.Length > 0 && Math.Sqrt(rmsSum / resampled.Length) >= SquelchThreshold;
        return (hasSignal, resampled);
    }
}
