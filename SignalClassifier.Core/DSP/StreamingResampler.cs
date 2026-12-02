namespace SignalClassifier.Core.DSP;

internal sealed class StreamingResampler(int inputRate, int outputRate)
{
    private const int Radius = 32;
    private readonly List<float> _history = new();
    private readonly Dictionary<int, double[]> _kernels = new();
    private long _historyStart;
    private long _inputFrames;
    private long _nextPosition;

    public float[] Process(ReadOnlySpan<float> input)
    {
        foreach (var sample in input)
            _history.Add(sample);
        _inputFrames += input.Length;
        var output = new List<float>();
        while (_nextPosition / outputRate < _inputFrames)
        {
            var index = _nextPosition / outputRate;
            var phase = (int)(_nextPosition % outputRate);
            if (!_kernels.TryGetValue(phase, out var kernel))
            {
                kernel = CreateKernel((double)phase / outputRate);
                _kernels.Add(phase, kernel);
            }
            double sum = 0;
            for (var tap = 0; tap < kernel.Length; tap++)
            {
                // A causal 64-tap low-pass filter adds 32 input frames of delay.
                var sourceIndex = index - 2 * Radius + 1 + tap;
                if (sourceIndex >= 0)
                    sum += _history[(int)(sourceIndex - _historyStart)] * kernel[tap];
            }
            output.Add((float)sum);
            _nextPosition += inputRate;
        }
        var keepFrom = Math.Max(0, _nextPosition / outputRate - 2 * Radius);
        var remove = (int)Math.Min(_history.Count, keepFrom - _historyStart);
        _history.RemoveRange(0, remove);
        _historyStart += remove;
        return output.ToArray();
    }

    private double[] CreateKernel(double phase)
    {
        var kernel = new double[2 * Radius];
        var cutoff = 0.95 * Math.Min(1.0, (double)outputRate / inputRate);
        double total = 0;
        for (var tap = 0; tap < kernel.Length; tap++)
        {
            var distance = tap - Radius + 1 - phase;
            var sinc = Math.Abs(distance) < 1e-12
                ? cutoff
                : Math.Sin(Math.PI * cutoff * distance) / (Math.PI * distance);
            var window = 0.42 + 0.5 * Math.Cos(Math.PI * distance / Radius) +
                0.08 * Math.Cos(2 * Math.PI * distance / Radius);
            kernel[tap] = sinc * window;
            total += kernel[tap];
        }
        for (var tap = 0; tap < kernel.Length; tap++)
            kernel[tap] /= total;
        return kernel;
    }
}
