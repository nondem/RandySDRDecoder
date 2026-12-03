using SignalClassifier.Core.Models;
using SignalClassifier.Core.DSP;
using SignalClassifier.Core.Protocols;

namespace SignalClassifier.Core;

/// <summary>
/// Legacy experimental sync classifier, not a digital frame or voice decoder.
/// The workbench uses DSD-FME for digital decoding and the streaming CW decoder.
/// </summary>
public sealed class SignalClassificationEngine : IDisposable
{
    private readonly List<IProtocolDetector> _detectors = new();
    private readonly List<MorseDetector> _morseDetectors = new();
    private readonly object _syncObject = new();
    private readonly AudioNormalizer _normalizer = new();

    private bool _isDisposed;
    private DateTime _lastEvaluationTime;

    public event Action<ClassificationSnapshot>? OnClassificationUpdated;

    public SignalClassificationEngine()
    {
        RegisterDetector(new Protocols.DmrDetector());
        RegisterDetector(new Protocols.P25Detector());
        RegisterDetector(new Protocols.NxdnDetector());
        RegisterDetector(new Protocols.YsfDetector());
        RegisterMorseDetector(new Protocols.MorseDetector());
    }

    public void RegisterDetector(IProtocolDetector detector)
    {
        lock (_syncObject)
        {
            _detectors.Add(detector);
        }
    }

    public void RegisterMorseDetector(MorseDetector detector)
    {
        lock (_syncObject)
        {
            _morseDetectors.Add(detector);
        }
    }

    public void PushSamples(ReadOnlySpan<float> samples, int sampleRate, int channels)
    {
        if (_isDisposed)
            throw new ObjectDisposedException(nameof(SignalClassificationEngine));

        lock (_syncObject)
        {
            // Normalize audio to 48 kHz mono
            var (hasSignal, normalizedSamples) = _normalizer.Normalize(samples, sampleRate, channels);

            if (!hasSignal)
                return;

            // Analyze spectral and baud characteristics
            var (occupiedBw, centerFreq, estimatedBaud, baudConfidence) = DSP.SpectralAndBaudAnalyzer.Analyze(normalizedSamples);

            // Demodulate 4-FSK symbols
            var (normalReg4800, invReg4800, normalReg2400, invReg2400, symmetryScore, histogram) = 
                DSP.FourFskDemodulator.Demodulate(normalizedSamples, estimatedBaud, false);

            // Feed shift registers to all VHF/UHF detectors
            foreach (var detector in _detectors)
            {
                detector.ObserveBitStream(normalReg4800, invReg4800, normalReg2400, invReg2400, Array.Empty<byte>());
            }

            // Feed raw audio to Morse detectors (CW detection doesn't use shift registers)
            string? morseText = null;
            foreach (var morseDet in _morseDetectors)
            {
                var text = morseDet.ProcessAudio(normalizedSamples);
                if (!string.IsNullOrEmpty(text))
                    morseText = text;
            }

            // Evaluate every 100ms (4800 samples at 48 kHz)
            var now = DateTime.UtcNow;
            if ((now - _lastEvaluationTime).TotalMilliseconds >= 100.0)
            {
                _lastEvaluationTime = now;
                EvaluateAndFireEvent(normalizedSamples, hasSignal, occupiedBw, centerFreq, estimatedBaud,
                    baudConfidence, symmetryScore, histogram, morseText);
            }
        }
    }

    private void EvaluateAndFireEvent(ReadOnlySpan<float> samples, bool hasSignal, double occupiedBw,
        double centerFreq, double estimatedBaud, double baudConfidence, double symmetryScore, float[] histogram,
        string? morseText)
    {
        double rmsSum = 0.0;
        foreach (var sample in samples)
        {
            rmsSum += sample * sample;
        }

        var features = new SignalFeatures
        {
            HasSignal = hasSignal,
            RmsLevel = (float)Math.Sqrt(rmsSum / samples.Length),
            OccupiedBandwidthHz = occupiedBw,
            CenterFrequencyHz = centerFreq,
            EstimatedBaudRate = estimatedBaud,
            BaudConfidence = baudConfidence,
            FourLevelSymmetryScore = symmetryScore,
            PayloadEntropy = 0.0, // Computed below if needed
            PolarityInverted = false,
            SpectrumDb = new float[4096],
            SymbolHistogram = histogram
        };

        var scores = _detectors.Select(d => d.Evaluate(features)).ToList();

        // Add Morse detector scores
        foreach (var morseDet in _morseDetectors)
        {
            var morseScore = morseDet.Evaluate(features);
            if (!string.IsNullOrEmpty(morseText))
                morseScore.DecodedText = morseText;
            scores.Add(morseScore);
        }

        var bestMatch = scores.OrderByDescending(s => s.ConfidencePercent).FirstOrDefault() ?? new ProtocolScore();

        // Compute payload entropy if signal is detected
        if (hasSignal)
        {
            var (entropy, encState, encDetails) = DSP.EncryptionAnalyzer.Analyze(Array.Empty<byte>());
            features.PayloadEntropy = entropy;
            bestMatch.Encryption = encState;
            bestMatch.EncryptionDetails = encDetails;
        }

        var snapshot = new ClassificationSnapshot
        {
            TimestampUtc = DateTime.UtcNow,
            Features = features,
            BestMatch = bestMatch,
            AllScores = scores.AsReadOnly()
        };

        OnClassificationUpdated?.Invoke(snapshot);
    }

    public void Reset()
    {
        lock (_syncObject)
        {
            _normalizer.Reset();
            _lastEvaluationTime = DateTime.MinValue;
            foreach (var detector in _detectors)
            {
                detector.Reset();
            }
            foreach (var morseDet in _morseDetectors)
            {
                morseDet.Reset();
            }
        }
    }

    public void Dispose()
    {
        if (!_isDisposed)
        {
            _isDisposed = true;
            GC.SuppressFinalize(this);
        }
    }
}
