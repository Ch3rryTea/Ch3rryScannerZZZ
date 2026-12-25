namespace ZzzScanner.Vision;

public static class PixelColorRules
{
    private const int BlackTolerance = 10;
    private const int PerfectWhiteMin = 245;
    private const int VeryWhiteMin = 231;
    private const int VeryWhiteMaxSpread = 10;
    private const int GrayMaxSpread = 8;
    private const int RarityColorTolerance = 12;

    public static bool IsPerfectBlack(ReadOnlySpan<byte> bgra) =>
        bgra[3] > 0 &&
        bgra[0] <= BlackTolerance &&
        bgra[1] <= BlackTolerance &&
        bgra[2] <= BlackTolerance;

    public static bool IsPerfectWhite(ReadOnlySpan<byte> bgra) =>
        bgra[0] >= PerfectWhiteMin &&
        bgra[1] >= PerfectWhiteMin &&
        bgra[2] >= PerfectWhiteMin;

    public static bool IsVeryWhite(ReadOnlySpan<byte> bgra) =>
        bgra[0] >= VeryWhiteMin &&
        bgra[1] >= VeryWhiteMin &&
        bgra[2] >= VeryWhiteMin &&
        ChannelSpread(bgra) <= VeryWhiteMaxSpread;

    public static bool IsAnyGray(ReadOnlySpan<byte> bgra) =>
        ChannelSpread(bgra) <= GrayMaxSpread;

    public static bool IsRarityLabelB(ReadOnlySpan<byte> bgra) =>
        IsNearColor(bgra, b: 255, g: 169, r: 0);

    public static bool IsRarityLabelA(ReadOnlySpan<byte> bgra) =>
        IsNearColor(bgra, b: 255, g: 0, r: 233);

    public static bool IsRarityLabelS(ReadOnlySpan<byte> bgra) =>
        IsNearColor(bgra, b: 0, g: 181, r: 255);

    public static bool IsAnyRarityLabel(ReadOnlySpan<byte> bgra) =>
        IsRarityLabelB(bgra) || IsRarityLabelA(bgra) || IsRarityLabelS(bgra);

    private static int ChannelSpread(ReadOnlySpan<byte> bgra)
    {
        byte max = Math.Max(bgra[0], Math.Max(bgra[1], bgra[2]));
        byte min = Math.Min(bgra[0], Math.Min(bgra[1], bgra[2]));
        return max - min;
    }

    private static bool IsNearColor(ReadOnlySpan<byte> bgra, byte b, byte g, byte r) =>
        Math.Abs(bgra[0] - b) <= RarityColorTolerance &&
        Math.Abs(bgra[1] - g) <= RarityColorTolerance &&
        Math.Abs(bgra[2] - r) <= RarityColorTolerance;
}
