using System.Numerics;

namespace SignalClassifier.Core.DSP;

public static class Radix2Fft
{
    public static void ComputeForward(Span<Complex> buffer)
    {
        int n = buffer.Length;
        if (n == 0 || (n & (n - 1)) != 0)
            throw new ArgumentException("Buffer length must be a power of 2");

        BitReversePermutation(buffer);

        for (int len = 2; len <= n; len <<= 1)
        {
            int halfLen = len >> 1;
            double angleStep = -2.0 * Math.PI / len;

            for (int i = 0; i < n; i += len)
            {
                double angle = 0.0;
                for (int j = 0; j < halfLen; j++)
                {
                    int evenIdx = i + j;
                    int oddIdx = i + j + halfLen;

                    Complex even = buffer[evenIdx];
                    Complex odd = buffer[oddIdx] * Complex.FromPolarCoordinates(Math.Cos(angle), Math.Sin(angle));

                    buffer[evenIdx] = even + odd;
                    buffer[oddIdx] = even - odd;

                    angle += angleStep;
                }
            }
        }
    }

    private static void BitReversePermutation(Span<Complex> buffer)
    {
        int n = buffer.Length;
        int j = 0;
        for (int i = 0; i < n; i++)
        {
            if (i < j)
            {
                Complex temp = buffer[i];
                buffer[i] = buffer[j];
                buffer[j] = temp;
            }

            int m = n >> 1;
            while (m <= j)
            {
                j -= m;
                m >>= 1;
            }

            j += m;
        }
    }

    public static float[] CreateHannWindow(int size)
    {
        if (size <= 0)
            throw new ArgumentException("Size must be positive");

        var window = new float[size];
        double twoPiOverNMinus1 = 2.0 * Math.PI / (size - 1);

        for (int n = 0; n < size; n++)
        {
            window[n] = (float)(0.5 * (1.0 - Math.Cos(twoPiOverNMinus1 * n)));
        }

        return window;
    }
}
