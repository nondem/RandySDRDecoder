namespace SignalClassifier.Core.DSP;

public sealed class DecoderAudioConverter
{
    private int _rate;
    private int _channels;
    private StreamingResampler? _resampler;

    public float[] Convert(ReadOnlySpan<float> input, int sampleRate, int channels)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleRate);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(channels);
        if (input.Length % channels != 0)
            throw new ArgumentException("Audio must contain complete frames.", nameof(input));
        if (_rate != sampleRate || _channels != channels)
        {
            _rate = sampleRate;
            _channels = channels;
            _resampler = sampleRate == 48000 ? null : new StreamingResampler(sampleRate, 48000);
        }
        var mono = new float[input.Length / channels];
        for (var frame = 0; frame < mono.Length; frame++)
        {
            double sum = 0;
            for (var channel = 0; channel < channels; channel++)
            {
                var sample = input[frame * channels + channel];
                if (!float.IsFinite(sample))
                    throw new InvalidDataException("Audio contains a non-finite sample.");
                sum += sample;
            }
            mono[frame] = (float)(sum / channels);
        }
        return _resampler?.Process(mono) ?? mono;
    }

    public float[] Flush() => _resampler?.Process(new float[32]) ?? Array.Empty<float>();
}
