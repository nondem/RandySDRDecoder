using SignalClassifier.Core.Models;

namespace SignalClassifier.Core.Protocols;

public interface IProtocolDetector
{
    string Name { get; }
    ProtocolCategory Category { get; }
    void Reset();
    void ObserveBitStream(ulong normalReg4800, ulong invReg4800, ulong normalReg2400, ulong invReg2400, ReadOnlySpan<byte> recentBytes);
    ProtocolScore Evaluate(SignalFeatures features);
}

public static class BitCorrelationHelper
{
    public static int HammingDistance(ulong a, ulong b, int bitCount)
    {
        ulong mask = bitCount >= 64 ? 0xFFFFFFFFFFFFFFFFUL : (1UL << bitCount) - 1;
        ulong xorResult = (a ^ b) & mask;
        return (int)System.Numerics.BitOperations.PopCount(xorResult);
    }
}
