namespace ZzzScanner.Vision;

public static class PixelColorRules
{
    private const int RarityColorTolerance = 12;

    public static bool IsPerfectBlack(ReadOnlySpan<byte> bgra) =>
        bgra[0] == 0 && bgra[1] == 0 && bgra[2] == 0 && bgra[3] > 0;

    public static bool IsPerfectWhite(ReadOnlySpan<byte> bgra) =>
        bgra[0] == 255 && bgra[1] == 255 && bgra[2] == 255;

    public static bool IsVeryWhite(ReadOnlySpan<byte> bgra) =>
        bgra[0] == bgra[1] && bgra[1] == bgra[2] && bgra[2] > 230;

    public static bool IsAnyGray(ReadOnlySpan<byte> bgra) =>
        bgra[0] == bgra[1] && bgra[1] == bgra[2];

    public static bool IsRarityLabelB(ReadOnlySpan<byte> bgra) =>
        IsNearColor(bgra, b: 255, g: 169, r: 0);

    public static bool IsRarityLabelA(ReadOnlySpan<byte> bgra) =>
        IsNearColor(bgra, b: 255, g: 0, r: 233);

    public static bool IsRarityLabelS(ReadOnlySpan<byte> bgra) =>
        IsNearColor(bgra, b: 0, g: 181, r: 255);

    public static bool IsAnyRarityLabel(ReadOnlySpan<byte> bgra) =>
        IsRarityLabelB(bgra) || IsRarityLabelA(bgra) || IsRarityLabelS(bgra);

    private static bool IsNearColor(ReadOnlySpan<byte> bgra, byte b, byte g, byte r) =>
        Math.Abs(bgra[0] - b) <= RarityColorTolerance &&
        Math.Abs(bgra[1] - g) <= RarityColorTolerance &&
        Math.Abs(bgra[2] - r) <= RarityColorTolerance;
}
