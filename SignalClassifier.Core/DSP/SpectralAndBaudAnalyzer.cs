using System.Numerics;

namespace SignalClassifier.Core.DSP;

public static class SpectralAndBaudAnalyzer
{
    private const int FftSize = 4096;
    private const int BaudBufferLength = 16384;
    private const double NoiseFloorMarginDb = 10.0;
    private const double OccupiedBandwidthThresholdDb = -15.0;

    private static readonly float[] HannWindow = Radix2Fft.CreateHannWindow(FftSize);
    private static Complex[] _fftBuffer = new Complex[FftSize];
    private static float[] _derivativeBuffer = new float[BaudBufferLength];
    private static int _derivativeWriteIdx = 0;

    public static (double OccupiedBandwidthHz, double CenterFrequencyHz, double EstimatedBaudRate, double BaudConfidence) Analyze(ReadOnlySpan<float> samples)
    {
        // Apply Hann window and compute FFT
        for (int i = 0; i < FftSize && i < samples.Length; i++)
        {
            _fftBuffer[i] = samples[i] * HannWindow[i];
        }

        var fftResult = new float[FftSize];
        ComputePowerSpectrum(_fftBuffer, FftSize, fftResult);

        // Find noise floor and peak
        double noiseFloorDb = ComputeMedianPower(fftResult, 100, 20000);
        double peakDb = ComputeMaxPowerBelowFrequency(fftResult, 15000);

        // Occupied bandwidth at -15 dB relative to peak, gated by noise floor + 10 dB
        double occupiedBandwidth = ComputeOccupiedBandwidth(fftResult, noiseFloorDb, peakDb);
        double centerFrequency = ComputeCenterFrequency(fftResult, occupiedBandwidth / 2.0);

        // Cyclostationary symbol rate estimation
        UpdateDerivativeBuffer(samples);
        var (baudRate, confidence) = EstimateSymbolRate(_derivativeBuffer, _derivativeWriteIdx);

        return (occupiedBandwidth, centerFrequency, baudRate, confidence);
    }

    private static void ComputePowerSpectrum(Complex[] fftInput, int n, float[] powerDbOutput)
    {
        for (int i = 0; i < n; i++)
        {
            double magnitude = Math.Sqrt(fftInput[i].Real * fftInput[i].Real + fftInput[i].Imaginary * fftInput[i].Imaginary);
            double db = 20.0 * Math.Log10(Math.Max(1e-6, magnitude / n));
            powerDbOutput[i] = (float)db;
        }
    }

    private static double ComputeMedianPower(float[] powerDb, int minFreqHz, int maxFreqHz)
    {
        int startIdx = (int)(minFreqHz * FftSize / 48000.0);
        int endIdx = Math.Min((int)(maxFreqHz * FftSize / 48000.0), FftSize - 1);

        if (startIdx >= endIdx) return -100.0;

        var values = new double[endIdx - startIdx];
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = powerDb[startIdx + i];
        }

        Array.Sort(values);
        return values[values.Length / 2];
    }

    private static double ComputeMaxPowerBelowFrequency(float[] powerDb, int maxFreqHz)
    {
        int limitIdx = (int)(maxFreqHz * FftSize / 48000.0);
        double maxDb = -100.0;

        for (int i = 0; i < limitIdx && i < powerDb.Length; i++)
        {
            if (powerDb[i] > maxDb)
                maxDb = powerDb[i];
        }

        return maxDb;
    }

    private static double ComputeOccupiedBandwidth(float[] powerDb, double noiseFloorDb, double peakDb)
    {
        double thresholdDb = Math.Max(noiseFloorDb + NoiseFloorMarginDb, peakDb + OccupiedBandwidthThresholdDb);
        int lowerIdx = 0, upperIdx = FftSize - 1;

        for (int i = 0; i < FftSize; i++)
        {
            if (powerDb[i] >= thresholdDb)
            {
                lowerIdx = i;
                break;
            }
        }

        for (int i = FftSize - 1; i >= 0; i--)
        {
            if (powerDb[i] >= thresholdDb)
            {
                upperIdx = i;
                break;
            }
        }

        double basebandCutoffHz = (upperIdx - lowerIdx) * 48000.0 / FftSize;
        return basebandCutoffHz * 2.0; // Multiply by 2 for RF equivalent
    }

    private static double ComputeCenterFrequency(float[] powerDb, double halfBandwidthHz)
    {
        int centerIdx = (int)(halfBandwidthHz * FftSize / 48000.0);
        return centerIdx * 48000.0 / FftSize;
    }

    private static void UpdateDerivativeBuffer(ReadOnlySpan<float> samples)
    {
        for (int i = 0; i < samples.Length && i < BaudBufferLength; i++)
        {
            float deriv = samples[i] - (i > 0 ? samples[i - 1] : 0f);
            _derivativeBuffer[_derivativeWriteIdx] = deriv * deriv;
            _derivativeWriteIdx = (_derivativeWriteIdx + 1) % BaudBufferLength;
        }
    }

    private static (double baudRate, double confidence) EstimateSymbolRate(ReadOnlySpan<float> derivativeBuffer, int writeIdx)
    {
        // Decimate by 4x and subtract mean
        int decimatedLen = BaudBufferLength / 4;
        var decimated = new float[decimatedLen];
        double sum = 0.0;

        for (int i = 0, j = 0; i < BaudBufferLength && i < writeIdx; i += 4, j++)
        {
            decimated[j] = derivativeBuffer[i];
            sum += decimated[j];
        }

        double mean = sum / Math.Min(decimatedLen, writeIdx / 4);
        for (int i = 0; i < decimated.Length; i++)
            decimated[i] -= (float)mean;

        // FFT on decimated derivative
        for (int i = 0; i < FftSize && i < decimated.Length; i++)
            _fftBuffer[i] = new Complex(decimated[i], 0);

        var spectrum = new float[FftSize];
        ComputePowerSpectrum(_fftBuffer, Math.Min(FftSize, decimated.Length), spectrum);

        // Search for peak in [1800 Hz .. 5400 Hz]
        int startIdx = (int)(1800.0 * FftSize / 12000.0);
        int endIdx = Math.Min((int)(5400.0 * FftSize / 12000.0), FftSize - 1);

        double maxSpike = -100.0;
        int peakIdx = startIdx;

        for (int i = startIdx; i < endIdx; i++)
        {
            if (spectrum[i] > maxSpike)
            {
                maxSpike = spectrum[i];
                peakIdx = i;
            }
        }

        double estimatedFreq = peakIdx * 12000.0 / FftSize;
        double confidenceRatio = Math.Pow(10.0, (maxSpike - mean) / 20.0);

        // Snap to standard baud rates
        double finalBaudRate = estimatedFreq;
        if (Math.Abs(estimatedFreq - 4800.0) <= 75.0)
            finalBaudRate = 4800.0;
        else if (Math.Abs(estimatedFreq - 2400.0) <= 50.0)
            finalBaudRate = 2400.0;

        return ((float)finalBaudRate, (float)confidenceRatio);
    }
}
