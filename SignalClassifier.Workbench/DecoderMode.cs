namespace SignalClassifier.Workbench;

internal enum DecoderMode { Auto, Dmr, P25Phase1, P25Phase2, Nxdn48, Nxdn96, Ysf, Morse }

internal static class DecoderModes
{
    public static string Name(DecoderMode mode) => mode switch
    {
        DecoderMode.Auto => "Auto (DMR / P25)",
        DecoderMode.Dmr => "DMR",
        DecoderMode.P25Phase1 => "P25 Phase 1",
        DecoderMode.P25Phase2 => "P25 Phase 2",
        DecoderMode.Nxdn48 => "NXDN-48 (6.25 kHz)",
        DecoderMode.Nxdn96 => "NXDN-96 (12.5 kHz)",
        DecoderMode.Ysf => "Yaesu System Fusion",
        DecoderMode.Morse => "Morse (CW)",
        _ => throw new ArgumentOutOfRangeException(nameof(mode))
    };

    public static string Switch(DecoderMode mode) => mode switch
    {
        DecoderMode.Auto => "-ft",
        DecoderMode.Dmr => "-fs",
        DecoderMode.P25Phase1 => "-f1",
        DecoderMode.P25Phase2 => "-f2",
        DecoderMode.Nxdn48 => "-fi",
        DecoderMode.Nxdn96 => "-fn",
        DecoderMode.Ysf => "-fy",
        _ => throw new ArgumentException("Morse does not use DSD-FME.", nameof(mode))
    };

    public static int VoiceChannels(DecoderMode mode) =>
        mode is DecoderMode.Auto or DecoderMode.Dmr or DecoderMode.P25Phase2 ? 2 : 1;
}
